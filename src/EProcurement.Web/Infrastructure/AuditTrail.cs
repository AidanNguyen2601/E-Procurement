using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace EProcurement.Web.Infrastructure;

/// <summary>Tạm tắt nhật ký thay đổi (nạp dữ liệu mẫu, khởi tạo hệ thống) trong phạm vi using</summary>
public static class AuditScope
{
    private static readonly AsyncLocal<int> Depth = new();
    public static bool Suppressed => Depth.Value > 0;
    public static IDisposable Suppress() { Depth.Value++; return new Releaser(); }
    private sealed class Releaser : IDisposable { private bool _d; public void Dispose() { if (!_d) { _d = true; Depth.Value--; } } }
}

/// <summary>
/// Ghi nhật ký thay đổi dữ liệu: mỗi trường thay đổi của chứng từ chính là một dòng (giá trị trước / sau, người thực hiện, thời điểm).
/// Sửa / xóa ghi chung giao dịch với thay đổi; bản ghi mới ghi ngay sau khi có Id. Trường nhạy cảm chỉ ghi "đã đổi", không ghi giá trị.
/// </summary>
public class AuditInterceptor : SaveChangesInterceptor
{
    private readonly IHttpContextAccessor? _http;
    public AuditInterceptor(IHttpContextAccessor? http = null) => _http = http;

    /// <summary>Ngoài các chứng từ có khóa phiên bản (IVersioned), các thực thể này cũng được ghi nhật ký</summary>
    public static readonly HashSet<string> ExtraAudited = new() { nameof(AppUser), nameof(AppSetting), nameof(ContractGuarantee), nameof(ContractMilestone), nameof(TenderBidder), nameof(PriceRecord), nameof(StandardPriceLine), nameof(ClauseTemplate), nameof(ContractClause), nameof(ContractObligation), nameof(ContractKpi), nameof(ExchangeRate), nameof(WebhookSubscription) };
    private static readonly HashSet<string> SkipFields = new() { "RowVersion", "UpdatedAt", "LastLoginAt", "FailedLogins", "CreatedAt", "TwoFactorLastStep", "Data", "Snapshot" };
    private static readonly HashSet<string> Sensitive = new() { "PasswordHash", "TwoFactorSecret", "TwoFactorRecovery", "ApiKeyHash", "TokenHash", "SecretProtected" };
    private static readonly string[] LabelProps = { "Number", "Code", "Username", "Key", "Name", "Title" };

    private readonly ConditionalWeakTable<DbContext, List<EntityEntry>> _added = new();
    private readonly ConditionalWeakTable<DbContext, object> _busy = new();

    public const string ActorKey = "audit.actor";

    public static bool IsAudited(object entity) => entity is IVersioned || ExtraAudited.Contains(entity.GetType().Name);

    public override InterceptionResult<int> SavingChanges(DbContextEventData e, InterceptionResult<int> r) { Collect(e.Context); return r; }
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData e, InterceptionResult<int> r, CancellationToken ct = default) { Collect(e.Context); return new(r); }
    public override int SavedChanges(SaveChangesCompletedEventData e, int result) { FlushAdded(e.Context, false).GetAwaiter().GetResult(); return result; }
    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData e, int result, CancellationToken ct = default) { await FlushAdded(e.Context, true); return result; }

    private (int? Id, string Name) Who()
    {
        // Luồng đăng nhập (chưa có phiên): controller gán người đang xác thực vào HttpContext.Items
        if (_http?.HttpContext?.Items[ActorKey] is ValueTuple<int, string> actor) return (actor.Item1, actor.Item2);
        var u = _http?.HttpContext?.User;
        if (u?.Identity?.IsAuthenticated == true)
            return (int.TryParse(u.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null, u.Identity!.Name ?? "?");
        var path = _http?.HttpContext?.Request.Path.Value ?? "";
        return (null, _http?.HttpContext == null ? I18n.T("Hệ thống") : path.StartsWith("/Portal", StringComparison.OrdinalIgnoreCase) ? I18n.T("Cổng nhà cung cấp") : I18n.T("Ẩn danh"));
    }

    private string? Correlation() => _http?.HttpContext?.TraceIdentifier;

    private static int IdOf(EntityEntry e) => e.Metadata.FindProperty("Id") != null && e.Property("Id").CurrentValue is int i ? i : 0;

    private static string? Label(EntityEntry e)
    {
        foreach (var p in LabelProps)
            if (e.Metadata.FindProperty(p) != null && e.Property(p).CurrentValue is string s && !string.IsNullOrWhiteSpace(s)) return s.Length > 200 ? s[..200] : s;
        return null;
    }

    private static string? Fmt(object? v) => v switch
    {
        null => null,
        DateTime d => d.TimeOfDay == TimeSpan.Zero ? d.ToString("dd/MM/yyyy") : d.ToString("dd/MM/yyyy HH:mm"),
        decimal m => m.ToString("0.####", CultureInfo.InvariantCulture),
        bool b => b ? "Có" : "Không",
        byte[] => null,
        _ => v.ToString()
    } is { } s ? (s.Length > 500 ? s[..499] + "…" : s) : null;

    private void Collect(DbContext? db)
    {
        if (db == null || AuditScope.Suppressed || _busy.TryGetValue(db, out _)) return;
        db.ChangeTracker.DetectChanges();
        var (uid, uname) = Who(); var corr = Correlation(); var now = DateTime.Now;
        var rows = new List<AuditLog>(); var adds = new List<EntityEntry>();
        foreach (var e in db.ChangeTracker.Entries().ToList())
        {
            if (!IsAudited(e.Entity)) continue;
            var type = e.Entity.GetType().Name;
            if (e.State == EntityState.Added) { adds.Add(e); continue; }
            if (e.State == EntityState.Deleted)
            {
                rows.Add(new AuditLog { At = now, UserId = uid, UserName = uname, EntityType = type, EntityId = IdOf(e), EntityLabel = Label(e), Action = AuditAction.Delete, CorrelationId = corr });
                continue;
            }
            if (e.State != EntityState.Modified) continue;
            var id = IdOf(e); var label = Label(e);
            foreach (var p in e.Properties.Where(x => x.IsModified && !SkipFields.Contains(x.Metadata.Name)))
            {
                var o = p.OriginalValue; var c = p.CurrentValue;
                if (Equals(o, c) || Fmt(o) == Fmt(c)) continue;
                var sens = Sensitive.Contains(p.Metadata.Name);
                rows.Add(new AuditLog { At = now, UserId = uid, UserName = uname, EntityType = type, EntityId = id, EntityLabel = label, Action = AuditAction.Update, Field = p.Metadata.Name,
                    OldValue = sens ? null : Fmt(o), NewValue = sens ? I18n.T("(đã thay đổi)") : Fmt(c), CorrelationId = corr });
            }
        }
        if (rows.Count > 0) db.Set<AuditLog>().AddRange(rows);
        if (adds.Count > 0) { _added.Remove(db); _added.Add(db, adds); }
    }

    private async Task FlushAdded(DbContext? db, bool async)
    {
        if (db == null || !_added.TryGetValue(db, out var adds)) return;
        _added.Remove(db);
        var (uid, uname) = Who(); var corr = Correlation(); var now = DateTime.Now;
        var rows = adds.Select(e => new AuditLog
        {
            At = now, UserId = uid, UserName = uname, EntityType = e.Entity.GetType().Name, EntityId = IdOf(e),
            EntityLabel = Label(e), Action = AuditAction.Insert, CorrelationId = corr
        }).ToList();
        _busy.Add(db, new object());
        try { db.Set<AuditLog>().AddRange(rows); if (async) await db.SaveChangesAsync(); else db.SaveChanges(); }
        finally { _busy.Remove(db); }
    }
}

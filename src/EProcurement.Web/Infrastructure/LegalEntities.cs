using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Pháp nhân đang làm việc của người dùng trong yêu cầu hiện tại (holding nhiều pháp nhân)</summary>
public interface ICurrentEntity
{
    /// <summary>Lọc theo một pháp nhân cụ thể; null khi xem hợp nhất tất cả</summary>
    int? Id { get; }
    /// <summary>Xem hợp nhất mọi pháp nhân (chỉ người dùng cấp tập đoàn)</summary>
    bool All { get; }
    /// <summary>Pháp nhân dùng để gán chứng từ mới: pháp nhân đang chọn, hoặc pháp nhân mặc định của người dùng khi xem hợp nhất</summary>
    int WorkId { get; }
}

public class CurrentEntity : ICurrentEntity
{
    public int? Id { get; set; }
    public bool All { get; set; } = true;
    public int WorkId { get; set; } = LegalEntities.RootId;
    public string? Code { get; set; }
    public string? Name { get; set; }
    public bool IsGroupLevel { get; set; }
    public bool Resolved { get; set; }
    public List<LegalEntity> Allowed { get; set; } = new();
}

public static class LegalEntities
{
    /// <summary>Pháp nhân gốc, tạo khi nâng cấp từ bản một pháp nhân; mọi chứng từ cũ thuộc pháp nhân này</summary>
    public const int RootId = 1;
    public const string Cookie = "eproc.entity", AllValue = "all";

    /// <summary>Đảm bảo có pháp nhân gốc và mọi người dùng thuộc ít nhất một pháp nhân</summary>
    public static async Task EnsureAsync(EProcDbContext db)
    {
        if (!await db.LegalEntities.AnyAsync())
        {
            db.LegalEntities.Add(new LegalEntity { Code = "HQ", Name = "Công ty mẹ (pháp nhân gốc)", IsHolding = true, IsActive = true });
            await db.SaveChangesAsync();
        }
        var linked = await db.UserEntities.Select(x => x.UserId).Distinct().ToListAsync();
        var missing = await db.Users.Where(u => !linked.Contains(u.Id)).Select(u => u.Id).ToListAsync();
        if (missing.Count > 0)
        {
            var root = await db.LegalEntities.OrderBy(e => e.Id).Select(e => e.Id).FirstAsync();
            foreach (var id in missing) db.UserEntities.Add(new UserEntity { UserId = id, CompanyId = root, IsDefault = true });
            await db.SaveChangesAsync();
        }
    }

    /// <summary>Số chứng từ có mã pháp nhân đứng đầu hay không (theo pháp nhân đang làm việc của yêu cầu)</summary>
    public static readonly AsyncLocal<string?> NumberPrefix = new();
}

/// <summary>Xác định pháp nhân đang làm việc của người dùng mỗi yêu cầu: cookie lựa chọn, đối chiếu quyền, rồi gán vào CurrentEntity</summary>
public class EntityContextMiddleware
{
    private readonly RequestDelegate _next;
    public EntityContextMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext ctx, CurrentEntity cur, EProcDbContext db)
    {
        LegalEntities.NumberPrefix.Value = null;
        var user = ctx.User;
        if (user.Identity?.IsAuthenticated == true && !user.IsVendorPrincipal() && user.GetUserId() != 0)
        {
            var me = user.GetUserId();
            var isGroup = await db.Users.AsNoTracking().Where(u => u.Id == me).Select(u => u.IsGroupLevel).FirstOrDefaultAsync();
            var member = await db.UserEntities.AsNoTracking().Where(x => x.UserId == me).Select(x => new { x.CompanyId, x.IsDefault }).ToListAsync();
            var active = await db.LegalEntities.AsNoTracking().Where(e => e.IsActive).OrderBy(e => e.Id).ToListAsync();
            var allowed = isGroup ? active : active.Where(e => member.Any(m => m.CompanyId == e.Id)).ToList();
            if (allowed.Count == 0) allowed = active.Where(e => e.Id == LegalEntities.RootId).ToList();
            var home = allowed.FirstOrDefault(e => member.Any(m => m.CompanyId == e.Id && m.IsDefault)) ?? allowed.FirstOrDefault();

            // ứng dụng điện thoại không dùng cookie: chọn pháp nhân bằng header, vẫn đối chiếu với danh sách được phép
            var cookie = ctx.Request.Path.StartsWithSegments("/api/mobile")
                ? ctx.Request.Headers["X-Entity"].FirstOrDefault() : ctx.Request.Cookies[LegalEntities.Cookie];
            cur.IsGroupLevel = isGroup; cur.Allowed = allowed;
            if (isGroup && (cookie == null || cookie == LegalEntities.AllValue) && allowed.Count > 1) { cur.All = true; cur.Id = null; cur.WorkId = home?.Id ?? LegalEntities.RootId; cur.Name = null; cur.Code = null; }
            else
            {
                var pick = int.TryParse(cookie, out var cid) ? allowed.FirstOrDefault(e => e.Id == cid) : null;
                pick ??= home;
                cur.All = false; cur.Id = pick?.Id ?? LegalEntities.RootId; cur.WorkId = cur.Id.Value; cur.Code = pick?.Code; cur.Name = pick?.Name;
            }
            cur.Resolved = true;
            var work = allowed.FirstOrDefault(e => e.Id == cur.WorkId) ?? home;
            LegalEntities.NumberPrefix.Value = work is { UseCodeInNumber: true } ? work.Code + "-" : null;
        }
        await _next(ctx);
    }
}

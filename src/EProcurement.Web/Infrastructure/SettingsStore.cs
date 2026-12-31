using System.Text.Json;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace EProcurement.Web.Infrastructure;

/// <summary>Cấu hình hệ thống lưu trong bảng AppSettings (JSON theo khóa), có cache</summary>
public class SettingsStore
{
    private readonly EProcDbContext _db;
    private readonly IMemoryCache _cache;
    private readonly ICurrentEntity? _entity;
    public SettingsStore(EProcDbContext db, IMemoryCache cache, ICurrentEntity? entity = null) { _db = db; _cache = cache; _entity = entity; }

    /// <summary>Cấu hình mặc định của tập đoàn, pháp nhân ghi đè riêng (khóa "key@id"). Mã tự sinh luôn dùng chung.</summary>
    private int? Scope(string key) => key == Numbering || key == Glossary || _entity is not { All: false, Id: not null } ? null : _entity.Id;
    private static string Key(string key, int? scope) => scope == null ? key : key + "@" + scope;

    public const string Alerts = "alerts", Email = "email", Templates = "notify.templates", Numbering = "numbering",
        Permissions = "permissions", SupplierCriteria = "supplier.criteria", Print = "print", PackageTiers = "package.tiers", LegalTimelines = "legal.timelines", Security = "security", Savings = "savings", Channels = "channels", Sod = "sod";

    /// <summary>Đọc cấu hình; chưa lưu → giá trị mặc định do <paramref name="fallback"/> tạo</summary>
    public async Task<T> GetAsync<T>(string key, Func<T> fallback) where T : class
    {
        var json = await ReadAsync(Key(key, Scope(key))) ?? (Scope(key) != null ? await ReadAsync(key) : null);
        if (string.IsNullOrWhiteSpace(json)) return fallback();
        try { return JsonSerializer.Deserialize<T>(json) ?? fallback(); } catch (JsonException) { return fallback(); }
    }

    private Task<string?> ReadAsync(string k) => _cache.GetOrCreateAsync("set:" + k, async e =>
    {
        e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
        return await _db.AppSettings.AsNoTracking().Where(s => s.Key == k).Select(s => s.Value).FirstOrDefaultAsync();
    });

    /// <summary>Pháp nhân đang chọn có ghi đè riêng cho cấu hình này không</summary>
    public async Task<bool> HasOverrideAsync(string key) => Scope(key) != null && await _db.AppSettings.AnyAsync(s => s.Key == Key(key, Scope(key)));

    /// <summary>Bỏ ghi đè của pháp nhân đang chọn, quay về mặc định tập đoàn</summary>
    public async Task ClearOverrideAsync(string key)
    {
        var k = Key(key, Scope(key)); if (k == key) return;
        var row = await _db.AppSettings.FindAsync(k); if (row != null) { _db.AppSettings.Remove(row); await _db.SaveChangesAsync(); }
        _cache.Remove("set:" + k);
    }

    public async Task SaveAsync<T>(string rawKey, T value)
    {
        var key = Key(rawKey, Scope(rawKey));
        var s = await _db.AppSettings.FindAsync(key);
        if (s == null) { s = new AppSetting { Key = key }; _db.AppSettings.Add(s); }
        s.Value = JsonSerializer.Serialize(value); s.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync();
        _cache.Remove("set:" + key);
    }

    public const string Workflow = "workflow", Glossary = "glossary", PurchaseChecks = "purchase.checks";
    /// <summary>Các bước của quy trình (gói thầu / chào giá cạnh tranh)</summary>
    public Task<StepSettings> StepsAsync(StepProcess p) => GetAsync(p.SettingsKey, () => new StepSettings());
    public Task<PurchaseCheckSettings> PurchaseChecksAsync() => GetAsync(PurchaseChecks, () => new PurchaseCheckSettings());
    /// <summary>Quy trình duyệt và nghiệm thu: ưu tiên giá trị đã lưu trên giao diện, không có thì lấy từ appsettings.json</summary>
    public Task<WorkflowSettings> WorkflowAsync(ProcurementSettings fallback) => GetAsync(Workflow, () => WorkflowSettings.From(fallback));

    public Task<LegalTimelineSettings> LegalAsync() => GetAsync(LegalTimelines, () => new LegalTimelineSettings());

    public async Task<bool> ExistsAsync(string key) => await _db.AppSettings.AnyAsync(s => s.Key == key || s.Key == Key(key, Scope(key)));
}

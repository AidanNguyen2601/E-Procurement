using System.Text.Json;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Lưu thiết lập bảng theo tài khoản để đổi máy vẫn giữ nguyên</summary>
public static class GridPrefs
{
    public const string Prefix = "eproc.grid:";
    public const int MaxKey = 200, MaxJson = 4000, MaxPerUser = 500;

    public static bool KeyOk(string? key) => key != null && key.Length <= MaxKey && key.Length > Prefix.Length && key.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>Phải là một đối tượng JSON đủ ngắn</summary>
    public static bool JsonOk(string? json)
    {
        if (string.IsNullOrEmpty(json) || json.Length > MaxJson) return false;
        try { using var d = JsonDocument.Parse(json); return d.RootElement.ValueKind == JsonValueKind.Object; }
        catch (JsonException) { return false; }
    }

    /// <summary>Nội dung nhúng vào trang (thẻ script kiểu application/json); bộ mã hóa mặc định đã thoát &lt; &gt; &amp;</summary>
    public static async Task<string> PageJsonAsync(EProcDbContext db, int userId)
    {
        var rows = await db.UserGridPrefs.AsNoTracking().Where(p => p.UserId == userId).Select(p => new { p.Key, p.Json }).ToListAsync();
        var map = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var r in rows)
            if (JsonOk(r.Json)) { using var d = JsonDocument.Parse(r.Json); map[r.Key] = d.RootElement.Clone(); }
        return JsonSerializer.Serialize(map);
    }

    /// <summary>json rỗng = trả về mặc định (xóa bản ghi). Trả về false nếu dữ liệu không hợp lệ hoặc đã đủ số lượng.</summary>
    public static async Task<bool> SaveAsync(EProcDbContext db, int userId, string? key, string? json)
    {
        if (!KeyOk(key)) return false;
        var row = await db.UserGridPrefs.FirstOrDefaultAsync(p => p.UserId == userId && p.Key == key);
        if (string.IsNullOrEmpty(json))
        {
            if (row != null) { db.UserGridPrefs.Remove(row); await db.SaveChangesAsync(); }
            return true;
        }
        if (!JsonOk(json)) return false;
        if (row == null)
        {
            if (await db.UserGridPrefs.CountAsync(p => p.UserId == userId) >= MaxPerUser) return false;
            db.UserGridPrefs.Add(row = new UserGridPref { UserId = userId, Key = key! });
        }
        row.Json = json; row.UpdatedAt = DateTime.Now;
        await db.SaveChangesAsync();
        return true;
    }
}

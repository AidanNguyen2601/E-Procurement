using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace EProcurement.Web.Controllers;

/// <summary>Ghi nhớ cột / độ rộng / số dòng của bảng cho người đang đăng nhập (grid.js gọi ngầm). Chỉ ghi dữ liệu của chính mình.</summary>
public class GridPrefsController : Controller
{
    private readonly EProcDbContext _db;
    public GridPrefsController(EProcDbContext db) => _db = db;

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(string? key, string? json) =>
        await GridPrefs.SaveAsync(_db, User.GetUserId(), key, json) ? NoContent() : BadRequest();
}

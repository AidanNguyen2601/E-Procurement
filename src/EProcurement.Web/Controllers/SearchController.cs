using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EProcurement.Web.Controllers;

/// <summary>Tìm kiếm toàn cục: chứng từ, nhà cung cấp, hàng hóa</summary>
[Authorize(Roles = AppRoles.Admin + "," + AppRoles.Director + "," + AppRoles.Approver + "," + AppRoles.Buyer + "," + AppRoles.Accountant + "," + AppRoles.Requester)]
public class SearchController : Controller
{
    private readonly GlobalSearchService _search;
    private readonly SettingsStore _store;
    public SearchController(GlobalSearchService search, SettingsStore store) { _search = search; _store = store; }

    private async Task<List<SearchGroup>> RunAsync(string? q, int take) =>
        await _search.SearchAsync(q, User, await _store.GetAsync(SettingsStore.Permissions, () => new PermissionSettings()), take);

    /// <summary>Trang kết quả đầy đủ. Số chứng từ gõ đúng và chỉ có một kết quả thì mở thẳng.</summary>
    public async Task<IActionResult> Index(string? q, bool go = false)
    {
        var groups = await RunAsync(q, 25);
        if (go && GlobalSearchService.ExactHit(groups, q) is { } hit && Url.IsLocalUrl(hit.Url)) return LocalRedirect(hit.Url);
        ViewBag.Query = GlobalSearchService.Clean(q);
        ViewData["Title"] = "Tìm kiếm";
        return View(groups);
    }

    /// <summary>Gợi ý khi gõ ở ô tìm kiếm của thanh menu</summary>
    [HttpGet]
    public async Task<IActionResult> Suggest(string? q)
    {
        var groups = await RunAsync(q, 4);
        return Json(groups.Select(g => new { key = g.Key, label = I18n.T(g.Label), hits = g.Hits.Select(h => new { number = h.Number, title = h.Title, detail = h.Detail, url = h.Url, status = h.Status }) }));
    }
}

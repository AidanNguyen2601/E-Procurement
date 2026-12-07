using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

public record RoleTask(string Label, int Count, string Url, bool Alert);

/// <summary>Dashboard dạng widget: mỗi người tự thêm / bớt / sắp xếp / đổi cỡ; quản trị đặt bố cục mặc định theo vai trò</summary>
public class HomeController : ProcControllerBase
{
    private readonly DashboardService _dash;
    public HomeController(EProcDbContext db, IOptions<ProcurementSettings> s, DashboardService dash) : base(db, s) => _dash = dash;

    public class DashboardPage
    {
        public List<WidgetView> Widgets { get; set; } = new();
        public List<WidgetType> Available { get; set; } = new();
        public List<(int Id, string Name)> Reports { get; set; } = new();
        public bool Editing { get; set; }
        /// <summary>Đang sửa bố cục mặc định của vai trò này (chỉ quản trị); null = bố cục của chính mình</summary>
        public string? Role { get; set; }
        /// <summary>user | role | system</summary>
        public string Source { get; set; } = "system";
        /// <summary>Bố cục đang hiển thị là bản riêng của pháp nhân đang chọn</summary>
        public bool ThisCompanyOnly { get; set; }
        /// <summary>Mã pháp nhân đang chọn – chỉ có khi cần hỏi phạm vi lưu</summary>
        public string? CompanyCode { get; set; }
        /// <summary>Số người của vai trò đang dùng bố cục riêng</summary>
        public int Customised { get; set; }
    }

    private string MyRole => User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? "";
    private string? EditableRole(string? role) => User.IsAdmin() && role != null && AppRoles.All.Contains(role) ? role : null;
    /// <summary>Pháp nhân đang chọn; 0 khi xem hợp nhất</summary>
    private int Company => HttpContext.RequestServices.GetRequiredService<ICurrentEntity>().Id ?? 0;

    public async Task<IActionResult> Index(bool edit = false, string? role = null)
    {
        var forRole = EditableRole(role);
        var company = Company;
        var (items, source, layoutCompany) = forRole != null ? await _dash.RoleLayoutAsync(forRole, company) : await _dash.LayoutAsync(Me, MyRole, company);
        Func<WidgetType, bool> visible = forRole != null ? t => t.VisibleToRole(forRole) : t => DashboardService.CanSee(t, User);
        var page = new DashboardPage { Editing = edit || forRole != null, Role = forRole, Source = source, ThisCompanyOnly = layoutCompany != 0, Available = Dashboards.Catalog.Where(visible).ToList() };
        foreach (var w in items.Where(w => visible(Dashboards.Type(w.Type)!)))
            page.Widgets.Add(await _dash.ViewAsync(w, User));
        if (!page.Editing) return View(page);
        if (page.Available.Any(t => t.Key == Dashboards.ReportKey)) page.Reports = await _dash.ReportsAsync(Me, sharedOnly: forRole != null);
        // chỉ hỏi phạm vi pháp nhân khi tập đoàn có từ hai pháp nhân trở lên
        if (company != 0 && await Db.LegalEntities.CountAsync(e => e.IsActive) > 1)
            page.CompanyCode = await Db.LegalEntities.Where(e => e.Id == company).Select(e => e.Code).FirstOrDefaultAsync();
        if (forRole != null) page.Customised = await _dash.CustomisedCountAsync(forRole);
        return View(page);
    }

    /// <summary>Không cho dùng widget mà người / vai trò đó không được xem, hay báo cáo không được phép (bố cục vai trò: chỉ báo cáo chia sẻ)</summary>
    private async Task<List<WidgetItem>> PermittedAsync(List<WidgetItem> items, string? forRole)
    {
        items = items.Where(w => forRole != null ? Dashboards.Type(w.Type)!.VisibleToRole(forRole) : DashboardService.CanSee(Dashboards.Type(w.Type)!, User)).ToList();
        var allowed = (await _dash.ReportsAsync(Me, sharedOnly: forRole != null)).Select(r => r.Id.ToString()).ToHashSet();
        foreach (var w in items.Where(w => w.Type == Dashboards.ReportKey && w.Params.ContainsKey("report") && !allowed.Contains(w.Params["report"]))) w.Params.Remove("report");
        return items;
    }

    /// <summary>Số liệu của một widget đang chỉnh (chưa lưu). widget: mảng JSON một phần tử</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Preview(string? widget, string? role)
    {
        if (role != null && EditableRole(role) == null) return Forbid();
        var item = (await PermittedAsync(Dashboards.Parse(widget) ?? new(), EditableRole(role))).FirstOrDefault();
        if (item == null) return BadRequest();
        return PartialView("~/Views/Home/Widgets/_Body.cshtml", await _dash.ViewAsync(item, User));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveLayout(string? layout, string? role, bool thisCompany = false, bool applyToAll = false)
    {
        if (role != null && EditableRole(role) == null) return Forbid();
        var forRole = EditableRole(role);
        var items = Dashboards.Parse(layout);
        if (items == null) { TempData["Error"] = I18n.T("Bố cục không hợp lệ."); return RedirectToAction(nameof(Index), new { edit = true, role = forRole }); }
        items = await PermittedAsync(items, forRole);
        var owner = forRole == null ? Me : (int?)null;
        var company = thisCompany ? Company : 0;
        await _dash.SaveAsync(owner, forRole, items, Me, company);
        // lưu bản dùng chung thì bỏ bản riêng của pháp nhân đang chọn, nếu không nó vẫn che bản vừa lưu
        if (company == 0 && Company != 0) await _dash.DeleteAsync(owner, forRole, Company);
        TempData["Success"] = forRole == null ? I18n.T("Đã lưu Dashboard của bạn.") : I18n.T("Đã lưu bố cục mặc định cho vai trò {0}.", AppRoles.DisplayName(forRole));
        if (forRole != null && applyToAll)
        {
            var n = await _dash.ApplyToRoleUsersAsync(forRole, items, Me, company);
            TempData["Success"] += " " + I18n.T("Đã áp dụng cho {0} người đang dùng bố cục riêng.", n);
        }
        return RedirectToAction(nameof(Index), forRole == null ? null : new { role = forRole });
    }

    /// <summary>Bỏ bố cục đang áp dụng: bản riêng của pháp nhân đang chọn nếu có, không thì bản dùng chung</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetLayout(string? role)
    {
        if (role != null && EditableRole(role) == null) return Forbid();
        var forRole = EditableRole(role);
        var owner = forRole == null ? Me : (int?)null;
        if (!(Company != 0 && await _dash.DeleteAsync(owner, forRole, Company))) await _dash.DeleteAsync(owner, forRole, 0);
        TempData["Success"] = forRole == null ? I18n.T("Đã trở về bố cục mặc định.") : I18n.T("Đã xóa bố cục mặc định riêng của vai trò {0}.", AppRoles.DisplayName(forRole));
        return RedirectToAction(nameof(Index), forRole == null ? null : new { role = forRole });
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() => View(new ErrorViewModel { RequestId = System.Diagnostics.Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}

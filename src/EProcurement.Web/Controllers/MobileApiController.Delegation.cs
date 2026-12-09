using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

public record MobileDelegation(int ToUserId, DateTime StartDate, DateTime EndDate, string? Reason);

/// <summary>Ủy quyền phê duyệt ngay trên điện thoại (dùng lại action của web nên mọi quy tắc – tối đa 90 ngày, không ủy quyền cho nhân viên mua hàng… – nằm một chỗ)</summary>
public partial class MobileApiController
{
    /// <summary>Controller web không dựa trên ProcControllerBase (cùng HttpContext, TempData riêng)</summary>
    private T Raw<T>() where T : Controller
    {
        var c = ActivatorUtilities.CreateInstance<T>(HttpContext.RequestServices);
        c.ControllerContext = new ControllerContext { HttpContext = HttpContext, RouteData = RouteData, ActionDescriptor = ControllerContext.ActionDescriptor };
        c.TempData = new TempDataDictionary(HttpContext, new NoTempData());
        return c;
    }

    private bool MayDelegate => User.IsAdmin() || User.IsInRole(AppRoles.Director) || User.IsInRole(AppRoles.Approver);

    [HttpGet("delegations")]
    public async Task<IActionResult> Delegations()
    {
        if (!MayDelegate || await DeniedAsync("ApprovalSettings")) return Ok(new { canDelegate = false, items = Array.Empty<object>() });
        var since = DateTime.Today.AddDays(-30);
        var list = await _db.ApprovalDelegations.AsNoTracking().Include(d => d.FromUser).Include(d => d.ToUser)
            .Where(d => (d.FromUserId == Me || d.ToUserId == Me) && d.EndDate >= since).OrderByDescending(d => d.StartDate).Take(50).ToListAsync();
        return Ok(new
        {
            canDelegate = User.IsAdmin() || User.IsInRole(AppRoles.Director) || User.IsInRole(AppRoles.Approver),
            items = list.Select(d => new
            {
                d.Id, from = d.FromUser?.FullName, to = d.ToUser?.FullName, start = d.StartDate, end = d.EndDate, d.Reason,
                active = d.IsActive, revoked = d.RevokedAt != null, mine = d.FromUserId == Me
            })
        });
    }

    /// <summary>Người có thể nhận ủy quyền: đang hoạt động, không phải nhân viên mua hàng; trưởng bộ phận chỉ ủy quyền cùng phòng</summary>
    [HttpGet("delegations/candidates")]
    public async Task<IActionResult> DelegationCandidates()
    {
        if (!MayDelegate || await DeniedAsync("ApprovalSettings")) return Forbid(MobileAuthHandler.SchemeName);
        var me = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == Me);
        var q = _db.Users.AsNoTracking().Where(u => u.IsActive && u.Id != Me && u.Role != AppRoles.Buyer);
        if (me.Role == AppRoles.Approver) q = q.Where(u => u.Department == me.Department);
        return Ok(await q.OrderBy(u => u.FullName).Select(u => new { u.Id, name = u.FullName, u.Role, u.Department }).Take(200).ToListAsync());
    }

    [HttpPost("delegations")]
    public async Task<IActionResult> Delegate(MobileDelegation m)
    {
        if (!MayDelegate || await DeniedAsync("ApprovalSettings")) return Forbid(MobileAuthHandler.SchemeName);
        var web = Raw<ApprovalSettingsController>();
        await web.Delegate(Me, m.ToUserId, m.StartDate, m.EndDate, m.Reason);
        if (web.TempData["Error"] is string error) return Fail(400, error);
        return Ok(new { message = web.TempData["Success"] as string ?? "Đã ủy quyền." });
    }

    [HttpPost("delegations/{id:int}/revoke")]
    public async Task<IActionResult> RevokeDelegation(int id)
    {
        if (!MayDelegate || await DeniedAsync("ApprovalSettings")) return Forbid(MobileAuthHandler.SchemeName);
        var result = await Raw<ApprovalSettingsController>().Revoke(id);
        if (result is NotFoundResult) return NotFound(new { error = I18n.T("Không tìm thấy ủy quyền.") });
        if (result is ForbidResult) return Forbid(MobileAuthHandler.SchemeName);
        return Ok(new { message = "Đã thu hồi ủy quyền." });
    }
}

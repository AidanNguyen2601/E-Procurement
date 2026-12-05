using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>SLA xử lý các bước duyệt: thời gian chờ trung bình / P90 từng bước, điểm nghẽn và chứng từ đang chờ quá hạn</summary>
[Authorize(Roles = AppRoles.Admin + "," + AppRoles.Director + "," + AppRoles.Buyer + "," + AppRoles.Accountant)]
public class SlaController : Controller
{
    private readonly SlaService _svc; private readonly ProcurementSettings _s;
    public SlaController(SlaService svc, IOptions<ProcurementSettings> s) { _svc = svc; _s = s.Value; }

    public async Task<IActionResult> Index(int days = 90)
    {
        ViewBag.Days = days; ViewBag.Sla = _s.ApprovalSlaHours;
        ViewBag.Steps = await _svc.StepsAsync(days);
        ViewBag.Waiting = await _svc.WaitingAsync(_s.ApprovalSlaHours);
        ViewData["Title"] = "SLA xử lý chứng từ";
        return View();
    }
}

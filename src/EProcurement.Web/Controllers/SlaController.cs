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
    private readonly SlaService _svc; private readonly ProcurementSettings _s; private readonly SettingsStore _store;
    public SlaController(SlaService svc, IOptions<ProcurementSettings> s, SettingsStore store) { _svc = svc; _s = s.Value; _store = store; }

    public async Task<IActionResult> Index(int days = 90)
    {
        var sla = (await _store.WorkflowAsync(_s)).SlaHours;
        ViewBag.Days = days; ViewBag.Sla = sla;
        ViewBag.Steps = await _svc.StepsAsync(days);
        ViewBag.Waiting = await _svc.WaitingAsync(sla);
        ViewData["Title"] = "SLA xử lý chứng từ";
        return View();
    }
}

using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Xuất gói dữ liệu gói thầu chuẩn hóa (JSON / XML) để đối chiếu và nhập vào Hệ thống mạng đấu thầu quốc gia. Định dạng nội bộ, chưa phải đặc tả chính thức.</summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Approver + "," + AppRoles.Accountant)]
public class EgpController : Controller
{
    private readonly EProcDbContext _db;
    public EgpController(EProcDbContext db) { _db = db; }

    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Xuất dữ liệu đấu thầu (e-GP)";
        var tenders = await _db.Tenders.AsNoTracking().Where(t => t.Status != TenderStatus.Draft && t.Status != TenderStatus.Cancelled).OrderByDescending(t => t.Id).Take(200).ToListAsync();
        var checks = new Dictionary<int, List<string>>();
        foreach (var t in tenders) checks[t.Id] = EgpExport.Check(await BuildAsync(t.Id) ?? throw new InvalidOperationException());
        ViewBag.Checks = checks;
        return View(tenders);
    }

    public async Task<IActionResult> Download(int id, string format = "json")
    {
        var p = await BuildAsync(id); if (p == null) return NotFound();
        return format == "xml"
            ? File(System.Text.Encoding.UTF8.GetBytes(EgpExport.ToXml(p)), "application/xml", $"egp-{p.Number}.xml")
            : File(System.Text.Encoding.UTF8.GetBytes(EgpExport.ToJson(p)), "application/json", $"egp-{p.Number}.json");
    }

    private async Task<EgpExport.Package?> BuildAsync(int id)
    {
        var t = await _db.Tenders.AsNoTracking().Include(x => x.Bidders).ThenInclude(b => b.Vendor).FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return null;
        var entity = await _db.LegalEntities.AsNoTracking().FirstOrDefaultAsync(e => e.Id == t.CompanyId);
        var award = t.AwardedVendorId == null ? null : await _db.Vendors.AsNoTracking().FirstOrDefaultAsync(v => v.Id == t.AwardedVendorId);
        var c = await _db.Contracts.AsNoTracking().Where(x => x.TenderId == id).OrderBy(x => x.Id).FirstOrDefaultAsync();
        return new EgpExport.Package(t.Number, t.Title, entity?.Name ?? "", entity?.TaxCode ?? "", t.Status.GetDisplayName(), t.PackageBudget, t.EnvelopeMethod.GetDisplayName(), t.ContractType, t.ContractDurationDays, t.IsFramework, t.IsInternational,
            t.PublishedAt, t.ClosingAt, t.OpenedAt, t.AwardPrice, award?.Name, award?.TaxCode, c?.Number, c?.SignedDate, c?.Value,
            t.Bidders.OrderBy(b => b.Id).Select(b => new EgpExport.Bidder(b.Vendor?.Name ?? "", b.Vendor?.TaxCode ?? "", b.BidPrice, b.DiscountPercent, b.Submitted, b.Valid, b.Qualified, t.AwardedVendorId == b.VendorId)).ToList());
    }
}

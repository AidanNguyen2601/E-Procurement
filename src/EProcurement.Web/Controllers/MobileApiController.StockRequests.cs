using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

public record MobileStockRequest(int WarehouseId, DateTime? NeededDate, string? Purpose, List<StockRequestLineInput>? Lines);
public record MobileReason(string? Reason);

/// <summary>
/// Yêu cầu cấp phát trên điện thoại: nhân viên lập, theo dõi, hủy; trưởng bộ phận / Giám đốc duyệt ở thẻ Chờ duyệt. Dùng chính các action của web
/// nên quyền xem, quyền duyệt và quy tắc giống hệt. Xuất kho làm trên web.
/// </summary>
public partial class MobileApiController
{
    private const string StockRequestKind = "stock-request";
    private async Task<bool> MayRequestStockAsync() => !await DeniedAsync("StockRequests");

    private string StockRole => User.IsAdmin() ? AppRoles.Admin : User.IsInRole(AppRoles.Director) ? AppRoles.Director : User.IsInRole(AppRoles.Approver) ? AppRoles.Approver : "";

    private async Task AddStockRequestApprovalsAsync(List<object> items)
    {
        if (StockRole == "" || !await MayRequestStockAsync()) return;
        var dept = User.GetDepartment(); var all = StockRole != AppRoles.Approver; var me = Me;
        var list = await _db.StockRequests.AsNoTracking().Where(r => r.Status == StockRequestStatus.Pending && r.RequesterId != me && (all || r.Department == dept)).OrderBy(r => r.Id).Take(PageSize)
            .Select(r => new { r.Id, r.Number, r.Purpose, r.Department, Who = r.Requester!.FullName, r.CreatedAt, Count = r.Lines.Count }).ToListAsync();
        items.AddRange(list.Select(r => (object)new
        {
            type = StockRequestKind, r.Id, r.Number, title = r.Purpose ?? I18n.T("Yêu cầu cấp phát"), subtitle = $"{r.Who} · {r.Department} · " + I18n.T("{0} mặt hàng", r.Count),
            amount = (decimal?)null, date = (DateTime?)r.CreatedAt, urgent = false
        }));
    }

    private async Task<IActionResult> StockRequestDocumentAsync(int id)
    {
        if (!await MayRequestStockAsync()) return Forbid(MobileAuthHandler.SchemeName);
        // Details của web đã giới hạn người được xem
        if (await Web<StockRequestsController>().Details(id) is not ViewResult { Model: StockRequest r } view) return NotFound(new { error = I18n.T("Không tìm thấy hồ sơ.") });
        var onHand = (Dictionary<int, decimal>)view.ViewData["OnHand"]!;
        return await Summary(StockRequestKind, DocType.StockRequest, id, r.Number, r.Purpose ?? I18n.T("Yêu cầu cấp phát"), r.Status.GetDisplayName(), null,
            Fields(("Người lập", r.Requester?.FullName), ("Phòng ban", r.Department), ("Kho", r.Warehouse?.Name), ("Ngày cần", r.NeededDate.ToString("dd/MM/yyyy")), ("Ý kiến", r.DecisionNote)),
            r.Lines.Select(l => Line(l.Item?.Name, l.IssuedQty is decimal q ? I18n.T("Xin {0} {1}, đã xuất {2}", l.Quantity.ToQty(), l.Item?.Unit, q.ToQty())
                : I18n.T("Xin {0} {1}, kho còn {2}", l.Quantity.ToQty(), l.Item?.Unit, onHand.GetValueOrDefault(l.Id).ToQty()), null)),
            (bool)view.ViewData["MayDecide"]!);
    }

    private async Task<IActionResult> DecideStockRequestAsync(int id, MobileDecision m) =>
        await MayRequestStockAsync() ? await DecideOnWebAsync<StockRequestsController>(DocType.StockRequest, id, m, c => c.Decide(id, m.Approve, m.Comment)) : Forbid(MobileAuthHandler.SchemeName);

    [HttpGet("stock-requests")]
    public async Task<IActionResult> MyStockRequests()
    {
        if (!await MayRequestStockAsync()) return Forbid(MobileAuthHandler.SchemeName);
        var me = Me;
        var list = await _db.StockRequests.AsNoTracking().Where(r => r.RequesterId == me).OrderByDescending(r => r.Id).Take(PageSize)
            .Select(r => new { r.Id, r.Number, r.Purpose, r.NeededDate, r.Status, Warehouse = r.Warehouse!.Name, Lines = r.Lines.Count }).ToListAsync();
        var warehouses = await _db.Warehouses.AsNoTracking().Where(w => w.IsActive).OrderByDescending(w => w.IsDefault).ThenBy(w => w.Code).Select(w => new { w.Id, w.Name }).ToListAsync();
        return Ok(new
        {
            warehouses,
            items = list.Select(r => new { r.Id, r.Number, title = r.Purpose, date = r.NeededDate, status = r.Status.GetDisplayName(), r.Warehouse, r.Lines, canCancel = r.Status is StockRequestStatus.Pending or StockRequestStatus.Approved })
        });
    }

    /// <summary>Mặt hàng đang theo dõi tồn, kèm tồn của kho đã chọn</summary>
    [HttpGet("stock-requests/items")]
    public async Task<IActionResult> StockRequestItems(int warehouseId, string? q)
    {
        if (!await MayRequestStockAsync()) return Forbid(MobileAuthHandler.SchemeName);
        var query = _db.ItemStockPolicies.AsNoTracking().Where(p => p.IsActive).Select(p => p.Item!);
        if (!string.IsNullOrWhiteSpace(q)) { var k = q.Trim(); var codes = Gs1.LookupCodes(k); query = query.Where(i => i.Code.Contains(k) || i.Name.Contains(k) || codes.Contains(i.Barcode!)); }
        var items = await query.Distinct().OrderBy(i => i.Code).Take(50).Select(i => new { i.Id, i.Code, i.Name, i.Unit }).ToListAsync();
        var stock = await WarehouseStock.LoadAsync(_db, items.Select(i => i.Id).ToList());
        return Ok(items.Select(i => new { i.Id, i.Code, i.Name, i.Unit, onHand = stock.GetValueOrDefault((i.Id, warehouseId)) }));
    }

    [HttpPost("stock-requests"), Idempotent]
    public async Task<IActionResult> CreateStockRequest(MobileStockRequest m)
    {
        if (!await MayRequestStockAsync()) return Forbid(MobileAuthHandler.SchemeName);
        var web = Web<StockRequestsController>();
        var result = await web.Create(new StockRequestForm { WarehouseId = m.WarehouseId, NeededDate = (m.NeededDate ?? DateTime.Today).Date, Purpose = m.Purpose, Lines = m.Lines ?? new() });
        if (!web.ModelState.IsValid) return Fail(400, string.Join(" ", web.ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).Distinct()));
        await web.PublishEventsAsync();
        return Ok(new { id = (result as RedirectToActionResult)?.RouteValues?["id"], message = web.TempData["Success"] as string });
    }

    [HttpPost("stock-requests/{id:int}/cancel"), Idempotent]
    public async Task<IActionResult> CancelStockRequest(int id, MobileReason m)
    {
        if (!await MayRequestStockAsync()) return Forbid(MobileAuthHandler.SchemeName);
        var web = Web<StockRequestsController>();
        IActionResult result;
        try { result = await web.Cancel(id, m.Reason); }
        catch (DbUpdateConcurrencyException) { return Fail(409, "Chứng từ vừa được người khác xử lý – tải lại rồi thử lại."); }
        if (result is NotFoundResult) return NotFound(new { error = I18n.T("Không tìm thấy hồ sơ.") });
        if (result is ForbidResult) return Forbid(MobileAuthHandler.SchemeName);
        if (web.TempData["Error"] is string error) return Fail(400, error);
        await web.PublishEventsAsync();
        return Ok(new { message = I18n.T("Đã hủy yêu cầu.") });
    }
}

public record MobileIssue(List<IssueInput>? Lines);

/// <summary>Thủ kho / mua hàng xuất kho theo phiếu cấp phát đã duyệt trên điện thoại (dùng action xuất kho của web)</summary>
public partial class MobileApiController
{
    private async Task<bool> MayIssueStockAsync() => await MayStocktakeAsync() && await MayRequestStockAsync();

    [HttpGet("stock-requests/to-issue")]
    public async Task<IActionResult> StockRequestsToIssue()
    {
        if (!await MayIssueStockAsync()) return Forbid(MobileAuthHandler.SchemeName);
        var list = await _db.StockRequests.AsNoTracking().Where(r => r.Status == StockRequestStatus.Approved).OrderBy(r => r.NeededDate).ThenBy(r => r.Id).Take(PageSize)
            .Select(r => new { r.Id, r.Number, title = r.Purpose, r.Department, who = r.Requester!.FullName, warehouse = r.Warehouse!.Name, date = r.NeededDate, lines = r.Lines.Count }).ToListAsync();
        return Ok(list);
    }

    [HttpGet("stock-requests/{id:int}/issue")]
    public async Task<IActionResult> StockRequestIssueForm(int id)
    {
        if (!await MayIssueStockAsync()) return Forbid(MobileAuthHandler.SchemeName);
        if (await Web<StockRequestsController>().Details(id) is not ViewResult { Model: StockRequest r } view) return NotFound(new { error = I18n.T("Không tìm thấy hồ sơ.") });
        if (r.Status != StockRequestStatus.Approved) return Fail(409, "Chỉ xuất kho cho phiếu đã duyệt.");
        var onHand = (Dictionary<int, decimal>)view.ViewData["OnHand"]!;
        var lots = (ILookup<int, LotLeft>)view.ViewData["Lots"]!;
        return Ok(new
        {
            r.Id, r.Number, title = r.Purpose, r.Department, warehouse = r.Warehouse?.Name, auto = LotStock.Auto, none = LotStock.None,
            lines = r.Lines.Select(l => new
            {
                l.Id, name = l.Item?.Name, code = l.Item?.Code, barcode = l.Item?.Barcode, unit = l.Item?.Unit, requested = l.Quantity, onHand = onHand.GetValueOrDefault(l.Id),
                lots = lots[l.ItemId].GroupBy(x => x.Key).Select(g => new { key = g.Key, lotNo = g.First().LotNo, expiry = g.First().Expiry, qty = g.Sum(x => x.Qty), expired = g.First().Expiry < DateTime.Today })
            })
        });
    }

    [HttpPost("stock-requests/{id:int}/issue"), Idempotent]
    public async Task<IActionResult> IssueStockRequest(int id, MobileIssue m)
    {
        if (!await MayIssueStockAsync()) return Forbid(MobileAuthHandler.SchemeName);
        var web = Web<StockRequestsController>();
        IActionResult result;
        try { result = await web.Issue(id, m.Lines ?? new(), DateTime.Today); }
        catch (DbUpdateConcurrencyException) { return Fail(409, "Phiếu vừa được người khác xử lý – tải lại rồi thử lại."); }
        if (result is NotFoundResult) return NotFound(new { error = I18n.T("Không tìm thấy hồ sơ.") });
        if (web.TempData["Error"] is string error) return Fail(409, error);
        await web.PublishEventsAsync();
        return Ok(new { message = web.TempData["Success"] as string ?? I18n.T("Đã xuất kho.") });
    }
}

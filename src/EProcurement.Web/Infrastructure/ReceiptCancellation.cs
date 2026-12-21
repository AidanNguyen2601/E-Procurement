using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>
/// Hủy phiếu nhận hàng nhập sai. Phiếu được giữ lại (đánh dấu hủy) và bị bộ lọc chung loại khỏi mọi số liệu;
/// đơn hàng, đề nghị và gói mua sắm được mở lại tương ứng.
/// </summary>
public static class ReceiptCancellation
{
    /// <summary>Các lý do không được hủy (rỗng = được hủy)</summary>
    public static async Task<List<string>> ProblemsAsync(EProcDbContext db, GoodsReceipt g, PurchaseOrder po)
    {
        var errors = new List<string>();
        if (po.Status is not (PoStatus.PartiallyReceived or PoStatus.Received))
        {
            errors.Add(I18n.T("Đơn hàng không ở trạng thái đã nhận hàng nên không hủy được phiếu nhận."));
            return errors;
        }
        if (await db.VendorReturns.AnyAsync(r => r.GoodsReceiptId == g.Id && r.Status != ReturnStatus.Cancelled))
            errors.Add(I18n.T("Đã có phiếu trả hàng lập từ phiếu nhận này."));
        if (await db.QualityInspections.AnyAsync(q => q.GoodsReceiptId == g.Id && q.Status != InspectionStatus.Pending))
            errors.Add(I18n.T("Phiếu kiểm tra chất lượng của lô này đã có kết quả."));
        if (await db.VendorComplaints.AnyAsync(c => c.GoodsReceiptId == g.Id))
            errors.Add(I18n.T("Đã có khiếu nại NCC gắn với phiếu nhận này."));
        if (await db.LandedCosts.AnyAsync(c => c.GoodsReceiptId == g.Id && c.CancelledAt == null))
            errors.Add(I18n.T("Đã có chi phí mua hàng phân bổ vào phiếu nhận này – hủy chi phí trước."));
        if (await db.FixedAssets.AnyAsync(a => a.GoodsReceiptLine!.GoodsReceiptId == g.Id))
            errors.Add(I18n.T("Đã ghi tăng tài sản từ phiếu nhận này."));

        // số còn lại sau khi hủy phải đủ cho phiếu trả đang chờ và hóa đơn đã lập
        var pendingReturns = await db.VendorReturnLines.Where(l => l.VendorReturn!.PurchaseOrderId == po.Id && (l.VendorReturn.Status == ReturnStatus.Draft || l.VendorReturn.Status == ReturnStatus.Sent))
            .GroupBy(l => l.PurchaseOrderLineId).Select(x => new { x.Key, Q = x.Sum(l => l.Quantity) }).ToDictionaryAsync(x => x.Key, x => x.Q);
        var invoiced = await db.InvoiceLines.Where(l => l.Invoice!.PurchaseOrderId == po.Id && l.Invoice.Status != InvoiceStatus.Rejected)
            .GroupBy(l => l.PurchaseOrderLineId).Select(x => new { x.Key, Q = x.Sum(l => l.Quantity) }).ToDictionaryAsync(x => x.Key, x => x.Q);
        foreach (var gl in g.Lines.GroupBy(l => l.PurchaseOrderLineId))
        {
            var pl = po.Lines.First(l => l.Id == gl.Key);
            var left = pl.ReceivedQuantity - gl.Sum(l => l.QuantityAccepted);
            if (left < 0 || left < pendingReturns.GetValueOrDefault(pl.Id)) errors.Add(I18n.T("\"{0}\": số đã nhận còn lại không đủ cho số đã trả hoặc đang trả.", pl.Description));
            else if (left < invoiced.GetValueOrDefault(pl.Id)) errors.Add(I18n.T("\"{0}\": đã lập hóa đơn vượt số đã nhận còn lại. Từ chối hóa đơn trước.", pl.Description));
        }
        errors.AddRange(await StockProblemsAsync(db, g, po));
        return errors;
    }

    /// <summary>Tồn kho: không để âm, không đổi số liệu mà một đợt kiểm kê đang đếm hoặc đã chốt sau khi nhận</summary>
    private static async Task<List<string>> StockProblemsAsync(EProcDbContext db, GoodsReceipt g, PurchaseOrder po)
    {
        var errors = new List<string>();
        var byItem = g.Lines.Where(l => l.QuantityAccepted > 0)
            .Select(l => new { po.Lines.First(x => x.Id == l.PurchaseOrderLineId).ItemId, l.QuantityAccepted })
            .Where(x => x.ItemId.HasValue).GroupBy(x => x.ItemId!.Value).ToDictionary(x => x.Key, x => x.Sum(l => l.QuantityAccepted));
        var ids = byItem.Keys.ToList();
        var tracked = await db.ItemStockPolicies.AsNoTracking().Include(p => p.Item)
            .Where(p => p.IsActive && p.CompanyId == g.CompanyId && ids.Contains(p.ItemId) && p.TrackFrom <= g.ReceiptDate).ToListAsync();
        if (tracked.Count == 0) return errors;
        var wh = g.WarehouseId ?? (await db.Warehouses.AsNoTracking().FirstOrDefaultAsync(w => w.CompanyId == g.CompanyId && w.IsDefault))?.Id ?? 0;
        var trackedIds = tracked.Select(p => p.ItemId).ToList();
        if (await db.Stocktakes.AnyAsync(s => s.WarehouseId == wh
                && (s.Status == StocktakeStatus.Counting || s.Status == StocktakeStatus.PendingApproval || (s.Status == StocktakeStatus.Approved && s.DecidedAt >= g.CreatedAt))
                && s.Lines.Any(l => trackedIds.Contains(l.ItemId))))
            errors.Add(I18n.T("Kho đã hoặc đang kiểm kê các mặt hàng của phiếu này sau khi nhận. Điều chỉnh qua kiểm kê thay vì hủy phiếu."));
        var stock = await WarehouseStock.LoadAsync(db, trackedIds);
        foreach (var p in tracked)
            if (stock.GetValueOrDefault((p.ItemId, wh)) < byItem[p.ItemId])
                errors.Add(I18n.T("\"{0}\": hàng đã xuất hoặc chuyển khỏi kho, tồn không đủ để hủy phiếu.", p.Item?.Name));
        return errors;
    }

    /// <summary>Đánh dấu hủy và mở lại đơn / đề nghị / gói. Gọi sau khi <see cref="ProblemsAsync"/> không báo lỗi; người gọi lưu.</summary>
    public static async Task ApplyAsync(EProcDbContext db, GoodsReceipt g, PurchaseOrder po, int userId, string reason, Action<DocType, int, string, string?> log)
    {
        foreach (var gl in g.Lines)
        {
            var pl = po.Lines.First(l => l.Id == gl.PurchaseOrderLineId);
            pl.ReceivedQuantity = Math.Max(0, pl.ReceivedQuantity - gl.QuantityAccepted);
        }
        po.Status = po.Lines.All(l => l.ReceivedQuantity >= l.Quantity) ? PoStatus.Received
            : po.Lines.Any(l => l.ReceivedQuantity > 0) ? PoStatus.PartiallyReceived : PoStatus.Issued;
        g.CancelledAt = DateTime.Now; g.CancelledById = userId; g.CancelReason = reason;

        var inspection = await db.QualityInspections.Include(q => q.Lines).FirstOrDefaultAsync(q => q.GoodsReceiptId == g.Id);
        if (inspection != null)
        {
            db.QualityInspectionLines.RemoveRange(inspection.Lines);
            db.QualityInspections.Remove(inspection);
            db.Notifications.RemoveRange(await db.Notifications.Where(n => n.DocumentType == DocType.Inspection && n.DocumentId == inspection.Id).ToListAsync());
        }

        if (po.Status != PoStatus.Received)
        {
            if (po.PackageId.HasValue)
            {
                var p = await db.ProcurementPackages.Include(x => x.PurchaseRequests).FirstOrDefaultAsync(x => x.Id == po.PackageId.Value);
                if (p is { Status: PackageStatus.Completed })
                {
                    p.Status = PackageStatus.Executing;
                    foreach (var pr in p.PurchaseRequests.Where(r => r.Status == PrStatus.Completed)) pr.Status = PrStatus.Processing;
                    log(DocType.Package, p.Id, $"Mở lại – hủy phiếu nhận {g.Number}", null);
                }
            }
            else if (po.PurchaseRequestId.HasValue && await db.PurchaseRequests.FindAsync(po.PurchaseRequestId) is { Status: PrStatus.Completed } pr)
            {
                pr.Status = PrStatus.Processing;
                log(DocType.PR, pr.Id, $"Mở lại – hủy phiếu nhận {g.Number}", null);
            }
        }
        log(DocType.PO, po.Id, $"Hủy phiếu nhận {g.Number}", reason);
    }
}

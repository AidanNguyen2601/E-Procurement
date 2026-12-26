using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Phần hàng của RFQ chưa có NCC nhận: do để lại khi chia kết quả, hoặc do đơn hàng bị hủy / NCC từ chối</summary>
public static class RfqRemainders
{
    /// <summary>
    /// Gọi khi hủy một đơn hàng sinh từ RFQ (trước khi lưu): phần của đơn trở lại "chưa có NCC" để chuyển cho NCC khác, mời bổ sung hoặc không mua nữa.
    /// Kết quả một NCC cũng được xử lý: chuyển sang dạng phân bổ để giữ lại dấu vết NCC đã bỏ đơn. Trả về RFQ nếu có phần được trả lại.
    /// </summary>
    public static async Task<Rfq?> OrderCancelledAsync(EProcDbContext db, PurchaseOrder po)
    {
        if (po.RfqId == null) return null;
        var r = await db.Rfqs.Include(x => x.Lines).Include(x => x.Awards).Include(x => x.Vendors).ThenInclude(v => v.QuoteLines).AsSplitQuery().Where(x => x.Id == po.RfqId).OrderBy(x => x.Id).FirstOrDefaultAsync();
        if (r is not { HasResult: true }) return null;
        if (r.IsSplitAward)
        {
            var mine = r.Awards.Where(a => a.PurchaseOrderId == po.Id && a.State == RfqAwardState.Active).ToList();
            if (mine.Count == 0) return null;
            foreach (var a in mine) a.State = RfqAwardState.Voided;
        }
        else
        {
            var win = r.Vendors.FirstOrDefault(v => v.VendorId == r.AwardedVendorId);
            if (win == null || await db.PurchaseOrders.AnyAsync(p => p.RfqId == r.Id && p.Id != po.Id && p.Status != PoStatus.Cancelled)) return null;
            r.IsSplitAward = true;
            foreach (var l in r.Lines)
                r.Awards.Add(new RfqAward { RfqLineId = l.Id, VendorId = win.VendorId, Quantity = l.Quantity, UnitPrice = SplitAwards.PriceOf(win, l.Id), State = RfqAwardState.Voided, PurchaseOrderId = po.Id });
        }
        r.RemainderChangedAt = DateTime.Now;   // luôn cập nhật RFQ: người đang duyệt / chuyển phần còn lại cùng lúc sẽ gặp xung đột phiên bản
        return r;
    }

    /// <summary>RFQ này cùng các RFQ gốc và RFQ mời bổ sung của nó</summary>
    public static async Task<List<int>> FamilyAsync(EProcDbContext db, int rfqId)
    {
        var root = rfqId;
        var seen = new HashSet<int> { rfqId };
        while (await db.Rfqs.Where(r => r.Id == root).Select(r => r.ParentRfqId).FirstOrDefaultAsync() is int parent && seen.Add(parent)) root = parent;
        var res = new List<int> { root };
        for (var level = res.ToList(); level.Count > 0;)
        {
            var ids = level;
            level = (await db.Rfqs.Where(r => r.ParentRfqId != null && ids.Contains(r.ParentRfqId.Value)).Select(r => r.Id).ToListAsync()).Except(res).ToList();
            res.AddRange(level);
        }
        return res;
    }

    /// <summary>Gói còn RFQ chưa xong, hoặc còn phần chưa có NCC nhận</summary>
    public static async Task<bool> PackageOpenAsync(EProcDbContext db, int packageId) =>
        (await db.Rfqs.AsNoTracking().Include(r => r.Lines).Include(r => r.Awards).Include(r => r.Remainders).AsSplitQuery()
            .Where(r => r.PackageId == packageId && r.Status != RfqStatus.Cancelled).ToListAsync())
        .Any(r => r.Status != RfqStatus.Awarded || SplitAwards.Need(r).Count > 0);
}

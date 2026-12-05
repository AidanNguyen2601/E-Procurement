using EProcurement.Web.Models.Entities;

namespace EProcurement.Web.Infrastructure;

/// <summary>Quy tắc trả hàng cho NCC (thuần tính toán để kiểm thử)</summary>
public static class ReturnRules
{
    /// <summary>Số lượng còn trả được của một dòng: đã nhận đạt trừ phần đang chờ trả (nháp / đã gửi, chưa được NCC xác nhận)</summary>
    public static decimal Returnable(decimal receivedAccepted, decimal pendingReturns) => Math.Max(0, receivedAccepted - pendingReturns);

    /// <summary>Kiểm tra số lượng trả từng dòng; trả về danh sách lỗi (rỗng = hợp lệ)</summary>
    public static List<string> Validate(IEnumerable<(string Description, decimal Qty, decimal Returnable)> lines)
    {
        var errors = new List<string>(); var any = false;
        foreach (var (d, q, max) in lines)
        {
            if (q < 0) { errors.Add($"\"{d}\": số lượng trả không được âm."); continue; }
            if (q == 0) continue;
            any = true;
            if (q > max) errors.Add($"\"{d}\": số trả ({q:0.##}) vượt số còn trả được ({max:0.##}).");
        }
        if (!any && errors.Count == 0) errors.Add("Nhập số lượng trả cho ít nhất một dòng.");
        return errors;
    }

    /// <summary>NCC xác nhận đã nhận lại: giảm số đã nhận đạt của PO; PO đã nhận đủ chuyển về nhận một phần để giao bù</summary>
    public static void ApplyConfirmed(PurchaseOrder po, IEnumerable<VendorReturnLine> lines)
    {
        foreach (var l in lines)
        {
            var pl = po.Lines.First(x => x.Id == l.PurchaseOrderLineId);
            pl.ReceivedQuantity = Math.Max(0, pl.ReceivedQuantity - l.Quantity);
        }
        if (po.Status == PoStatus.Received && po.Lines.Any(l => l.ReceivedQuantity < l.Quantity)) po.Status = PoStatus.PartiallyReceived;
    }
}

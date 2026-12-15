using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Giá trị mới của một dòng đơn hàng do người mua nhập</summary>
public record PoLineInput(int LineId, decimal Quantity, decimal Price);

/// <summary>Quy tắc điều chỉnh / đóng đơn mua hàng đã gửi NCC (thuần tính toán để kiểm thử)</summary>
public static class PoChangeRules
{
    public static bool CanChange(PurchaseOrder po) => po.Status is PoStatus.Issued or PoStatus.PartiallyReceived;
    public static bool CanCloseShort(PurchaseOrder po) => po.Status == PoStatus.PartiallyReceived && po.Lines.Any(l => l.ReceivedQuantity > 0);

    /// <summary>Lập phiếu từ đơn hiện tại và giá trị mới (dòng không gửi lên thì giữ nguyên)</summary>
    public static PurchaseOrderChange Build(PurchaseOrder po, IEnumerable<PoLineInput> input, DateTime deliveryDate, string? address, string reason, int revision, int userId, DateTime now)
    {
        var map = input.GroupBy(i => i.LineId).ToDictionary(g => g.Key, g => g.Last());
        var ch = new PurchaseOrderChange
        {
            CompanyId = po.CompanyId, PurchaseOrderId = po.Id, Revision = revision, Reason = reason, RequestedById = userId, RequestedAt = now,
            OldDeliveryDate = po.DeliveryDate.Date, NewDeliveryDate = deliveryDate.Date, OldDeliveryAddress = po.DeliveryAddress,
            NewDeliveryAddress = string.IsNullOrWhiteSpace(address) ? po.DeliveryAddress : address.Trim(), OldTotal = po.Total
        };
        foreach (var l in po.Lines.OrderBy(l => l.SortOrder))
        {
            var n = map.GetValueOrDefault(l.Id);
            ch.Lines.Add(new PurchaseOrderChangeLine
            {
                PurchaseOrderLineId = l.Id, Description = l.Description, Unit = l.Unit, OldQuantity = l.Quantity, OldPrice = l.UnitPrice,
                NewQuantity = n == null ? l.Quantity : Math.Round(n.Quantity, 3), NewPrice = n == null ? l.UnitPrice : Math.Round(n.Price, 0)
            });
        }
        ch.NewTotal = TotalOf(ch, po.VatPercent);
        return ch;
    }

    /// <summary>Đóng đơn giao thiếu: số đặt hạ về đúng số đã nhận – ngân sách, hợp đồng khung và đối chiếu hóa đơn tự theo số thực nhận</summary>
    public static PurchaseOrderChange BuildCloseShort(PurchaseOrder po, string reason, int revision, int userId, DateTime now)
    {
        var ch = Build(po, po.Lines.Select(l => new PoLineInput(l.Id, Math.Min(l.Quantity, l.ReceivedQuantity), l.UnitPrice)), po.DeliveryDate, null, reason, revision, userId, now);
        ch.Kind = PoChangeKind.CloseShort;
        return ch;
    }

    public static decimal SubTotalOf(PurchaseOrderChange ch) => ch.Lines.Sum(l => Math.Round(l.NewQuantity * l.NewPrice, 0));
    private static decimal TotalOf(PurchaseOrderChange ch, decimal vat) { var s = SubTotalOf(ch); return s + Math.Round(s * vat / 100m, 0); }

    /// <summary>Lỗi không cho điều chỉnh. Gọi cả khi lập lẫn khi duyệt (trong lúc chờ có thể đã nhận thêm hàng / có hóa đơn).</summary>
    /// <param name="invoicedLines">Các dòng đã có hóa đơn</param>
    public static List<string> Validate(PurchaseOrder po, PurchaseOrderChange ch, IReadOnlySet<int> invoicedLines)
    {
        var e = new List<string>();
        if (ch.Lines.All(l => !l.Changed) && ch.NewDeliveryDate == ch.OldDeliveryDate && ch.NewDeliveryAddress == ch.OldDeliveryAddress)
            e.Add(I18n.T("Chưa có thay đổi nào so với đơn hiện tại."));
        if (ch.NewDeliveryDate != ch.OldDeliveryDate && ch.NewDeliveryDate < po.OrderDate.Date) e.Add(I18n.T("Ngày giao hàng phải sau ngày đặt hàng"));
        foreach (var l in ch.Lines.Where(l => l.Changed))
        {
            var pl = po.Lines.FirstOrDefault(x => x.Id == l.PurchaseOrderLineId);
            if (pl == null) { e.Add(I18n.T("Dòng \"{0}\" không còn trong đơn hàng.", l.Description)); continue; }
            if (l.NewQuantity < 0 || l.NewPrice < 0) e.Add(I18n.T("\"{0}\": số lượng và đơn giá không được âm.", l.Description));
            else if (l.NewQuantity < pl.ReceivedQuantity) e.Add(I18n.T("\"{0}\": số lượng mới ({1}) nhỏ hơn số đã nhận ({2}).", l.Description, l.NewQuantity.ToQty(), pl.ReceivedQuantity.ToQty()));
            if (l.NewPrice != l.OldPrice && (pl.ReceivedQuantity > 0 || invoicedLines.Contains(pl.Id)))
                e.Add(I18n.T("\"{0}\": đã nhận hàng hoặc đã có hóa đơn nên không đổi đơn giá – dùng hóa đơn điều chỉnh / ghi có.", l.Description));
            if (l.NewPrice != l.OldPrice && po.ContractId.HasValue)
                e.Add(I18n.T("\"{0}\": đơn giá theo hợp đồng – điều chỉnh bằng phụ lục hợp đồng.", l.Description));
        }
        if (e.Count == 0 && SubTotalOf(ch) <= 0) e.Add(I18n.T("Đơn hàng sau điều chỉnh không còn giá trị – dùng chức năng hủy đơn."));
        return e;
    }

    /// <summary>Các lý do buộc Giám đốc duyệt; rỗng = áp dụng ngay</summary>
    /// <param name="awardTotal">Giá trị (gồm VAT) trên tờ trình chỉ định đã duyệt, nếu đơn lập theo chỉ định</param>
    public static List<string> ApprovalReasons(PurchaseOrder po, PurchaseOrderChange ch, decimal directorLimit, decimal? awardTotal, string? budgetProblem, DateTime today)
    {
        var r = new List<string>();
        foreach (var l in ch.Lines.Where(l => l.NewPrice > l.OldPrice)) r.Add($"Tăng đơn giá {l.Description}: {l.OldPrice.ToMoney()} → {l.NewPrice.ToMoney()}");
        if (ch.NewTotal > ch.OldTotal && ch.NewTotal > directorLimit && !po.ContractId.HasValue) r.Add($"Giá trị tăng lên {ch.NewTotal.ToMoney()}, vượt ngưỡng {directorLimit.ToMoney()}");
        if (ch.NewTotal > ch.OldTotal && awardTotal is decimal a && ch.NewTotal > a) r.Add($"Vượt giá trị tờ trình chỉ định {a.ToMoney()}");
        if (budgetProblem != null) r.Add("Ngân sách: " + budgetProblem);
        // lùi ngày giao của đơn đã trễ là xóa căn cứ phạt chậm giao → không để người mua tự quyết
        if (ch.NewDeliveryDate > ch.OldDeliveryDate && ch.OldDeliveryDate < today) r.Add($"Lùi ngày giao của đơn đã trễ hạn ({ch.OldDeliveryDate:dd/MM/yyyy} → {ch.NewDeliveryDate:dd/MM/yyyy})");
        return r;
    }

    /// <summary>Đưa phiếu vào đơn hàng: đổi dòng, tính lại tiền, cập nhật trạng thái; điều chỉnh thường thì NCC phải xác nhận lại</summary>
    public static void Apply(PurchaseOrder po, PurchaseOrderChange ch, DateTime now)
    {
        foreach (var l in ch.Lines)
        {
            var pl = po.Lines.First(x => x.Id == l.PurchaseOrderLineId);
            pl.Quantity = l.NewQuantity; pl.UnitPrice = l.NewPrice;
        }
        po.Recalculate();
        po.DeliveryDate = ch.NewDeliveryDate; po.DeliveryAddress = ch.NewDeliveryAddress;
        po.Revision = ch.Revision; po.RevisedAt = now;
        ch.Status = PoChangeStatus.Applied; ch.NewTotal = po.Total;
        if (ch.Kind == PoChangeKind.CloseShort) po.ClosedShortAt = now;
        else { po.VendorConfirmedAt = null; po.VendorPromisedDate = null; po.VendorRejectedAt = null; po.VendorResponse = null; }
        if (po.Lines.Any(l => l.ReceivedQuantity > 0)) po.Status = po.Lines.All(l => l.ReceivedQuantity >= l.Quantity) ? PoStatus.Received : PoStatus.PartiallyReceived;
    }

    /// <summary>Tóm tắt thay đổi cho nhật ký / thông báo</summary>
    /// <param name="localize">true khi hiển thị; false khi ghi nhật ký (luôn tiếng Việt, không theo ngôn ngữ người thao tác)</param>
    public static string Summary(PurchaseOrderChange ch, bool localize = false)
    {
        string Say(string vi, params object?[] a) => localize ? I18n.T(vi, a) : string.Format(vi, a);
        var p = new List<string>();
        foreach (var l in ch.Lines.Where(l => l.Changed))
        {
            if (l.OldQuantity != l.NewQuantity) p.Add(Say("{0}: SL {1} → {2}", l.Description, l.OldQuantity.ToQty(), l.NewQuantity.ToQty()));
            if (l.OldPrice != l.NewPrice) p.Add(Say("{0}: giá {1} → {2}", l.Description, l.OldPrice.ToMoney(), l.NewPrice.ToMoney()));
        }
        if (ch.NewDeliveryDate != ch.OldDeliveryDate) p.Add(Say("giao {0:dd/MM/yyyy} → {1:dd/MM/yyyy}", ch.OldDeliveryDate, ch.NewDeliveryDate));
        if (ch.NewDeliveryAddress != ch.OldDeliveryAddress) p.Add(Say("đổi địa điểm giao"));
        p.Add(Say("tổng {0} → {1} đ", ch.OldTotal.ToMoney(), ch.NewTotal.ToMoney()));
        return string.Join("; ", p);
    }
}

/// <summary>Kết thúc đơn mua hàng: hoàn tất gói mua sắm / đề nghị khi mọi đơn liên quan đã xong</summary>
public static class PoLifecycle
{
    /// <summary>Gọi sau khi đã lưu trạng thái «Đã nhận đủ» của đơn</summary>
    public static async Task CompleteUpstreamAsync(EProcDbContext db, PurchaseOrder po, string packageAction, Action<DocType, int, string> log)
    {
        if (po.Status != PoStatus.Received) return;
        // Gói mua sắm (gồm nhiều PR) hoàn tất khi mọi PO của gói đã nhận đủ
        if (po.PackageId.HasValue)
        {
            await Packages.CompleteIfDoneAsync(db, po.PackageId.Value);
            log(DocType.Package, po.PackageId.Value, $"{packageAction} {po.Number}");
        }
        // PR hoàn tất khi mọi PO của PR đã nhận đủ / hủy
        else if (po.PurchaseRequestId.HasValue)
        {
            var allDone = await db.PurchaseOrders.Where(p => p.PurchaseRequestId == po.PurchaseRequestId)
                .AllAsync(p => p.Status == PoStatus.Received || p.Status == PoStatus.Cancelled);
            var pr = await db.PurchaseRequests.FindAsync(po.PurchaseRequestId);
            if (allDone && pr is { Status: PrStatus.Processing })
            {
                pr.Status = PrStatus.Completed;
                log(DocType.PR, pr.Id, "Hoàn tất – đã nhận đủ hàng");
            }
        }
    }
}

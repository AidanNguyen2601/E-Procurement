using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Cách xử lý khi một quy tắc phân tách nhiệm vụ bị vi phạm</summary>
public enum SodMode
{
    [System.ComponentModel.DataAnnotations.Display(Name = "Tắt")] Off = 0,
    [System.ComponentModel.DataAnnotations.Display(Name = "Cảnh báo (chỉ ghi vào báo cáo)")] Warn = 1,
    [System.ComponentModel.DataAnnotations.Display(Name = "Chặn")] Block = 2
}

public record SodDef(string Key, string Label, string Description, SodMode Default, bool CanBlock);

public class SodRuleSetting { public string Key { get; set; } = ""; public SodMode Mode { get; set; } }

/// <summary>Cấu hình ma trận phân tách nhiệm vụ (Thiết lập → lưu trong AppSettings)</summary>
public class SodSettings
{
    public List<SodRuleSetting> Rules { get; set; } = new();
    public SodMode Mode(string key) => Rules.FirstOrDefault(r => r.Key == key)?.Mode ?? Sod.Def(key)?.Default ?? SodMode.Off;
}

public record SodViolation(string Rule, DocType Type, int DocId, string DocNumber, int UserId, string UserName, DateTime At, string Detail, SodMode Mode);

/// <summary>Dữ liệu tối thiểu để kiểm tra SoD (tách khỏi CSDL để test được)</summary>
public class SodData
{
    public record Po(int Id, string Number, int? CreatorId, int? ApproverId, DateTime At);
    public record Grn(int Id, string Number, int PoId, int ReceivedById, DateTime At);
    public record Inv(int Id, string Number, int PoId, int? CreatedById, DateTime At);
    public record Pay(int Id, string Number, int? InvoiceId, int RequestedById, int? ApprovedById, int? PaidById, DateTime At);
    public record Insp(int Id, string Number, int GrnId, int InspectorId, DateTime At);
    public List<Po> Pos { get; set; } = new();
    public List<Grn> Receipts { get; set; } = new();
    public List<Inv> Invoices { get; set; } = new();
    public List<Pay> Payments { get; set; } = new();
    public List<Insp> Inspections { get; set; } = new();
    public Dictionary<int, string> Users { get; set; } = new();
}

/// <summary>
/// Ma trận phân tách nhiệm vụ (SoD) của chuỗi mua → nhận → trả tiền: một người không được giữ hai khâu xung khắc của cùng một giao dịch.
/// Mỗi quy tắc cấu hình Tắt / Cảnh báo / Chặn; vi phạm quá khứ được quét lại thành báo cáo cho kiểm toán nội bộ.
/// </summary>
public static class Sod
{
    public const string PoApprove = "po-approve", PoReceive = "po-receive", ReceivePay = "receive-pay", PayRequestApprove = "pay-req-approve",
        PayApproveRelease = "pay-approve-release", InvoiceReceive = "invoice-receive", ReceiveInspect = "receive-inspect";

    public static readonly SodDef[] Defs =
    {
        new(PoApprove, "Người lập đơn hàng ≠ người duyệt đơn hàng", "Người tạo PO không được tự duyệt PO đó", SodMode.Warn, true),
        new(PoReceive, "Người lập đơn hàng ≠ người nhận hàng", "Người đặt hàng không được ký nhận chính đơn hàng mình lập (rủi ro nhận khống)", SodMode.Warn, true),
        new(InvoiceReceive, "Người nhận hóa đơn ≠ người nhận hàng", "Người ghi nhận hóa đơn của NCC không được là người nhận hàng của cùng đơn", SodMode.Warn, false),
        new(ReceivePay, "Người nhận hàng ≠ người duyệt thanh toán", "Người ký nhận hàng không được duyệt thanh toán cho đơn hàng đó", SodMode.Warn, true),
        new(PayRequestApprove, "Người đề nghị thanh toán ≠ người duyệt thanh toán", "Không tự đề nghị – tự duyệt", SodMode.Warn, true),
        new(PayApproveRelease, "Người duyệt thanh toán ≠ người chi tiền", "Người duyệt không được trực tiếp ghi nhận chi", SodMode.Warn, true),
        new(ReceiveInspect, "Người nhận hàng ≠ người kiểm tra chất lượng", "Người ký nhận lô hàng không được tự kiểm tra chất lượng chính lô đó", SodMode.Warn, true),
    };

    public static SodDef? Def(string key) => Defs.FirstOrDefault(d => d.Key == key);

    /// <summary>Quét toàn bộ dữ liệu, trả về các vi phạm của quy tắc đang bật</summary>
    public static List<SodViolation> Evaluate(SodData d, SodSettings s)
    {
        var res = new List<SodViolation>();
        string Name(int id) => d.Users.TryGetValue(id, out var n) ? n : "#" + id;
        void Add(string rule, DocType t, int docId, string number, int user, DateTime at, string detail)
        {
            var mode = s.Mode(rule);
            if (mode != SodMode.Off) res.Add(new SodViolation(rule, t, docId, number, user, Name(user), at, detail, mode));
        }
        var pos = d.Pos.ToDictionary(p => p.Id);
        foreach (var p in d.Pos.Where(p => p.CreatorId.HasValue && p.CreatorId == p.ApproverId))
            Add(PoApprove, DocType.PO, p.Id, p.Number, p.CreatorId!.Value, p.At, "Người lập PO cũng là người duyệt");
        foreach (var g in d.Receipts.Where(g => pos.TryGetValue(g.PoId, out var p) && p.CreatorId == g.ReceivedById))
            Add(PoReceive, DocType.PO, g.PoId, pos[g.PoId].Number, g.ReceivedById, g.At, $"Người lập PO cũng nhận hàng ({g.Number})");
        var receiversByPo = d.Receipts.GroupBy(g => g.PoId).ToDictionary(g => g.Key, g => g.Select(x => x.ReceivedById).ToHashSet());
        foreach (var i in d.Invoices.Where(i => i.CreatedById.HasValue && receiversByPo.TryGetValue(i.PoId, out var r) && r.Contains(i.CreatedById.Value)))
            Add(InvoiceReceive, DocType.Invoice, i.Id, i.Number, i.CreatedById!.Value, i.At, "Người ghi nhận hóa đơn cũng là người nhận hàng của đơn");
        var grnReceiver = d.Receipts.ToDictionary(g => g.Id, g => g.ReceivedById);
        foreach (var q in d.Inspections.Where(q => grnReceiver.TryGetValue(q.GrnId, out var rcv) && rcv == q.InspectorId))
            Add(ReceiveInspect, DocType.Inspection, q.Id, q.Number, q.InspectorId, q.At, "Người nhận hàng cũng là người kiểm tra chất lượng lô đó");
        var invPo = d.Invoices.ToDictionary(i => i.Id, i => i.PoId);
        foreach (var p in d.Payments)
        {
            if (p.ApprovedById.HasValue && p.InvoiceId.HasValue && invPo.TryGetValue(p.InvoiceId.Value, out var po) && receiversByPo.TryGetValue(po, out var rec) && rec.Contains(p.ApprovedById.Value))
                Add(ReceivePay, DocType.Payment, p.Id, p.Number, p.ApprovedById.Value, p.At, "Người nhận hàng của đơn cũng duyệt thanh toán");
            if (p.ApprovedById.HasValue && p.ApprovedById == p.RequestedById)
                Add(PayRequestApprove, DocType.Payment, p.Id, p.Number, p.RequestedById, p.At, "Tự đề nghị – tự duyệt");
            if (p.ApprovedById.HasValue && p.ApprovedById == p.PaidById)
                Add(PayApproveRelease, DocType.Payment, p.Id, p.Number, p.PaidById!.Value, p.At, "Người duyệt cũng là người chi");
        }
        return res.OrderByDescending(v => v.At).ToList();
    }

    /// <summary>Kiểm tra phòng ngừa: trả về thông báo nếu quy tắc ở chế độ Chặn và <paramref name="userId"/> nằm trong nhóm xung khắc</summary>
    public static string? Guard(SodSettings s, string rule, int userId, IEnumerable<int?> conflicting, string what)
    {
        if (s.Mode(rule) != SodMode.Block || !conflicting.Contains(userId)) return null;
        return I18n.T("Phân tách nhiệm vụ: {0}. Quy tắc \"{1}\" đang ở chế độ chặn – chuyển cho người khác xử lý.", what, I18n.T(Def(rule)?.Label ?? rule));
    }

    // ------------------------------------------------------------------ nạp dữ liệu
    public static async Task<SodSettings> SettingsAsync(SettingsStore store) => await store.GetAsync(SettingsStore.Sod, () => new SodSettings());

    public static async Task<SodData> LoadAsync(EProcDbContext db, DateTime from)
    {
        var data = new SodData { Users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.FullName) };
        // Thanh toán trong kỳ có thể thuộc hóa đơn / PO lập trước kỳ → nạp cả PO, phiếu nhận, hóa đơn liên quan
        var payments = await db.Payments.AsNoTracking().Where(p => p.RequestedAt >= from)
            .Select(p => new SodData.Pay(p.Id, p.Number, p.InvoiceId, p.RequestedById, p.ApprovedById, p.PaidById, p.RequestedAt)).ToListAsync();
        var payInvIds = payments.Select(p => p.InvoiceId).Distinct().ToList();
        var payPoIds = await db.Invoices.AsNoTracking().Where(i => payInvIds.Contains(i.Id)).Select(i => i.PurchaseOrderId).ToListAsync();
        var pos = await db.PurchaseOrders.AsNoTracking().Where(p => p.CreatedAt >= from || payPoIds.Contains(p.Id)).Select(p => new { p.Id, p.Number, p.CreatedAt }).ToListAsync();
        var ids = pos.Select(p => p.Id).ToList();
        var hist = await db.ApprovalHistories.AsNoTracking().Where(h => h.DocumentType == DocType.PO && ids.Contains(h.DocumentId))
            .Select(h => new { h.Id, h.DocumentId, h.UserId, h.Action }).ToListAsync();
        data.Pos = pos.Select(p =>
        {
            var hs = hist.Where(h => h.DocumentId == p.Id).OrderBy(h => h.Id).ToList();
            return new SodData.Po(p.Id, p.Number, hs.FirstOrDefault()?.UserId, hs.LastOrDefault(h => h.Action == "Giám đốc duyệt" || h.Action.StartsWith("Duyệt bước", StringComparison.Ordinal))?.UserId, p.CreatedAt);
        }).ToList();
        data.Receipts = await db.GoodsReceipts.AsNoTracking().Where(g => ids.Contains(g.PurchaseOrderId)).Select(g => new SodData.Grn(g.Id, g.Number, g.PurchaseOrderId, g.ReceivedById, g.CreatedAt)).ToListAsync();
        data.Invoices = await db.Invoices.AsNoTracking().Where(i => ids.Contains(i.PurchaseOrderId)).Select(i => new SodData.Inv(i.Id, i.Number, i.PurchaseOrderId, i.CreatedById, i.CreatedAt)).ToListAsync();
        data.Payments = payments;
        var grnIds = data.Receipts.Select(g => g.Id).ToList();
        data.Inspections = await db.QualityInspections.AsNoTracking().Where(q => q.InspectorId != null && grnIds.Contains(q.GoodsReceiptId))
            .Select(q => new SodData.Insp(q.Id, q.Number, q.GoodsReceiptId, q.InspectorId!.Value, q.InspectedAt ?? q.CreatedAt)).ToListAsync();
        return data;
    }

    /// <summary>Người lập PO = người ghi nhật ký đầu tiên của PO</summary>
    public static async Task<int?> PoCreatorAsync(EProcDbContext db, int poId) =>
        await db.ApprovalHistories.AsNoTracking().Where(h => h.DocumentType == DocType.PO && h.DocumentId == poId).OrderBy(h => h.Id).Select(h => (int?)h.UserId).FirstOrDefaultAsync();
}

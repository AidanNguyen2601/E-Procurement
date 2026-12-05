using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Data;

/// <summary>Dữ liệu mẫu kiểm tra chất lượng đầu vào (lô / hạn dùng / bảo hành) và khiếu nại NCC. Mọi bản ghi mang dấu "[Mẫu] ".</summary>
public static class SampleQuality
{
    public const string Marker = "[Mẫu] ";

    public static async Task<List<string>> LoadAsync(EProcDbContext db)
    {
        var done = new List<string>();
        if (await db.VendorComplaints.AnyAsync(c => c.Description.StartsWith(Marker))) return done;
        using var _noAudit = AuditScope.Suppress();
        var buyer = await db.Users.FirstOrDefaultAsync(u => u.Username == "buyer");
        if (buyer == null) return done;
        var inspected = db.QualityInspections.Select(q => q.GoodsReceiptId);
        var grns = await db.GoodsReceipts.Include(g => g.Lines).Include(g => g.PurchaseOrder)
            .Where(g => g.PurchaseOrder!.Number.StartsWith(SampleDataSeeder.Prefix) && g.PurchaseOrder.VendorId != null && g.Lines.Any(l => l.QuantityAccepted >= 2) && !inspected.Contains(g.Id))
            .OrderBy(g => g.Id).Take(3).ToListAsync();
        if (grns.Count < 3) return done;

        // Lô, hạn dùng, bảo hành trên các dòng nhận mẫu
        foreach (var g in grns)
            foreach (var (l, i) in g.Lines.Where(x => x.QuantityAccepted > 0).Select((x, i) => (x, i)))
            { l.LotNo = $"MAU-LOT-{g.Id}-{i + 1}"; l.ExpiryDate = g.ReceiptDate.Date.AddMonths(18); l.WarrantyMonths = i == 0 ? 12 : 24; }
        await db.SaveChangesAsync();

        async Task<QualityInspection> Inspect(GoodsReceipt g, InspectionStatus st, decimal defect, string? note)
        {
            var qi = new QualityInspection
            {
                Number = await DocNumbers.NextAsync(db.QualityInspections.Select(x => x.Number), "KT"), GoodsReceiptId = g.Id, PurchaseOrderId = g.PurchaseOrderId, VendorId = g.PurchaseOrder!.VendorId!.Value,
                Status = st, Note = note == null ? null : Marker + note
            };
            var first = true;
            foreach (var l in g.Lines.Where(x => x.QuantityAccepted > 0))
            {
                var d = first && st != InspectionStatus.Pending ? defect : 0; first = false;
                qi.Lines.Add(new QualityInspectionLine
                {
                    GoodsReceiptLineId = l.Id, QuantityInspected = l.QuantityAccepted, QuantityDefect = st == InspectionStatus.Pending ? 0 : Math.Min(d, l.QuantityAccepted),
                    DefectReason = d > 0 ? Marker + "Móp méo, trầy xước vỏ" : null
                });
            }
            if (st != InspectionStatus.Pending) { qi.InspectorId = buyer.Id; qi.InspectedAt = DateTime.Now.AddDays(-1); }
            db.QualityInspections.Add(qi); await db.SaveChangesAsync();
            db.ApprovalHistories.Add(new ApprovalHistory { DocumentType = DocType.Inspection, DocumentId = qi.Id, UserId = buyer.Id, Action = $"Lập phiếu kiểm tra chất lượng cho {g.Number}", CreatedAt = DateTime.Now.AddDays(-2) });
            await db.SaveChangesAsync();
            return qi;
        }
        await Inspect(grns[0], InspectionStatus.Pending, 0, null);
        var failed = await Inspect(grns[1], InspectionStatus.Failed, 2, "Lô có nhiều sản phẩm móp méo");
        await Inspect(grns[2], InspectionStatus.Passed, 0, "Đạt yêu cầu");

        async Task Complain(GoodsReceipt g, QualityInspection? qi, ComplaintType type, ComplaintSeverity sev, ComplaintStatus st, string title, string desc)
        {
            var sent = DateTime.Today.AddDays(st == ComplaintStatus.Sent ? -(ComplaintRules.SlaDays(sev) + 2) : -3);
            var c = new VendorComplaint
            {
                Number = await DocNumbers.NextAsync(db.VendorComplaints.Select(x => x.Number), "KN"), VendorId = g.PurchaseOrder!.VendorId!.Value, PurchaseOrderId = g.PurchaseOrderId, GoodsReceiptId = g.Id,
                QualityInspectionId = qi?.Id, Type = type, Severity = sev, Status = st, Title = Marker + title, Description = Marker + desc, DesiredResolution = "Đổi hàng mới hoặc giảm giá", CreatedById = buyer.Id, CreatedAt = sent
            };
            if (st != ComplaintStatus.Open) { c.SentAt = sent; c.ResponseDueDate = ComplaintRules.DueDate(sev, sent); }
            if (st == ComplaintStatus.Responded)
            {
                c.RootCause = Marker + "Đóng gói không đủ đệm chống va đập"; c.CorrectiveAction = Marker + "Đổi lô mới trong 5 ngày"; c.PreventiveAction = Marker + "Bổ sung kiểm tra đóng gói trước khi xuất kho";
                c.ExpectedCompletion = DateTime.Today.AddDays(5); c.RespondedAt = DateTime.Now.AddDays(-1); c.ResponseRound = 1;
            }
            db.VendorComplaints.Add(c); await db.SaveChangesAsync();
            db.ApprovalHistories.Add(new ApprovalHistory { DocumentType = DocType.Complaint, DocumentId = c.Id, UserId = buyer.Id, Action = "Lập khiếu nại " + c.Number, CreatedAt = sent });
            await db.SaveChangesAsync();
        }
        await Complain(grns[1], failed, ComplaintType.Quality, ComplaintSeverity.Major, ComplaintStatus.Responded, "Hàng móp méo khi nhận", "Lô hàng có nhiều sản phẩm móp méo, không đạt kiểm tra đầu vào.");
        await Complain(grns[0], null, ComplaintType.Delivery, ComplaintSeverity.Minor, ComplaintStatus.Sent, "Giao thiếu phụ kiện", "Thiếu phụ kiện đi kèm so với phiếu giao hàng – quá hạn phản hồi.");
        await Complain(grns[2], null, ComplaintType.Warranty, ComplaintSeverity.Minor, ComplaintStatus.Open, "Yêu cầu bảo hành thiết bị", "Thiết bị lỗi nguồn trong thời hạn bảo hành, chưa gửi NCC.");
        done.Add("3 phiếu kiểm tra chất lượng (chờ / không đạt / đạt), 3 khiếu nại NCC, lô và bảo hành trên phiếu nhận");
        return done;
    }

    public static async Task RemoveAsync(EProcDbContext db)
    {
        var cIds = await db.VendorComplaints.Where(c => c.Description.StartsWith(Marker) || c.PurchaseOrder!.Number.StartsWith(SampleDataSeeder.Prefix)).Select(c => c.Id).ToListAsync();
        var qIds = await db.QualityInspections.Where(q => (q.Note != null && q.Note.StartsWith(Marker)) || q.PurchaseOrder!.Number.StartsWith(SampleDataSeeder.Prefix)).Select(q => q.Id).ToListAsync();
        await db.ApprovalHistories.Where(h => (h.DocumentType == DocType.Complaint && cIds.Contains(h.DocumentId)) || (h.DocumentType == DocType.Inspection && qIds.Contains(h.DocumentId))).ExecuteDeleteAsync();
        await db.VendorComplaints.Where(c => cIds.Contains(c.Id)).ExecuteDeleteAsync();
        await db.QualityInspectionPhotos.Where(p => qIds.Contains(p.QualityInspectionId)).ExecuteDeleteAsync();
        await db.QualityInspectionLines.Where(l => qIds.Contains(l.QualityInspectionId)).ExecuteDeleteAsync();
        await db.QualityInspections.Where(q => qIds.Contains(q.Id)).ExecuteDeleteAsync();
    }
}

using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Data;

/// <summary>
/// Dữ liệu mẫu trả hàng cho NCC và hóa đơn ghi có. Chỉ tạo chứng từ ở các bước chưa làm thay đổi số liệu PO
/// (phiếu trả nháp / đã gửi; ghi có chờ xác nhận và đã xác nhận) nên gỡ mẫu không phải khôi phục gì. Mọi bản ghi mang dấu "[Mẫu] ".
/// </summary>
public static class SampleReturns
{
    public const string Marker = "[Mẫu] ";

    public static async Task<List<string>> LoadAsync(EProcDbContext db)
    {
        var done = new List<string>();
        if (await db.VendorReturns.AnyAsync(r => r.Note != null && r.Note.StartsWith(Marker))) return done;
        using var _noAudit = AuditScope.Suppress();
        var buyer = await db.Users.FirstOrDefaultAsync(u => u.Username == "buyer");
        var accountant = await db.Users.FirstOrDefaultAsync(u => u.Role == AppRoles.Accountant);
        if (buyer == null || accountant == null) return done;
        var pos = await db.PurchaseOrders.Include(p => p.Lines).Where(p => (p.Status == PoStatus.Received || p.Status == PoStatus.PartiallyReceived) && p.VendorId != null && p.Number.StartsWith(SampleDataSeeder.Prefix) && !p.Number.StartsWith("MAU-PO-BT-"))
            .OrderBy(p => p.Id).Take(40).ToListAsync();
        pos = pos.Where(p => p.Lines.Any(l => l.ReceivedQuantity >= 1)).Take(3).ToList();
        if (pos.Count < 3) return done;

        async Task<VendorReturn> Return(PurchaseOrder po, ReturnReason reason, ReturnStatus st, string note)
        {
            var l = po.Lines.First(x => x.ReceivedQuantity >= 1);
            var r = new VendorReturn
            {
                Number = await DocNumbers.NextAsync(db.VendorReturns.Select(x => x.Number), "TH"), PurchaseOrderId = po.Id, VendorId = po.VendorId!.Value, Reason = reason, Status = st,
                Note = Marker + note, CreatedById = buyer.Id, ReturnDate = DateTime.Today.AddDays(-2), CreatedAt = DateTime.Now.AddDays(-2)
            };
            r.Lines.Add(new VendorReturnLine { PurchaseOrderLineId = l.Id, Quantity = 1, UnitPrice = l.UnitPrice, Note = Marker + "Lỗi ngoại quan" });
            db.VendorReturns.Add(r); await db.SaveChangesAsync();
            db.ApprovalHistories.Add(new ApprovalHistory { DocumentType = DocType.VendorReturn, DocumentId = r.Id, UserId = buyer.Id, Action = "Lập phiếu trả hàng", Comment = r.Reason.GetDisplayName(), CreatedAt = r.CreatedAt });
            if (st == ReturnStatus.Sent) db.ApprovalHistories.Add(new ApprovalHistory { DocumentType = DocType.VendorReturn, DocumentId = r.Id, UserId = buyer.Id, Action = "Đã gửi trả hàng cho NCC", CreatedAt = r.CreatedAt.AddHours(3) });
            await db.SaveChangesAsync();
            return r;
        }
        await Return(pos[0], ReturnReason.Defective, ReturnStatus.Draft, "Màn hình trầy xước khi nhận, chờ gửi trả");
        await Return(pos[1], ReturnReason.WrongItem, ReturnStatus.Sent, "Giao sai quy cách, đã gửi trả chờ NCC xác nhận");

        async Task Note(PurchaseOrder po, CreditNoteKind kind, CreditNoteStatus st, string no, decimal sub, string note)
        {
            var vat = Math.Round(sub * po.VatPercent / 100m, 0);
            var c = new VendorCreditNote
            {
                Number = await DocNumbers.NextAsync(db.VendorCreditNotes.Select(x => x.Number), "GC"), VendorId = po.VendorId!.Value, PurchaseOrderId = po.Id, Kind = kind, CreditNoteNo = no,
                NoteDate = DateTime.Today.AddDays(-1), SubTotal = sub, VatAmount = vat, Total = sub + vat, Note = Marker + note, Status = st, CreatedById = buyer.Id, CreatedAt = DateTime.Now.AddDays(-1)
            };
            if (st != CreditNoteStatus.Received) { c.DecidedById = accountant.Id; c.DecidedAt = DateTime.Now.AddHours(-20); c.DecisionNote = Marker + "Đã đối chiếu hóa đơn điều chỉnh của NCC"; }
            db.VendorCreditNotes.Add(c); await db.SaveChangesAsync();
            db.ApprovalHistories.Add(new ApprovalHistory { DocumentType = DocType.CreditNote, DocumentId = c.Id, UserId = buyer.Id, Action = $"Ghi nhận hóa đơn ghi có {c.CreditNoteNo} – {c.Total:N0} đ", CreatedAt = c.CreatedAt });
            if (st != CreditNoteStatus.Received) db.ApprovalHistories.Add(new ApprovalHistory { DocumentType = DocType.CreditNote, DocumentId = c.Id, UserId = accountant.Id, Action = "Xác nhận hóa đơn ghi có – sẽ trừ vào thanh toán kế tiếp của NCC", CreatedAt = c.DecidedAt!.Value });
            await db.SaveChangesAsync();
        }
        var cap = Math.Min(pos[2].Total, 4_000_000m) / (1 + pos[2].VatPercent / 100m);
        await Note(pos[2], CreditNoteKind.PriceAdjustment, CreditNoteStatus.Received, "MAU-GC-001", Math.Round(cap / 4, 0), "NCC điều chỉnh giảm đơn giá sau đàm phán – chờ kế toán xác nhận");
        await Note(pos[1], CreditNoteKind.Discount, CreditNoteStatus.Confirmed, "MAU-GC-002", Math.Round(cap / 8, 0), "Chiết khấu thanh toán sớm – tự trừ vào thanh toán kế tiếp");
        done.Add("2 phiếu trả hàng NCC, 2 hóa đơn ghi có");
        return done;
    }

    public static async Task RemoveAsync(EProcDbContext db)
    {
        // Gồm cả chứng từ người dùng lập thêm trên PO mẫu (chúng không còn ý nghĩa khi PO mẫu bị gỡ)
        var rIds = await db.VendorReturns.Where(r => (r.Note != null && r.Note.StartsWith(Marker)) || r.PurchaseOrder!.Number.StartsWith(SampleDataSeeder.Prefix)).Select(r => r.Id).ToListAsync();
        var cIds = await db.VendorCreditNotes.Where(c => (c.Note != null && c.Note.StartsWith(Marker)) || c.PurchaseOrder!.Number.StartsWith(SampleDataSeeder.Prefix) || (c.VendorReturnId != null && rIds.Contains(c.VendorReturnId.Value))).Select(c => c.Id).ToListAsync();
        await db.ApprovalHistories.Where(h => (h.DocumentType == DocType.VendorReturn && rIds.Contains(h.DocumentId)) || (h.DocumentType == DocType.CreditNote && cIds.Contains(h.DocumentId))).ExecuteDeleteAsync();
        await db.VendorCreditNotes.Where(c => cIds.Contains(c.Id)).ExecuteDeleteAsync();
        await db.VendorReturnLines.Where(l => rIds.Contains(l.VendorReturnId)).ExecuteDeleteAsync();
        await db.VendorReturns.Where(r => rIds.Contains(r.Id)).ExecuteDeleteAsync();
    }
}

using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Data;

/// <summary>
/// Dữ liệu mẫu kế toán cuối kỳ: đề nghị chuyển ngân sách (chờ duyệt / từ chối – không làm đổi số ngân sách) và một NCC nước ngoài
/// với đề nghị thanh toán chờ duyệt để xem khấu trừ thuế. Mọi bản ghi mang dấu "[Mẫu] " hoặc mã MAU-FCT.
/// </summary>
public static class SampleFinance
{
    public const string Marker = "[Mẫu] ";
    public const string VendorCode = "MAU-FCT";
    private const string BudgetNote = "Dữ liệu mẫu"; // trùng SampleDataSeeder.Builder.BudgetNote

    public static async Task<List<string>> LoadAsync(EProcDbContext db)
    {
        var done = new List<string>();
        if (await db.Vendors.AnyAsync(v => v.Code == VendorCode)) return done;
        using var _noAudit = AuditScope.Suppress();
        var buyer = await db.Users.FirstOrDefaultAsync(u => u.Username == "buyer");
        var director = await db.Users.FirstOrDefaultAsync(u => u.Role == AppRoles.Director);
        if (buyer == null || director == null) return done;

        var year = DateTime.Today.Year;
        var pools = await db.Budgets.Where(b => b.Year == year && b.Note == BudgetNote && b.CategoryId == null && b.Amount > 100_000_000).OrderBy(b => b.Id).Take(2).ToListAsync();
        if (pools.Count == 2)
        {
            async Task Transfer(BudgetTransferStatus st, decimal amount, string reason, string? decision)
            {
                var t = new BudgetTransfer
                {
                    Number = await DocNumbers.NextAsync(db.BudgetTransfers.Select(x => x.Number), "CNS"), FromBudgetId = pools[0].Id, ToBudgetId = pools[1].Id, Amount = amount, Reason = Marker + reason,
                    Status = st, RequestedById = buyer.Id, CreatedAt = DateTime.Now.AddDays(-2)
                };
                if (st != BudgetTransferStatus.Requested) { t.DecidedById = director.Id; t.DecidedAt = DateTime.Now.AddDays(-1); t.DecisionNote = decision; }
                db.BudgetTransfers.Add(t); await db.SaveChangesAsync();
                db.ApprovalHistories.Add(new ApprovalHistory { DocumentType = DocType.BudgetTransfer, DocumentId = t.Id, UserId = buyer.Id, Action = $"Đề nghị chuyển ngân sách {t.Number}: {amount:N0} đ", Comment = t.Reason, CreatedAt = t.CreatedAt });
                if (st != BudgetTransferStatus.Requested) db.ApprovalHistories.Add(new ApprovalHistory { DocumentType = DocType.BudgetTransfer, DocumentId = t.Id, UserId = director.Id, Action = "Từ chối chuyển ngân sách " + t.Number, Comment = decision, CreatedAt = t.DecidedAt!.Value });
                await db.SaveChangesAsync();
            }
            await Transfer(BudgetTransferStatus.Requested, 30_000_000, "Bổ sung nhu cầu phát sinh quý này", null);
            await Transfer(BudgetTransferStatus.Rejected, 80_000_000, "Điều chuyển lớn chưa có căn cứ", "Chưa đủ căn cứ, bổ sung kế hoạch chi tiết");
            done.Add("2 đề nghị chuyển ngân sách (chờ duyệt, từ chối)");
        }

        var v = new Vendor
        {
            Code = VendorCode, Name = "[Mẫu] Global Tech Solutions Pte. Ltd. (nhà thầu nước ngoài)", TaxCode = "9999900001", Address = "Singapore", Status = VendorStatus.Approved,
            TaxProfile = TaxProfile.ForeignContractor, SupplyKind = SupplyKind.Services, Note = Marker + "NCC mẫu để thử khấu trừ thuế nhà thầu", CreatedAt = DateTime.Now.AddDays(-30)
        };
        db.Vendors.Add(v); await db.SaveChangesAsync();
        var pay = new Payment
        {
            Number = await DocNumbers.NextAsync(db.Payments.Select(x => x.Number), "MAU-TT-FCT"), VendorId = v.Id, Type = PaymentType.Advance, Status = PaymentStatus.Requested,
            Amount = 100_000_000, NetAmount = 100_000_000, Note = Marker + "Thanh toán dịch vụ tư vấn cho nhà thầu nước ngoài – duyệt để thấy thuế được khấu trừ", RequestedById = buyer.Id, RequestedAt = DateTime.Now.AddDays(-1)
        };
        db.Payments.Add(pay); await db.SaveChangesAsync();
        db.ApprovalHistories.Add(new ApprovalHistory { DocumentType = DocType.Payment, DocumentId = pay.Id, UserId = buyer.Id, Action = "Đề nghị thanh toán 100.000.000 đ", Comment = pay.Note, CreatedAt = pay.RequestedAt });
        await db.SaveChangesAsync();
        done.Add("NCC nước ngoài mẫu với đề nghị thanh toán chờ duyệt (thử khấu trừ thuế)");
        return done;
    }

    public static async Task RemoveAsync(EProcDbContext db)
    {
        var tIds = await db.BudgetTransfers.Where(t => t.Reason.StartsWith(Marker) || t.FromBudget!.Note == BudgetNote || t.ToBudget!.Note == BudgetNote).Select(t => t.Id).ToListAsync();
        await db.ApprovalHistories.Where(h => h.DocumentType == DocType.BudgetTransfer && tIds.Contains(h.DocumentId)).ExecuteDeleteAsync();
        await db.BudgetTransfers.Where(t => tIds.Contains(t.Id)).ExecuteDeleteAsync();
        var vIds = await db.Vendors.Where(v => v.Code == VendorCode).Select(v => v.Id).ToListAsync();
        var pIds = await db.Payments.Where(p => vIds.Contains(p.VendorId)).Select(p => p.Id).ToListAsync();
        await db.ApprovalHistories.Where(h => h.DocumentType == DocType.Payment && pIds.Contains(h.DocumentId)).ExecuteDeleteAsync();
        await db.Payments.Where(p => pIds.Contains(p.Id)).ExecuteDeleteAsync();
        await db.VendorRiskSnapshots.Where(s => vIds.Contains(s.VendorId)).ExecuteDeleteAsync();
        await db.VendorEvaluations.Where(e => vIds.Contains(e.VendorId)).ExecuteDeleteAsync();
        await db.VendorDocuments.Where(d => vIds.Contains(d.VendorId)).ExecuteDeleteAsync();
        await db.VendorFinancials.Where(f => vIds.Contains(f.VendorId)).ExecuteDeleteAsync();
        await db.VendorCategories.Where(c => vIds.Contains(c.VendorId)).ExecuteDeleteAsync();
        await db.Vendors.Where(v => vIds.Contains(v.Id)).ExecuteDeleteAsync();
    }
}

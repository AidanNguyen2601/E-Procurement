using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Data;

/// <summary>Dữ liệu mẫu nghiệm thu dịch vụ (nháp / đã nghiệm thu / từ chối) và bình luận có @mention. Mọi bản ghi mang dấu "[Mẫu] ".</summary>
public static class SampleCollab
{
    public const string Marker = "[Mẫu] ";

    public static async Task<List<string>> LoadAsync(EProcDbContext db)
    {
        var done = new List<string>();
        if (await db.ServiceEntries.AnyAsync(s => s.Title.StartsWith(Marker))) return done;
        using var _noAudit = AuditScope.Suppress();
        var buyer = await db.Users.FirstOrDefaultAsync(u => u.Username == "buyer");
        var director = await db.Users.FirstOrDefaultAsync(u => u.Role == AppRoles.Director);
        if (buyer == null || director == null) return done;
        var contract = await db.Contracts.Include(c => c.Milestones).Where(c => c.Number.StartsWith(SampleDataSeeder.Prefix) && c.Status == ContractStatus.Active && !c.IsFramework && c.Value > 10_000_000).OrderBy(c => c.Id).FirstOrDefaultAsync();
        if (contract == null) return done;
        var ms = contract.Milestones.OrderBy(m => m.SortOrder).FirstOrDefault();

        async Task<ServiceEntry> Entry(string title, ServiceEntryStatus st, string[] lines, bool[] accepted, string? note)
        {
            var e = new ServiceEntry
            {
                Number = await DocNumbers.NextAsync(db.ServiceEntries.Select(x => x.Number), "NTDV"), ContractId = contract.Id, MilestoneId = ms?.Id, Title = Marker + title, Description = Marker + "Dịch vụ thực hiện theo hợp đồng trong kỳ",
                PeriodFrom = DateTime.Today.AddDays(-35), PeriodTo = DateTime.Today.AddDays(-5), Status = st, CreatedById = buyer.Id, CreatedAt = DateTime.Now.AddDays(-4)
            };
            for (var i = 0; i < lines.Length; i++) e.Lines.Add(new ServiceEntryLine { Description = Marker + lines[i], Unit = "tháng", Quantity = 1, UnitPrice = 2_000_000 * (i + 1), Amount = 2_000_000 * (i + 1), Accepted = accepted[i] });
            if (st is ServiceEntryStatus.Confirmed or ServiceEntryStatus.Rejected) { e.DecidedById = director.Id; e.DecidedAt = DateTime.Now.AddDays(-2); e.DecisionNote = note; }
            db.ServiceEntries.Add(e); await db.SaveChangesAsync();
            db.ApprovalHistories.Add(new ApprovalHistory { DocumentType = DocType.ServiceEntry, DocumentId = e.Id, UserId = buyer.Id, Action = "Lập biên bản nghiệm thu dịch vụ " + e.Number, CreatedAt = e.CreatedAt });
            if (st == ServiceEntryStatus.Confirmed) db.ApprovalHistories.Add(new ApprovalHistory { DocumentType = DocType.ServiceEntry, DocumentId = e.Id, UserId = director.Id, Action = "Nghiệm thu " + ServiceEntryRules.AcceptedTotal(e.Lines).ToString("N0") + " đ", Comment = note, CreatedAt = e.DecidedAt!.Value });
            if (st == ServiceEntryStatus.Rejected) db.ApprovalHistories.Add(new ApprovalHistory { DocumentType = DocType.ServiceEntry, DocumentId = e.Id, UserId = director.Id, Action = "Từ chối nghiệm thu", Comment = note, CreatedAt = e.DecidedAt!.Value });
            await db.SaveChangesAsync();
            return e;
        }
        var draft = await Entry("Bảo trì hệ thống tháng này", ServiceEntryStatus.Draft, new[] { "Bảo trì định kỳ", "Hỗ trợ sự cố" }, new[] { true, true }, null);
        await Entry("Bảo trì hệ thống kỳ trước", ServiceEntryStatus.Confirmed, new[] { "Bảo trì định kỳ", "Hỗ trợ sự cố", "Báo cáo hiệu năng" }, new[] { true, true, false }, "Báo cáo hiệu năng chưa đạt, không tính");
        await Entry("Tư vấn tối ưu quy trình", ServiceEntryStatus.Rejected, new[] { "Tư vấn quy trình" }, new[] { false }, "Chưa bàn giao tài liệu");

        db.DocComments.Add(new DocComment { DocumentType = DocType.ServiceEntry, DocumentId = draft.Id, UserId = buyer.Id, Body = Marker + $"@{director.Username} nhờ anh xem và nghiệm thu giúp, đã đủ chứng từ.", CreatedAt = DateTime.Now.AddDays(-3) });
        db.DocComments.Add(new DocComment { DocumentType = DocType.ServiceEntry, DocumentId = draft.Id, UserId = director.Id, Body = Marker + "Đã xem, sẽ xử lý trong ngày.", CreatedAt = DateTime.Now.AddDays(-3).AddHours(2) });
        await db.SaveChangesAsync();
        done.Add("3 biên bản nghiệm thu dịch vụ (nháp / đã nghiệm thu / từ chối), 2 bình luận mẫu có @mention");
        return done;
    }

    public static async Task RemoveAsync(EProcDbContext db)
    {
        var eIds = await db.ServiceEntries.Where(s => s.Title.StartsWith(Marker) || s.Contract!.Number.StartsWith(SampleDataSeeder.Prefix)).Select(s => s.Id).ToListAsync();
        await db.ApprovalHistories.Where(h => h.DocumentType == DocType.ServiceEntry && eIds.Contains(h.DocumentId)).ExecuteDeleteAsync();
        await db.DocComments.Where(c => c.Body.StartsWith(Marker) || (c.DocumentType == DocType.ServiceEntry && eIds.Contains(c.DocumentId))).ExecuteDeleteAsync();
        await db.DocWatches.Where(w => w.DocumentType == DocType.ServiceEntry && eIds.Contains(w.DocumentId)).ExecuteDeleteAsync();
        await db.ServiceEntryLines.Where(l => eIds.Contains(l.ServiceEntryId)).ExecuteDeleteAsync();
        await db.ServiceEntries.Where(s => eIds.Contains(s.Id)).ExecuteDeleteAsync();
    }
}

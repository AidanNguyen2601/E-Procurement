using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Data;

/// <summary>Dữ liệu mẫu cho nguồn cung nâng cao (ưu tiên C): đấu giá ngược, RFI / RFP, chỉ tiêu tài chính NCC và điểm rủi ro</summary>
public static class SampleSourcingData
{
    private const string P = SampleDataSeeder.Prefix;
    public const string Note = "Dữ liệu mẫu";

    public static async Task<List<string>> LoadAsync(EProcDbContext db)
    {
        var done = new List<string>();
        if (await db.Auctions.AnyAsync(a => a.Number.StartsWith(P))) return done;
        var buyer = await db.Users.FirstOrDefaultAsync(u => u.Username == "buyer") ?? await db.Users.FirstAsync(u => u.Role == AppRoles.Admin);
        var accountant = await db.Users.FirstOrDefaultAsync(u => u.Role == AppRoles.Accountant) ?? buyer;
        var vendors = await db.Vendors.Where(v => v.Status == VendorStatus.Approved).OrderBy(v => v.Code).Take(6).ToListAsync();
        if (vendors.Count < 4) return done;
        var now = DateTime.Now;

        // 1) Đấu giá ngược: một phiên đã chọn NCC, một phiên nháp
        var a1 = new Auction
        {
            Number = P + "DG-2026-001", Title = "Mua 120 bộ máy tính để bàn cấu hình chuẩn", Description = "Cấu hình theo bảng thông số kỹ thuật đính kèm; bảo hành 36 tháng; giao trong 20 ngày.",
            BuyerId = buyer.Id, Status = AuctionStatus.Awarded, StartAt = now.AddDays(-9).Date.AddHours(9), EndAt = now.AddDays(-9).Date.AddHours(9).AddMinutes(75), ExtensionsUsed = 2,
            StartPrice = 2_400_000_000, MinDecrement = 5_000_000, MaxExtensions = 10, ShowBestPrice = true
        };
        var amounts = new (int V, decimal A, int Min)[] { (0, 2_380_000_000, 3), (1, 2_395_000_000, 6), (2, 2_390_000_000, 9), (0, 2_340_000_000, 22), (1, 2_320_000_000, 31), (2, 2_330_000_000, 40), (0, 2_295_000_000, 52), (1, 2_280_000_000, 68), (2, 2_300_000_000, 74), (0, 2_270_000_000, 77) };
        foreach (var v in vendors.Take(3)) a1.Invitees.Add(new AuctionInvitee { VendorId = v.Id, FirstSeenAt = a1.StartAt.AddMinutes(-5) });
        foreach (var b in amounts) a1.Bids.Add(new AuctionBid { VendorId = vendors[b.V].Id, Amount = b.A, PlacedAt = a1.StartAt.AddMinutes(b.Min) });
        a1.AwardedVendorId = vendors[0].Id; a1.AwardedAmount = 2_270_000_000;
        var a2 = new Auction
        {
            Number = P + "DG-2026-002", Title = "Dịch vụ vệ sinh văn phòng 12 tháng", Description = "Diện tích 4.200 m², 6 ngày/tuần, vật tư do nhà thầu cung cấp.", BuyerId = buyer.Id, Status = AuctionStatus.Draft,
            StartAt = now.AddDays(3).Date.AddHours(14), EndAt = now.AddDays(3).Date.AddHours(15), StartPrice = 540_000_000, MinDecrement = 2_000_000
        };
        foreach (var v in vendors.Skip(2).Take(3)) a2.Invitees.Add(new AuctionInvitee { VendorId = v.Id });
        db.Auctions.AddRange(a1, a2); await db.SaveChangesAsync();
        db.SavingsEntries.Add(new SavingsEntry { Title = $"{a1.Number} – {a1.Title}", Type = SavingsType.Competition, BaselineBasis = "Giá khởi điểm phiên đấu giá ngược", Baseline = a1.StartPrice, NewAmount = 2_270_000_000, Status = SavingsStatus.Identified, CreatedById = buyer.Id, RecognizedAt = a1.EndAt.Date });
        db.ApprovalHistories.AddRange(
            new ApprovalHistory { DocumentType = DocType.Auction, DocumentId = a1.Id, UserId = buyer.Id, Action = "Lập phiên đấu giá ngược", Comment = "Giá khởi điểm 2.400.000.000 đ", CreatedAt = a1.StartAt.AddDays(-4) },
            new ApprovalHistory { DocumentType = DocType.Auction, DocumentId = a1.Id, UserId = buyer.Id, Action = "Mở phiên đấu giá", CreatedAt = a1.StartAt.AddDays(-3) },
            new ApprovalHistory { DocumentType = DocType.Auction, DocumentId = a1.Id, UserId = buyer.Id, Action = "Phiên tự gia hạn", Comment = "Có giá chào sát giờ đóng (lần 2/10)", CreatedAt = a1.EndAt },
            new ApprovalHistory { DocumentType = DocType.Auction, DocumentId = a1.Id, UserId = buyer.Id, Action = $"Chọn {vendors[0].Name} trúng đấu giá", Comment = "2.270.000.000 đ (giảm 130.000.000 đ so với giá khởi điểm)", CreatedAt = a1.EndAt.AddHours(3) });
        done.Add("2 phiên đấu giá ngược");

        // 2) RFI đã hoàn tất, RFP đã đóng và chấm điểm
        SourcingQuestion Q(string t, int w, int i) => new() { Text = t, Weight = w, SortOrder = i, Required = true };
        var rfi = new SourcingEvent { Number = P + "RFI-2026-001", Kind = SourcingKind.Rfi, Title = "Khảo sát thị trường giải pháp hội nghị truyền hình", Description = "Tìm hiểu các giải pháp, mô hình giá và thời gian triển khai cho 12 phòng họp.", BuyerId = buyer.Id, Status = SourcingStatus.Completed, Deadline = now.AddDays(-20).Date, IssuedAt = now.AddDays(-34) };
        rfi.Questions.Add(Q("Giải pháp đề xuất và các thương hiệu thiết bị?", 10, 1)); rfi.Questions.Add(Q("Thời gian triển khai cho 12 phòng họp?", 10, 2)); rfi.Questions.Add(Q("Mô hình giá (mua đứt / thuê bao) và khoảng giá tham khảo?", 10, 3));
        var rfp = new SourcingEvent { Number = P + "RFP-2026-001", Kind = SourcingKind.Rfp, Title = "Triển khai hệ thống quản lý kho thông minh", Description = "Phần mềm WMS tích hợp mã vạch, kết nối ERP hiện có; triển khai tại 2 kho.", BuyerId = buyer.Id, Status = SourcingStatus.Closed, Deadline = now.AddDays(-5).Date, IssuedAt = now.AddDays(-19) };
        rfp.Questions.Add(Q("Mô tả giải pháp và kiến trúc tích hợp với ERP?", 35, 1)); rfp.Questions.Add(Q("Kinh nghiệm triển khai tương tự (số dự án, quy mô)?", 25, 2)); rfp.Questions.Add(Q("Kế hoạch triển khai, nhân sự và tiến độ?", 25, 3)); rfp.Questions.Add(Q("Bảo hành, hỗ trợ sau triển khai và SLA?", 15, 4));
        foreach (var v in vendors.Take(3)) rfi.Invitees.Add(new SourcingInvitee { VendorId = v.Id });
        foreach (var v in vendors.Skip(1).Take(4)) rfp.Invitees.Add(new SourcingInvitee { VendorId = v.Id });
        db.SourcingEvents.AddRange(rfi, rfp); await db.SaveChangesAsync();

        string[] texts = { "Giải pháp tích hợp loa – camera – màn hình, quản lý tập trung; thiết bị Poly / Logitech.", "Triển khai từng đợt, 6 tuần cho 12 phòng; có đội kỹ sư tại chỗ.", "Cho thuê bao 3 năm hoặc mua đứt; tham khảo 95–140 triệu đồng/phòng." };
        var k = 0;
        foreach (var i in rfi.Invitees.Take(2))
        {
            i.Responded = true; i.RespondedAt = rfi.IssuedAt!.Value.AddDays(9 + k);
            foreach (var q in rfi.Questions) i.Answers.Add(new SourcingAnswer { QuestionId = q.Id, Text = texts[q.SortOrder - 1] + (k == 1 ? " (phương án 2)" : "") });
            k++;
        }
        var scoreSets = new[] { new[] { 9m, 8m, 9m, 8m }, new[] { 7m, 9m, 7m, 6m }, new[] { 6m, 5m, 8m, 7m } };
        var prices = new[] { 3_650_000_000m, 3_100_000_000m, 3_400_000_000m }; k = 0;
        foreach (var i in rfp.Invitees.Take(3))
        {
            i.Responded = true; i.RespondedAt = rfp.IssuedAt!.Value.AddDays(10 + k); i.ProposedPrice = prices[k];
            foreach (var q in rfp.Questions) i.Answers.Add(new SourcingAnswer { QuestionId = q.Id, Text = $"Trả lời mẫu cho câu {q.SortOrder}: có kinh nghiệm triển khai, cam kết đúng tiến độ và hỗ trợ 24/7.", Score = scoreSets[k][q.SortOrder - 1] });
            i.TotalScore = SourcingScoring.Total(rfp.Questions, i.Answers); i.Shortlisted = k < 2; i.ReviewNote = k < 2 ? "Đạt yêu cầu kỹ thuật, vào vòng RFQ." : "Giải pháp chưa đáp ứng tích hợp ERP."; k++;
        }
        db.ApprovalHistories.AddRange(
            new ApprovalHistory { DocumentType = DocType.Sourcing, DocumentId = rfi.Id, UserId = buyer.Id, Action = "Phát hành cho nhà cung cấp", CreatedAt = rfi.IssuedAt!.Value },
            new ApprovalHistory { DocumentType = DocType.Sourcing, DocumentId = rfi.Id, UserId = buyer.Id, Action = "Hoàn tất khảo sát", CreatedAt = rfi.Deadline.AddDays(1) },
            new ApprovalHistory { DocumentType = DocType.Sourcing, DocumentId = rfp.Id, UserId = buyer.Id, Action = "Phát hành cho nhà cung cấp", CreatedAt = rfp.IssuedAt!.Value },
            new ApprovalHistory { DocumentType = DocType.Sourcing, DocumentId = rfp.Id, UserId = buyer.Id, Action = "Đóng nhận phản hồi", Comment = "3/4 NCC đã phản hồi", CreatedAt = rfp.Deadline.AddDays(1) });
        done.Add("1 RFI, 1 RFP đã chấm điểm");

        // 3) Chỉ tiêu tài chính NCC (một NCC yếu để minh họa cảnh báo)
        var fy = DateTime.Today.Year - 1;
        decimal[][] fin =
        {
            new[] { 85_000_000_000m, 6_200_000_000m, 60_000_000_000m, 30_000_000_000m }, new[] { 42_000_000_000m, 1_100_000_000m, 25_000_000_000m, 30_000_000_000m },
            new[] { 18_000_000_000m, -2_400_000_000m, 3_000_000_000m, 14_000_000_000m }, new[] { 60_000_000_000m, 4_000_000_000m, 40_000_000_000m, 35_000_000_000m }
        };
        for (var i = 0; i < 4; i++)
            db.VendorFinancials.Add(new VendorFinancial
            {
                VendorId = vendors[i].Id, Year = fy, Revenue = fin[i][0], ProfitAfterTax = fin[i][1], Equity = fin[i][2], TotalDebt = fin[i][3], TotalAssets = fin[i][2] + fin[i][3],
                Status = i == 3 ? VendorFinancialStatus.Declared : VendorFinancialStatus.Verified, VerifiedById = i == 3 ? null : accountant.Id, VerifiedAt = i == 3 ? null : now.AddDays(-12), Note = Note
            });
        await db.SaveChangesAsync();

        // 4) Điểm rủi ro: ảnh chụp 30 ngày trước (để có xu hướng) và hiện tại
        await VendorRiskService.RefreshAsync(db, now.AddDays(-30), true);
        await VendorRiskService.RefreshAsync(db, now, true);
        done.Add("điểm rủi ro NCC và chỉ tiêu tài chính");
        return done;
    }

    public static async Task RemoveAsync(EProcDbContext db)
    {
        var aIds = await db.Auctions.Where(a => a.Number.StartsWith(P)).Select(a => a.Id).ToListAsync();
        db.AuctionBids.RemoveRange(await db.AuctionBids.Where(b => aIds.Contains(b.AuctionId)).ToListAsync());
        db.AuctionInvitees.RemoveRange(await db.AuctionInvitees.Where(i => aIds.Contains(i.AuctionId)).ToListAsync());
        db.Auctions.RemoveRange(await db.Auctions.Where(a => aIds.Contains(a.Id)).ToListAsync());
        var eIds = await db.SourcingEvents.Where(e => e.Number.StartsWith(P)).Select(e => e.Id).ToListAsync();
        var invIds = await db.SourcingInvitees.Where(i => eIds.Contains(i.EventId)).Select(i => i.Id).ToListAsync();
        db.SourcingAnswers.RemoveRange(await db.SourcingAnswers.Where(a => invIds.Contains(a.InviteeId)).ToListAsync());
        db.SourcingInvitees.RemoveRange(await db.SourcingInvitees.Where(i => eIds.Contains(i.EventId)).ToListAsync());
        db.SourcingQuestions.RemoveRange(await db.SourcingQuestions.Where(q => eIds.Contains(q.EventId)).ToListAsync());
        db.SourcingEvents.RemoveRange(await db.SourcingEvents.Where(e => eIds.Contains(e.Id)).ToListAsync());
        db.VendorFinancials.RemoveRange(await db.VendorFinancials.Where(f => f.Note == Note).ToListAsync());
        foreach (var (type, ids) in new[] { (DocType.Auction, aIds), (DocType.Sourcing, eIds) })
            db.ApprovalHistories.RemoveRange(await db.ApprovalHistories.Where(h => h.DocumentType == type && ids.Contains(h.DocumentId)).ToListAsync());
        await db.SaveChangesAsync();
    }
}

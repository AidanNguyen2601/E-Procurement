using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Tests;

public class BankChangeTests
{
    [Fact]
    public void Validate_RequiresFileValidAccountAndRealChange()
    {
        Assert.NotNull(BankChangeRules.ValidateRequest("VCB", "0011223344", "", "123456789", true));
        Assert.NotNull(BankChangeRules.ValidateRequest("VCB", "0011223344", "ACB", "12", true));
        Assert.NotNull(BankChangeRules.ValidateRequest("VCB", "0011223344", "ACB", "123456789", false)); // thiếu giấy ngân hàng
        Assert.NotNull(BankChangeRules.ValidateRequest("VCB", "0011 2233-44", "vcb", "0011223344", true)); // trùng tài khoản hiện tại
        Assert.Null(BankChangeRules.ValidateRequest("VCB", "0011223344", "ACB", "123456789", true));
    }

    [Fact]
    public void Verify_NeedsCallbackNote_AndDifferentPerson()
    {
        var c = new VendorBankChange { Status = BankChangeStatus.Requested, RequestedById = 5 };
        Assert.NotNull(BankChangeRules.CanVerify(c, 5, true, "Đã gọi số hồ sơ, đúng"));   // tự đề nghị – tự xác minh
        Assert.NotNull(BankChangeRules.CanVerify(c, 6, true, "ok"));                       // ghi chú quá ngắn
        Assert.NotNull(BankChangeRules.CanVerify(c, 6, false, "Đã gọi số hồ sơ, đúng"));   // không thuộc bộ phận mua hàng
        Assert.Null(BankChangeRules.CanVerify(c, 6, true, "Đã gọi số hồ sơ, đúng người"));
    }

    [Fact]
    public void Verify_AllowsVendorPortalRequest()
    {
        var c = new VendorBankChange { Status = BankChangeStatus.Requested, RequestedByVendorUserId = 9 };
        Assert.Null(BankChangeRules.CanVerify(c, 6, true, "Đã gọi số hồ sơ, đúng người"));
    }

    [Fact]
    public void Decide_SeparatesRequesterVerifierApprover()
    {
        var c = new VendorBankChange { Status = BankChangeStatus.Verified, RequestedById = 5, VerifiedById = 6 };
        Assert.NotNull(BankChangeRules.CanDecide(c, 5, true, true, null));
        Assert.NotNull(BankChangeRules.CanDecide(c, 6, true, true, null));   // người xác minh không duyệt
        Assert.NotNull(BankChangeRules.CanDecide(c, 7, false, true, null));  // không đúng vai trò
        Assert.NotNull(BankChangeRules.CanDecide(c, 7, true, false, null));  // từ chối cần lý do
        Assert.Null(BankChangeRules.CanDecide(c, 7, true, true, null));
    }

    [Fact]
    public void Decide_DuplicateAccountNeedsExplanation()
    {
        var c = new VendorBankChange { Status = BankChangeStatus.Verified, RequestedById = 5, VerifiedById = 6, DuplicateWarning = "trùng NCC002" };
        Assert.NotNull(BankChangeRules.CanDecide(c, 7, true, true, null));
        Assert.Null(BankChangeRules.CanDecide(c, 7, true, true, "Hai công ty cùng tập đoàn, đã xác nhận"));
    }

    [Fact]
    public async Task Duplicates_FoundAcrossFormatting_AndApplyUpdatesVendor()
    {
        using var db = TestDb.Create();
        var a = new Vendor { Code = "A", Name = "A", TaxCode = "0100000001", BankAccount = "0011-2233 44" };
        var b = new Vendor { Code = "B", Name = "B", TaxCode = "0100000002", BankAccount = "999999999" };
        db.AddRange(a, b); db.SaveChanges();
        var dups = await BankChangeRules.DuplicatesAsync(db, b.Id, "001122 3344");
        Assert.Equal("A", dups.Single().Code);
        var c = new VendorBankChange { VendorId = b.Id, NewBankName = "ACB", NewBankAccount = "123456789" };
        var now = new DateTime(2026, 12, 4, 9, 0, 0);
        await BankChangeRules.ApplyAsync(db, c, now);
        db.SaveChanges();
        Assert.Equal("123456789", b.BankAccount); Assert.Equal(now, b.BankChangedAt);
    }

    [Fact]
    public void BankFile_HoldsPaymentsAfterAccountChange()
    {
        var now = new DateTime(2026, 12, 4, 9, 0, 0);
        Payment Pay(DateTime? changed) => new()
        {
            Id = 1, Number = "TT1", Status = PaymentStatus.Approved, NetAmount = 1000,
            Vendor = new Vendor { Name = "NCC", BankAccount = "123456789", BankName = "ACB", BankChangedAt = changed }
        };
        var held = BankFile.Build(new[] { Pay(now.AddDays(-1)) }, 3, now);
        Assert.Empty(held.Rows); Assert.Contains("tạm giữ", held.Problems.Single().Reason);
        Assert.Single(BankFile.Build(new[] { Pay(now.AddDays(-4)) }, 3, now).Rows);   // hết thời gian giữ
        Assert.Single(BankFile.Build(new[] { Pay(now.AddHours(-1)) }, 0, now).Rows);  // tắt tính năng giữ
        Assert.Single(BankFile.Build(new[] { Pay(null) }, 3, now).Rows);
    }
}

public class ConflictTests
{
    [Fact]
    public async Task ActiveInterest_BlocksOnlyThatVendor_AndOnlyWhileActive()
    {
        using var db = TestDb.Create();
        var (u, v, _, _, _, _) = TestDb.Seed(db);
        var other = new Vendor { Code = "NCC002", Name = "Khác", TaxCode = "0100000002", Status = VendorStatus.Approved };
        db.Add(other); db.SaveChanges();
        var c = await ConflictRules.DeclareAsync(db, u.Id, v.Id, ConflictRelation.Family, "Anh ruột là giám đốc", "Tự khai báo", u.Id);
        db.SaveChanges();
        Assert.NotNull(await ConflictRules.BlockAsync(db, u.Id, v.Id));
        Assert.Null(await ConflictRules.BlockAsync(db, u.Id, other.Id));
        Assert.Null(await ConflictRules.BlockAsync(db, u.Id + 100, v.Id));  // người khác không bị chặn
        Assert.NotNull(await ConflictRules.BlockAsync(db, u.Id, other.Id, v.Id)); // chỉ cần một NCC trong danh sách
        c.IsActive = false; db.SaveChanges();
        Assert.Null(await ConflictRules.BlockAsync(db, u.Id, v.Id));
    }

    [Fact]
    public async Task Declare_DoesNotDuplicateActiveEntry()
    {
        using var db = TestDb.Create();
        var (u, v, _, _, _, _) = TestDb.Seed(db);
        await ConflictRules.DeclareAsync(db, u.Id, v.Id, ConflictRelation.Family, "Quan hệ A", null, u.Id); db.SaveChanges();
        await ConflictRules.DeclareAsync(db, u.Id, v.Id, ConflictRelation.Other, "Quan hệ B", null, u.Id); db.SaveChanges();
        Assert.Single(db.ConflictInterests);
    }

    [Fact]
    public void RecusedMembers_AreExcludedFromRequiredScorers()
    {
        var t = new Tender { EvaluationMethod = TenderEvaluationMethod.LowestEvaluatedPrice, MinTechnicalScore = 70, BidValidityDays = 60, ClosingAt = DateTime.Today };
        foreach (var uid in new[] { 1, 2, 3 }) t.Committee.Add(new TenderCommitteeMember { UserId = uid });
        var b = new TenderBidder { Id = 1, VendorId = 1, Vendor = new Vendor { Name = "V1" }, Submitted = true, BidPrice = 1000, VatPercent = 10, Valid = true, Qualified = true };
        b.RecusedMemberIds = ConflictRules.AddRecused(b.RecusedMemberIds, 3);
        Assert.True(b.IsRecused(3)); Assert.False(b.IsRecused(1)); Assert.False(b.IsRecused(30)); // không so khớp chuỗi con
        b.Scores.Add(new TenderScore { MemberUserId = 1, TechnicalScore = 80 });
        b.Scores.Add(new TenderScore { MemberUserId = 2, TechnicalScore = 80 });
        t.Bidders.Add(b);
        var r = TenderEvaluation.Evaluate(t).Single();
        Assert.True(r.TechnicalPass);                                   // chỉ cần 2 thành viên không xung đột
        Assert.Contains(r.Issues, i => i.Contains("xung đột"));         // nhưng được ghi chú trong kết quả
    }

    [Fact]
    public void RecusalBelowMinimumCommittee_BlocksTechnicalPass_UntilMemberAdded()
    {
        var t = new Tender { EvaluationMethod = TenderEvaluationMethod.LowestEvaluatedPrice, MinTechnicalScore = 70, BidValidityDays = 60, ClosingAt = DateTime.Today };
        foreach (var uid in new[] { 1, 2, 3 }) t.Committee.Add(new TenderCommitteeMember { UserId = uid });
        var b = new TenderBidder { Id = 1, VendorId = 1, Vendor = new Vendor { Name = "V1" }, Submitted = true, BidPrice = 1000, VatPercent = 10, Valid = true, Qualified = true };
        b.RecusedMemberIds = ConflictRules.AddRecused(b.RecusedMemberIds, 3);
        foreach (var uid in new[] { 1, 2 }) b.Scores.Add(new TenderScore { MemberUserId = uid, TechnicalScore = 80 });
        t.Bidders.Add(b);
        var r = TenderEvaluation.Evaluate(t, minCommittee: 3).Single();
        Assert.False(r.TechnicalPass);                                  // chỉ còn 2 chấm viên độc lập < 3
        Assert.Contains(r.Issues, i => i.Contains("tối thiểu 3"));
        t.Committee.Add(new TenderCommitteeMember { UserId = 4 });      // bổ sung thành viên → cần thêm điểm của người đó
        b.Scores.Add(new TenderScore { MemberUserId = 4, TechnicalScore = 80 });
        Assert.True(TenderEvaluation.Evaluate(t, minCommittee: 3).Single().TechnicalPass);
        Assert.True(TenderEvaluation.Evaluate(t).Single().TechnicalPass); // không truyền mức tối thiểu: giữ hành vi cũ
    }

    [Fact]
    public void WithoutRecusal_AllMembersStillRequired()
    {
        var t = new Tender { EvaluationMethod = TenderEvaluationMethod.LowestEvaluatedPrice, MinTechnicalScore = 70, BidValidityDays = 60, ClosingAt = DateTime.Today };
        foreach (var uid in new[] { 1, 2, 3 }) t.Committee.Add(new TenderCommitteeMember { UserId = uid });
        var b = new TenderBidder { Id = 1, VendorId = 1, Vendor = new Vendor { Name = "V1" }, Submitted = true, BidPrice = 1000, VatPercent = 10, Valid = true, Qualified = true };
        b.Scores.Add(new TenderScore { MemberUserId = 1, TechnicalScore = 80 });
        b.Scores.Add(new TenderScore { MemberUserId = 2, TechnicalScore = 80 });
        t.Bidders.Add(b);
        Assert.False(TenderEvaluation.Evaluate(t).Single().TechnicalPass);
    }
}

public class SodTests
{
    private static SodData Data() => new()
    {
        Users = new() { [1] = "Mua hàng", [2] = "Kho", [3] = "Giám đốc", [4] = "Kế toán" },
        Pos = { new(10, "PO-1", 1, 1, DateTime.Today) },                         // người lập tự duyệt
        Receipts = { new(20, "GRN-1", 10, 1, DateTime.Today) },                  // người lập PO nhận hàng
        Invoices = { new(30, "INV-1", 10, 1, DateTime.Today) },                  // người nhận hàng ghi hóa đơn
        Payments = { new(40, "TT-1", 30, 4, 1, 1, DateTime.Today) }              // duyệt = người nhận hàng = người chi
    };

    [Fact]
    public void Evaluate_FindsEachConflict()
    {
        var v = Sod.Evaluate(Data(), new SodSettings());
        foreach (var rule in new[] { Sod.PoApprove, Sod.PoReceive, Sod.InvoiceReceive, Sod.ReceivePay, Sod.PayApproveRelease })
            Assert.Contains(v, x => x.Rule == rule);
        Assert.DoesNotContain(v, x => x.Rule == Sod.PayRequestApprove); // người đề nghị (4) ≠ người duyệt (1)
    }

    [Fact]
    public void Evaluate_RespectsOffMode()
    {
        var s = new SodSettings { Rules = Sod.Defs.Select(d => new SodRuleSetting { Key = d.Key, Mode = SodMode.Off }).ToList() };
        Assert.Empty(Sod.Evaluate(Data(), s));
    }

    [Fact]
    public void Evaluate_CleanChainHasNoViolations()
    {
        var d = new SodData { Users = new() { [1] = "A", [2] = "B", [3] = "C", [4] = "D" } };
        d.Pos.Add(new(10, "PO", 1, 3, DateTime.Today)); d.Receipts.Add(new(20, "G", 10, 2, DateTime.Today));
        d.Invoices.Add(new(30, "I", 10, 4, DateTime.Today)); d.Payments.Add(new(40, "TT", 30, 4, 3, 1, DateTime.Today));
        Assert.Empty(Sod.Evaluate(d, new SodSettings()));
    }

    [Fact]
    public void Guard_OnlyBlocksInBlockMode()
    {
        var warn = new SodSettings();                                             // mặc định Warn
        Assert.Null(Sod.Guard(warn, Sod.PoApprove, 1, new int?[] { 1 }, "x"));
        var block = new SodSettings { Rules = { new SodRuleSetting { Key = Sod.PoApprove, Mode = SodMode.Block } } };
        Assert.NotNull(Sod.Guard(block, Sod.PoApprove, 1, new int?[] { 1 }, "x"));
        Assert.Null(Sod.Guard(block, Sod.PoApprove, 2, new int?[] { 1 }, "x"));   // người khác được làm
        Assert.Null(Sod.Guard(block, Sod.PoApprove, 1, new int?[] { null }, "x"));
    }
}

public class AnomalyTests
{
    private static readonly DateTime D = new(2026, 11, 1);
    private static AnomalyData Base() => new() { PoThreshold = 100_000_000, Users = new() { [1] = "Mua hàng A", [2] = "Mua hàng B" },
        Vendors = { new(1, "V1", "NCC 1", "0901 111 222", "a@x.vn", "1 Lê Lợi", "111111111", D.AddYears(-3)), new(2, "V2", "NCC 2", "0902 333 444", "b@y.vn", "2 Trần Hưng Đạo", "222222222", D.AddYears(-3)),
                    new(3, "V3", "NCC 3", "0903 555 666", "c@z.vn", "3 Hai Bà Trưng", "333333333", D.AddYears(-3)) } };

    [Fact]
    public void SplitPo_DetectedWhenSameBuyerAndVendorStayBelowThresholdButSumExceeds()
    {
        var d = Base();
        d.Pos.Add(new(1, "PO-1", 1, 1, 60_000_000, D)); d.Pos.Add(new(2, "PO-2", 1, 1, 55_000_000, D.AddDays(3)));
        var a = AnomalyRules.Detect(d).Where(x => x.Rule == AnomalyRules.SplitPo).ToList();
        Assert.Single(a); Assert.Equal(AnomalySeverity.High, a[0].Severity);
    }

    [Fact]
    public void SplitPo_NotFlaggedForDifferentBuyersOrFarApartOrAboveThreshold()
    {
        var d = Base();
        d.Pos.Add(new(1, "PO-1", 1, 1, 60_000_000, D)); d.Pos.Add(new(2, "PO-2", 1, 2, 55_000_000, D.AddDays(1)));      // khác người lập
        d.Pos.Add(new(3, "PO-3", 2, 1, 60_000_000, D)); d.Pos.Add(new(4, "PO-4", 2, 1, 55_000_000, D.AddDays(30)));     // cách nhau 30 ngày
        d.Pos.Add(new(5, "PO-5", 3, 1, 150_000_000, D)); d.Pos.Add(new(6, "PO-6", 3, 1, 150_000_000, D.AddDays(1)));    // đã vượt ngưỡng nên đã qua duyệt
        Assert.DoesNotContain(AnomalyRules.Detect(d), x => x.Rule == AnomalyRules.SplitPo);
    }

    [Fact]
    public void NearThreshold_NeedsThreeOrdersJustBelow()
    {
        var d = Base();
        d.Pos.Add(new(1, "P1", 1, 1, 95_000_000, D)); d.Pos.Add(new(2, "P2", 2, 1, 98_000_000, D.AddDays(40))); d.Pos.Add(new(3, "P3", 3, 1, 99_000_000, D.AddDays(80)));
        Assert.Contains(AnomalyRules.Detect(d), x => x.Rule == AnomalyRules.NearThreshold);
        d.Pos.RemoveAt(2);
        Assert.DoesNotContain(AnomalyRules.Detect(d), x => x.Rule == AnomalyRules.NearThreshold);
    }

    [Fact]
    public void SharedIdentity_FindsSamePhoneBankAccountEvenWithDifferentFormatting()
    {
        var d = Base();
        d.Vendors.Add(new(4, "V4", "NCC 4", "0901-111-222", "d@w.vn", "9 Nguyễn Huệ", "999999999", D));
        d.Vendors.Add(new(5, "V5", "NCC 5", "0905 000 111", "e@w.vn", "9 nguyen hue", "111111111", D));
        var a = AnomalyRules.Detect(d).Where(x => x.Rule == AnomalyRules.SharedIdentity).ToList();
        Assert.Contains(a, x => x.Title.Contains("điện thoại") && x.Detail.Contains("V4") && x.Detail.Contains("V1"));
        Assert.Contains(a, x => x.Title.Contains("tài khoản") && x.Detail.Contains("V5"));
        Assert.Contains(a, x => x.Title.Contains("Địa chỉ") && x.Severity == AnomalySeverity.Warning);
    }

    [Fact]
    public void Bids_IdenticalAndTightPricesFlagged_ButNormalSpreadIsNot()
    {
        var d = Base();
        d.Bids.Add(new("Tender", 1, "TD-1", 1, 1_000_000)); d.Bids.Add(new("Tender", 1, "TD-1", 2, 1_000_000)); d.Bids.Add(new("Tender", 1, "TD-1", 3, 1_200_000));
        d.Bids.Add(new("RFQ", 2, "RFQ-2", 1, 1_000_000)); d.Bids.Add(new("RFQ", 2, "RFQ-2", 2, 1_002_000)); d.Bids.Add(new("RFQ", 2, "RFQ-2", 3, 1_003_000));
        d.Bids.Add(new("RFQ", 3, "RFQ-3", 1, 1_000_000)); d.Bids.Add(new("RFQ", 3, "RFQ-3", 2, 1_100_000)); d.Bids.Add(new("RFQ", 3, "RFQ-3", 3, 1_250_000));
        var a = AnomalyRules.Detect(d);
        Assert.Contains(a, x => x.Rule == AnomalyRules.IdenticalBids && x.Title.StartsWith("TD-1"));
        Assert.Contains(a, x => x.Rule == AnomalyRules.TightBids && x.Title.StartsWith("RFQ-2"));
        Assert.DoesNotContain(a, x => x.Title.StartsWith("RFQ-3"));
    }

    [Fact]
    public void Concentration_NeedsEnoughOrdersAndMultipleVendorsInSystem()
    {
        var d = Base();
        for (var i = 0; i < 7; i++) d.Pos.Add(new(i + 1, "P" + i, 1, 1, 10_000_000, D.AddDays(i * 20)));
        d.Pos.Add(new(20, "P20", 2, 2, 10_000_000, D)); d.Pos.Add(new(21, "P21", 3, 2, 10_000_000, D));
        var a = AnomalyRules.Detect(d).Where(x => x.Rule == AnomalyRules.Concentration).ToList();
        Assert.Single(a); Assert.Contains("Mua hàng A", a[0].Title);
    }

    [Fact]
    public void NewVendorBigOrder_FlagsOnlyRecentVendorsAboveThreshold()
    {
        var d = Base();
        d.Vendors.Add(new(9, "V9", "NCC mới", null, null, null, null, D.AddDays(-10)));
        d.Pos.Add(new(1, "PO-NEW", 9, 1, 500_000_000, D)); d.Pos.Add(new(2, "PO-OLD", 1, 1, 500_000_000, D)); d.Pos.Add(new(3, "PO-SMALL", 9, 1, 5_000_000, D));
        var a = AnomalyRules.Detect(d).Where(x => x.Rule == AnomalyRules.NewVendorBigOrder).ToList();
        Assert.Single(a); Assert.Contains("PO-NEW", a[0].Title);
    }

    [Fact]
    public void OrdersByDescendingSeverity()
    {
        var d = Base();
        d.Pos.Add(new(1, "P1", 1, 1, 60_000_000, D)); d.Pos.Add(new(2, "P2", 1, 1, 55_000_000, D));
        d.Vendors.Add(new(5, "V5", "NCC 5", null, null, "3 hai ba trung", null, D));
        var a = AnomalyRules.Detect(d);
        Assert.Equal(AnomalySeverity.High, a[0].Severity);
        Assert.True(a.Select(x => (int)x.Severity).SequenceEqual(a.Select(x => (int)x.Severity).OrderByDescending(x => x)));
    }
}

public class ControlExtrasTests
{
    [Fact]
    public void AnomalyKey_IsStableAndDistinguishesContent()
    {
        var a = new Anomaly("split-po", AnomalySeverity.High, "A → B: 2 PO", "x", null);
        var same = new Anomaly("split-po", AnomalySeverity.Warning, "A → B: 2 PO", "khác chi tiết", null);
        var other = new Anomaly("split-po", AnomalySeverity.High, "A → B: 3 PO", "x", null);
        Assert.Equal(a.Key, same.Key);          // chi tiết / mức không đổi khóa
        Assert.NotEqual(a.Key, other.Key);      // nội dung đổi → dấu hiệu mới
        Assert.NotEqual(a.Key, new Anomaly("split-po", AnomalySeverity.High, "A → B: 2 PO", "x", "/PurchaseOrders/Details/9").Key); // cùng tiêu đề, khác chứng từ
        Assert.True(a.Key.Length <= 40);
    }

    [Fact]
    public async Task AnomalyReview_KeyIsUnique_AndConflictBlockCoversAllVendorsOfATender()
    {
        using var db = TestDb.Create();
        var (u, v, _, _, _, _) = TestDb.Seed(db);
        db.AnomalyReviews.Add(new AnomalyReview { Key = "k1", Rule = "r", Title = "t", Outcome = AnomalyOutcome.FalsePositive, Note = "đã xem", ReviewedById = u.Id });
        db.SaveChanges();
        Assert.True(db.AnomalyReviews.Any(r => r.Key == "k1"));
        await ConflictRules.DeclareAsync(db, u.Id, v.Id, ConflictRelation.Other, "Quan hệ làm ăn", null, u.Id); db.SaveChanges();
        Assert.NotNull(await ConflictRules.BlockAsync(db, u.Id, new int?[] { 999, v.Id, null }));   // chỉ cần một NCC dự thầu có xung đột
    }
}

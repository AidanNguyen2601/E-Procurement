using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Tests;

public class AdvancedSourcingTests
{
    private static readonly DateTime T0 = new(2026, 6, 10, 9, 0, 0);
    private static Auction A() => new() { Status = AuctionStatus.Open, StartAt = T0, EndAt = T0.AddHours(1), StartPrice = 1_000_000_000, MinDecrement = 5_000_000, ExtendMinutes = 3, ExtendWindowMinutes = 3, MaxExtensions = 2 };
    private static AuctionBid B(int v, decimal a, int min) => new() { VendorId = v, Amount = a, PlacedAt = T0.AddMinutes(min) };

    [Fact]
    public void Ranking_takes_each_vendors_lowest_bid_and_breaks_ties_by_time()
    {
        var r = Auctions.Ranking(new[] { B(1, 900, 1), B(1, 850, 5), B(2, 850, 3), B(3, 870, 2) });
        Assert.Equal(new[] { 2, 1, 3 }, r.Select(x => x.VendorId));   // 2 và 1 cùng 850, 2 chào trước
        Assert.Equal(new[] { 1, 2, 3 }, r.Select(x => x.Rank));
    }

    [Fact]
    public void Bid_rules_enforce_invite_window_ceiling_and_decrement()
    {
        var a = A(); var now = T0.AddMinutes(10);
        Assert.Null(Auctions.CheckBid(a, now, true, null, 990_000_000));
        Assert.NotNull(Auctions.CheckBid(a, now, false, null, 990_000_000));                 // không được mời
        Assert.NotNull(Auctions.CheckBid(a, T0.AddMinutes(-1), true, null, 990_000_000));    // chưa bắt đầu
        Assert.NotNull(Auctions.CheckBid(a, T0.AddHours(1), true, null, 990_000_000));       // đã hết giờ
        Assert.NotNull(Auctions.CheckBid(a, now, true, null, 1_000_000_001));                // vượt trần
        Assert.NotNull(Auctions.CheckBid(a, now, true, 990_000_000, 988_000_000));           // bước giá < 5 triệu
        Assert.Null(Auctions.CheckBid(a, now, true, 990_000_000, 985_000_000));              // đúng bước giá
        Assert.NotNull(Auctions.CheckBid(a, now, true, null, 0));
        a.Status = AuctionStatus.Closed; Assert.NotNull(Auctions.CheckBid(a, now, true, null, 990_000_000));
    }

    [Fact]
    public void Auction_extends_only_in_the_last_minutes_and_up_to_the_limit()
    {
        var a = A();
        Assert.False(Auctions.ExtendIfNeeded(a, T0.AddMinutes(30)));                         // còn nhiều thời gian
        Assert.True(Auctions.ExtendIfNeeded(a, T0.AddMinutes(58))); Assert.Equal(T0.AddMinutes(63), a.EndAt);
        Assert.True(Auctions.ExtendIfNeeded(a, T0.AddMinutes(61))); Assert.Equal(T0.AddMinutes(66), a.EndAt);
        Assert.False(Auctions.ExtendIfNeeded(a, T0.AddMinutes(64)));                         // đủ 2 lần
        a.ExtendMinutes = 0; a.ExtensionsUsed = 0; Assert.False(Auctions.ExtendIfNeeded(a, T0.AddMinutes(65)));
    }

    [Fact]
    public void Open_auction_becomes_closed_after_end_time()
    {
        var a = A(); Assert.False(Auctions.Normalize(a, T0.AddMinutes(59)));
        Assert.True(Auctions.Normalize(a, T0.AddMinutes(61))); Assert.Equal(AuctionStatus.Closed, a.Status);
        Assert.True(Auctions.IsLive(new Auction { Status = AuctionStatus.Open, StartAt = T0, EndAt = T0.AddHours(1) }, T0.AddMinutes(5)));
    }

    [Fact]
    public void Open_check_needs_two_vendors_and_valid_prices()
    {
        var a = new Auction { StartPrice = 100, MinDecrement = 5, StartAt = T0, EndAt = T0.AddHours(1) };
        Assert.Null(Auctions.CheckOpen(a, 2, T0.AddDays(-1)));
        Assert.NotNull(Auctions.CheckOpen(a, 1, T0.AddDays(-1)));
        a.MinDecrement = 100; Assert.NotNull(Auctions.CheckOpen(a, 2, T0.AddDays(-1)));
    }

    [Fact]
    public void Rfp_total_is_weighted_and_unscored_answers_count_zero()
    {
        var q = new[] { new SourcingQuestion { Id = 1, Weight = 60 }, new SourcingQuestion { Id = 2, Weight = 40 } };
        Assert.Equal(80m, SourcingScoring.Total(q, new[] { new SourcingAnswer { QuestionId = 1, Score = 10 }, new SourcingAnswer { QuestionId = 2, Score = 5 } }));   // 60 + 20
        Assert.Equal(60m, SourcingScoring.Total(q, new[] { new SourcingAnswer { QuestionId = 1, Score = 10 } }));
        Assert.Equal(0m, SourcingScoring.Total(Array.Empty<SourcingQuestion>(), Array.Empty<SourcingAnswer>()));
    }

    [Fact]
    public void Response_requires_open_event_deadline_and_mandatory_answers()
    {
        var e = new SourcingEvent { Status = SourcingStatus.Open, Deadline = T0.Date, Questions = { new SourcingQuestion { Id = 1, Required = true }, new SourcingQuestion { Id = 2, Required = false } } };
        Assert.Null(SourcingScoring.CheckResponse(e, new Dictionary<int, string?> { [1] = "ok" }, T0));
        Assert.NotNull(SourcingScoring.CheckResponse(e, new Dictionary<int, string?> { [2] = "x" }, T0));                       // thiếu câu bắt buộc
        Assert.NotNull(SourcingScoring.CheckResponse(e, new Dictionary<int, string?> { [1] = "ok" }, T0.AddDays(1)));         // quá hạn
        e.Status = SourcingStatus.Closed; Assert.NotNull(SourcingScoring.CheckResponse(e, new Dictionary<int, string?> { [1] = "ok" }, T0));
        Assert.NotNull(SourcingScoring.CheckIssue(new SourcingEvent { Deadline = T0.Date }, 1, T0.Date));                       // chưa có câu hỏi
    }

    private static RiskInput Clean() => new()
    {
        Status = VendorStatus.Approved, EvalAverage = 4.5m, EvalCount = 4, Receipts = 10, LateReceipts = 0, SpendShare = 0.05m,
        Documents = { new RiskDoc(VendorDocumentType.BusinessLicense, VendorDocumentStatus.Verified, null) },
        Financials = { new RiskFin(2025, 1_000, 5_000, 4_000, VendorFinancialStatus.Verified) }
    };

    [Fact]
    public void Clean_vendor_is_low_risk_and_blacklisted_is_critical()
    {
        var r = VendorRisk.Score(Clean(), new DateTime(2026, 6, 1));
        Assert.Equal(0, r.Score); Assert.Equal(RiskLevel.Low, r.Level);
        var b = Clean(); b.Status = VendorStatus.Blacklisted;
        Assert.Equal(RiskLevel.Critical, VendorRisk.Score(b, new DateTime(2026, 6, 1)).Level);
    }

    [Fact]
    public void Risk_factors_add_up_and_cap_at_100()
    {
        var today = new DateTime(2026, 6, 1);
        var i = Clean(); i.Documents.Add(new RiskDoc(VendorDocumentType.Quality, VendorDocumentStatus.Verified, today.AddDays(-5)));       // hết hạn +10
        i.Documents.Add(new RiskDoc(VendorDocumentType.Permit, VendorDocumentStatus.Verified, today.AddDays(10)));                          // sắp hết hạn +5
        i.EvalAverage = 3m;                                                                                                                 // +10
        i.Receipts = 10; i.LateReceipts = 5;                                                                                                // +15
        var r = VendorRisk.Score(i, today);
        Assert.Equal(40, r.Score); Assert.Equal(RiskLevel.High, r.Level);
        Assert.Contains(r.Factors, f => f.Key == "late" && f.Points == 15);

        var worst = new RiskInput { Status = VendorStatus.Suspended, EvalAverage = 1, EvalCount = 2, Receipts = 5, LateReceipts = 5, SpendShare = 0.5m,
            Financials = { new RiskFin(2025, -10, -5, 100, VendorFinancialStatus.Verified) } };
        Assert.True(VendorRisk.Score(worst, today).Score <= 100);
        Assert.Equal(RiskLevel.Critical, VendorRisk.Score(worst, today).Level);
    }

    [Fact]
    public void Only_verified_recent_financials_count()
    {
        var today = new DateTime(2026, 6, 1);
        var i = Clean(); i.Financials.Clear(); i.Financials.Add(new RiskFin(2025, 10, 100, 100, VendorFinancialStatus.Declared));            // chưa xác minh
        Assert.Contains(VendorRisk.Score(i, today).Factors, f => f.Key == "fin" && f.Points == 8);
        i.Financials.Clear(); i.Financials.Add(new RiskFin(2022, 10, 100, 100, VendorFinancialStatus.Verified));                             // quá cũ
        Assert.Contains(VendorRisk.Score(i, today).Factors, f => f.Key == "fin");
        i.Financials.Clear(); i.Financials.Add(new RiskFin(2025, 10, 100, 350, VendorFinancialStatus.Verified));                             // nợ/vốn 3,5
        Assert.Contains(VendorRisk.Score(i, today).Factors, f => f.Key == "fin" && f.Points == 8);
    }

    [Theory]
    [InlineData(0, RiskLevel.Low)] [InlineData(19.9, RiskLevel.Low)] [InlineData(20, RiskLevel.Medium)] [InlineData(40, RiskLevel.High)] [InlineData(65, RiskLevel.Critical)]
    public void Level_boundaries(double score, RiskLevel level) => Assert.Equal(level, VendorRisk.LevelOf((decimal)score));
}

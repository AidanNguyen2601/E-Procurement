using System.Security.Claims;
using EProcurement.Web.Controllers;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using EProcurement.Web.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace EProcurement.Tests;

/// <summary>Giá đánh giá (tổng chi phí), giá thấp / cao bất thường, hiệu lực báo giá</summary>
public class QuoteEvaluationTests
{
    private class NoTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private static RfqsController As(EProcDbContext db, int userId, string role)
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, role) }, "t")) };
        http.RequestServices = TestServices.Create(db);
        return new RfqsController(db, TestDb.Settings()) { ControllerContext = new ControllerContext { HttpContext = http }, TempData = new TempDataDictionary(http, new NoTempData()) };
    }

    private static RfqVendor Q(int id, decimal total, int? payDays = null, int? warranty = null, decimal extras = 0, DateTime? valid = null) => new()
    {
        Id = id, VendorId = id, Vendor = new Vendor { Id = id, Name = "NCC " + id }, Responded = true, TechnicalPass = true, VatPercent = 10, TotalAmount = total,
        PaymentDays = payDays, WarrantyMonths = warranty, ExtraCosts = extras, ValidUntil = valid
    };

    [Fact]
    public void Evaluated_price_adds_extras_and_warranty_shortfall_and_subtracts_credit()
    {
        var r = new Rfq { CostOfFundsPercent = 12, WarrantyPenaltyPercent = 1, RequiredWarrantyMonths = 24 };
        var c = QuoteChecks.Cost(Q(1, 100_000_000, payDays: 60, warranty: 12, extras: 2_000_000), r);
        Assert.Equal((110_000_000m, 2_200_000m, 2_213_260m, 13_464_000m), (c.Offer, c.Extras, c.FinancingBenefit, c.WarrantyAdjustment));
        Assert.Equal(123_450_740m, c.Evaluated);
        Assert.Equal(110_000_000m, QuoteChecks.Cost(Q(2, 100_000_000, warranty: 36), new Rfq { RequiredWarrantyMonths = 24, WarrantyPenaltyPercent = 1 }).Evaluated);   // bảo hành dư không trừ
    }

    [Fact]
    public void Ranking_can_follow_the_evaluated_price()
    {
        Rfq R(bool evaluated) => new()
        {
            UseEvaluatedPrice = evaluated, CostOfFundsPercent = 12, WarrantyPenaltyPercent = 1, RequiredWarrantyMonths = 24,
            Lines = { new RfqLine { Id = 1, Quantity = 1 } },
            Vendors =
            {
                Withline(Q(1, 100_000_000, warranty: 12)),                              // rẻ nhất nhưng thiếu 12 tháng bảo hành
                Withline(Q(2, 104_000_000, payDays: 90, warranty: 24)),                 // đắt hơn 4% nhưng trả chậm 90 ngày, đủ bảo hành
            }
        };
        static RfqVendor Withline(RfqVendor v) { v.QuoteLines.Add(new VendorQuoteLine { RfqLineId = 1, UnitPrice = v.TotalAmount, Amount = v.TotalAmount }); return v; }
        Assert.Equal(1, RfqEvaluation.Evaluate(R(false)).Single(s => s.Rank == 1).Quote.VendorId);
        var ev = RfqEvaluation.Evaluate(R(true));
        Assert.Equal(2, ev.Single(s => s.Rank == 1).Quote.VendorId);
        Assert.True(ev.Single(s => s.Quote.VendorId == 2).ComparePrice < ev.Single(s => s.Quote.VendorId == 1).ComparePrice);
    }

    [Fact]
    public void Abnormal_prices_are_flagged_against_other_quotes_and_the_last_purchase()
    {
        var s = new PurchaseCheckSettings();   // 30% thấp / cao, cảnh báo giá 10%
        Assert.Equal("low", QuoteChecks.LineFlag(60, new decimal[] { 100, 104 }, null, s)!.Value.Kind);
        Assert.Equal("high", QuoteChecks.LineFlag(140, new decimal[] { 100, 104 }, null, s)!.Value.Kind);
        Assert.Null(QuoteChecks.LineFlag(95, new decimal[] { 100, 104 }, 90, s));
        Assert.Equal("high", QuoteChecks.LineFlag(100, Array.Empty<decimal>(), 80, s)!.Value.Kind);        // chỉ một báo giá: so với lần mua trước
        Assert.Equal("low", QuoteChecks.LineFlag(50, Array.Empty<decimal>(), 80, s)!.Value.Kind);
        Assert.True(QuoteChecks.TotalTooLow(50, new decimal[] { 100, 105 }, s));
        Assert.False(QuoteChecks.TotalTooLow(80, new decimal[] { 100, 105 }, s));
        Assert.Equal(102.5m, QuoteChecks.Median(new decimal[] { 105, 100 }));
    }

    [Fact]
    public void Quote_validity_must_cover_the_minimum_after_the_deadline()
    {
        var r = new Rfq { Deadline = new DateTime(2026, 12, 10), MinValidityDays = 30 };
        Assert.NotNull(QuoteChecks.ValidityProblem(null, r));
        Assert.Contains("09/01/2027", QuoteChecks.ValidityProblem(new DateTime(2027, 1, 5), r));
        Assert.Null(QuoteChecks.ValidityProblem(new DateTime(2027, 1, 9), r));
        Assert.NotNull(QuoteChecks.ValidityProblem(new DateTime(2026, 12, 1), new Rfq { Deadline = new DateTime(2026, 12, 10) }));
        Assert.Null(QuoteChecks.ValidityProblem(null, new Rfq { Deadline = new DateTime(2026, 12, 10) }));
        Assert.True(QuoteChecks.Expired(Q(1, 1, valid: DateTime.Today.AddDays(-1)), DateTime.Today));
        Assert.False(QuoteChecks.Expired(Q(1, 1, valid: DateTime.Today), DateTime.Today));
    }

    /// <summary>RFQ đã mở, một dòng, ba báo giá hợp lệ 50 / 100 / 105 triệu; báo giá rẻ nhất hết hiệu lực hôm qua</summary>
    private static async Task<(EProcDbContext Db, int Buyer, int Rfq, int[] Rv)> SetupAsync()
    {
        var db = TestDb.Create();
        var (buyer, _, _, _, laptop, _) = TestDb.Seed(db);
        for (var i = 2; i <= 3; i++) db.Vendors.Add(new Vendor { Code = "NCC00" + i, Name = "NCC " + i, TaxCode = "010000000" + i, Status = VendorStatus.Approved });
        await db.SaveChangesAsync();
        var v = await db.Vendors.OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync();
        var r = new Rfq { Number = "RFQ-Q", Title = "Laptop", BuyerId = buyer.Id, Status = RfqStatus.Opened, OpenedAt = DateTime.Now, Deadline = DateTime.Today.AddDays(-3),
            Lines = { new RfqLine { ItemId = laptop.Id, Description = "Laptop", Unit = "Cái", Quantity = 1, SortOrder = 1 } } };
        db.Rfqs.Add(r); await db.SaveChangesAsync();
        var line = r.Lines.Single().Id;
        void Add(int i, decimal p, DateTime? valid) => db.RfqVendors.Add(new RfqVendor { RfqId = r.Id, VendorId = v[i], Responded = true, TechnicalPass = true, VatPercent = 10, TotalAmount = p, ValidUntil = valid,
            QuoteLines = { new VendorQuoteLine { RfqLineId = line, UnitPrice = p, Amount = p } } });
        Add(0, 50_000_000, DateTime.Today.AddDays(-1)); Add(1, 100_000_000, null); Add(2, 105_000_000, DateTime.Today.AddDays(20));
        await db.SaveChangesAsync();
        var rv = await db.RfqVendors.Where(x => x.RfqId == r.Id).OrderBy(x => x.TotalAmount).Select(x => x.Id).ToArrayAsync();
        db.ChangeTracker.Clear();
        return (db, buyer.Id, r.Id, rv);
    }

    [Fact]
    public async Task Expired_quotes_cannot_be_chosen_until_extended_and_abnormally_low_goes_to_the_director()
    {
        var (db, buyer, rfq, rv) = await SetupAsync();
        var vendors = await db.RfqVendors.OrderBy(x => x.TotalAmount).Select(x => x.VendorId).ToArrayAsync();
        var c = As(db, buyer, AppRoles.Buyer);
        var cmp = (ComparisonViewModel)((ViewResult)await c.Compare(rfq)).Model!;
        Assert.Contains(rv[0], cmp.TotalTooLow);
        Assert.Equal("low", cmp.Flags[(rv[0], cmp.Rfq.Lines.Single().Id)].Kind);

        await c.Award(rfq, vendors[0], "Giá thấp nhất");
        Assert.Contains("hết hiệu lực", (string)c.TempData["Error"]!);
        Assert.Equal(RfqStatus.Opened, (await db.Rfqs.AsNoTracking().SingleAsync()).Status);

        c = As(db, buyer, AppRoles.Buyer);
        await c.ExtendValidity(rv[0], DateTime.Today.AddDays(15), "Email NCC ngày hôm nay");
        Assert.Equal(DateTime.Today.AddDays(15), (await db.RfqVendors.AsNoTracking().SingleAsync(x => x.Id == rv[0])).ValidUntil);
        Assert.Contains(db.ApprovalHistories, h => h.Action == "Gia hạn hiệu lực báo giá");

        c = As(db, buyer, AppRoles.Buyer);
        await c.Award(rfq, vendors[0], "Giá thấp nhất");
        var r = await db.Rfqs.AsNoTracking().SingleAsync();
        Assert.Equal(RfqStatus.PendingApproval, r.Status);   // hạng 1, đủ 3 báo giá nhưng thấp bất thường → Giám đốc duyệt
        Assert.Contains("thấp bất thường", r.ResultApprovalReason);
    }

    [Fact]
    public async Task Buyers_are_reminded_of_quotes_about_to_expire()
    {
        var (db, buyer, rfq, rv) = await SetupAsync();
        var store = new SettingsStore(db, new MemoryCache(new MemoryCacheOptions()));
        var svc = new NotificationService(db, Microsoft.Extensions.Options.Options.Create(new NotificationSettings()), TestDb.Settings(), store);
        await svc.RunRemindersAsync();
        var notes = db.Notifications.Where(n => n.DocumentType == DocType.RFQ && n.DocumentId == rfq && n.UserId == buyer).Select(n => n.Title).ToList();
        Assert.Contains(notes, t => t.Contains("đã hết hiệu lực"));
        Assert.DoesNotContain(notes, t => t.Contains("NCC 3"));   // còn 20 ngày: chưa nhắc (mặc định 3 ngày)
    }
}

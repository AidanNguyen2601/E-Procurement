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
using Microsoft.Extensions.DependencyInjection;

namespace EProcurement.Tests;

/// <summary>Chào giá cuối (BAFO), rủi ro / xếp loại NCC khi chọn kết quả, đề nghị gia hạn báo giá</summary>
public class QuoteNegotiationTests
{
    private class NoTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private static RfqsController As(EProcDbContext db, IServiceProvider sp, int userId, string role)
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, role) }, "t")), RequestServices = sp };
        return new RfqsController(db, TestDb.Settings()) { ControllerContext = new ControllerContext { HttpContext = http }, TempData = new TempDataDictionary(http, new NoTempData()) };
    }

    private static RfqVendor Quote(params (int Line, decimal Price)[] lines)
    {
        var v = new RfqVendor { Responded = true, TechnicalPass = true, VatPercent = 10 };
        foreach (var (l, p) in lines) v.QuoteLines.Add(new VendorQuoteLine { RfqLineId = l, UnitPrice = p, Amount = p });
        v.TotalAmount = v.QuoteLines.Sum(q => q.Amount);
        return v;
    }

    [Fact]
    public void Final_offers_cannot_rise_skip_lines_or_add_new_ones()
    {
        var rv = Quote((1, 100), (2, 50));
        Bafo.Snapshot(rv);
        Assert.Equal((true, 150m, 100m), (rv.BafoInvited, rv.OriginalTotalAmount!.Value, rv.QuoteLines.First().OriginalUnitPrice!.Value));
        Assert.Contains("cao hơn", Bafo.PriceProblem(rv, new Dictionary<int, decimal> { [1] = 101, [2] = 50 }));
        Assert.Contains("mọi dòng", Bafo.PriceProblem(rv, new Dictionary<int, decimal> { [1] = 90 }));
        Assert.Contains("thêm dòng", Bafo.PriceProblem(rv, new Dictionary<int, decimal> { [1] = 90, [2] = 50, [3] = 10 }));
        var ok = new Dictionary<int, decimal> { [1] = 90, [2] = 45 };
        Assert.Null(Bafo.PriceProblem(rv, ok));
        Bafo.Apply(rv, ok, new Dictionary<int, decimal> { [1] = 2, [2] = 1 }, DateTime.Now);
        Assert.Equal((225m, true, 100m), (rv.TotalAmount, rv.BafoResponded, rv.QuoteLines.First().OriginalUnitPrice!.Value));
        Assert.Null(Bafo.PriceProblem(rv, ok));   // gửi lại vẫn so với giá lần đầu
    }

    /// <summary>RFQ đã mở, một dòng, ba báo giá hợp lệ 100 / 110 / 120 triệu (NCC 1, 2, 3)</summary>
    private static async Task<(EProcDbContext Db, IServiceProvider Sp, int Buyer, int Rfq, int[] Rv, int[] Vendor)> SetupAsync()
    {
        var db = TestDb.Create();
        var (buyer, _, _, _, laptop, _) = TestDb.Seed(db);
        for (var i = 2; i <= 3; i++) db.Vendors.Add(new Vendor { Code = "NCC00" + i, Name = "NCC " + i, TaxCode = "010000000" + i, Status = VendorStatus.Approved, Email = $"ncc{i}@test.vn" });
        await db.SaveChangesAsync();
        var v = await db.Vendors.OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync();
        var r = new Rfq { Number = "RFQ-N", Title = "Laptop", BuyerId = buyer.Id, Status = RfqStatus.Opened, OpenedAt = DateTime.Now, Deadline = DateTime.Today.AddDays(-3),
            Lines = { new RfqLine { ItemId = laptop.Id, Description = "Laptop", Unit = "Cái", Quantity = 1, SortOrder = 1 } } };
        db.Rfqs.Add(r); await db.SaveChangesAsync();
        var line = r.Lines.Single().Id;
        for (var i = 0; i < 3; i++)
            db.RfqVendors.Add(new RfqVendor { RfqId = r.Id, VendorId = v[i], Responded = true, TechnicalPass = true, VatPercent = 10, TotalAmount = 100_000_000 + i * 10_000_000, ValidUntil = DateTime.Today.AddDays(5),
                QuoteLines = { new VendorQuoteLine { RfqLineId = line, UnitPrice = 100_000_000 + i * 10_000_000, Amount = 100_000_000 + i * 10_000_000 } } });
        await db.SaveChangesAsync();
        var rv = await db.RfqVendors.OrderBy(x => x.TotalAmount).Select(x => x.Id).ToArrayAsync();
        db.ChangeTracker.Clear();
        return (db, TestServices.Create(db), buyer.Id, r.Id, rv, v);
    }

    [Fact]
    public async Task Best_and_final_offer_round_lowers_prices_blocks_award_meanwhile_and_records_savings()
    {
        var (db, sp, buyer, rfq, rv, vendor) = await SetupAsync();
        var c = As(db, sp, buyer, AppRoles.Buyer);
        await c.StartBafo(rfq, new List<int> { rv[0], rv[1] }, DateTime.Now.AddDays(1), "Đề nghị chào giá tốt nhất");
        var r = await db.Rfqs.Include(x => x.Vendors).AsNoTracking().SingleAsync();
        Assert.True(Bafo.Running(r));
        Assert.Equal(new[] { true, true, false }, r.Vendors.OrderBy(x => x.TotalAmount).Select(x => x.BafoInvited));
        Assert.Equal(2, await db.VendorEmails.CountAsync(e => e.Kind == VendorMailKind.BafoInvitation));
        c = As(db, sp, buyer, AppRoles.Buyer);
        await c.StartBafo(rfq, new List<int> { rv[0] }, DateTime.Now.AddDays(1), null);
        Assert.Contains("một vòng", (string)c.TempData["Error"]!);

        c = As(db, sp, buyer, AppRoles.Buyer);
        await c.Award(rfq, vendor[0], "Giá thấp nhất");
        Assert.Contains("chào giá cuối", (string)c.TempData["Error"]!);
        c = As(db, sp, buyer, AppRoles.Buyer);
        await c.OpenBafo(rfq);
        Assert.Contains("Chưa mở được", (string)c.TempData["Error"]!);

        // NCC 2 nộp giá chào cuối 95 triệu trên cổng (niêm phong); NCC 1 không chào lại
        var seal = sp.GetRequiredService<SealingService>();
        var q2 = await db.RfqVendors.Include(x => x.QuoteLines).SingleAsync(x => x.Id == rv[1]);
        var vu = new VendorUser { VendorId = q2.VendorId, Email = "u2@test.vn", FullName = "NCC 2", PasswordHash = "x" };
        db.Add(vu); await db.SaveChangesAsync();
        db.VendorSubmissions.Add(seal.Seal(new FinalOfferPayload(q2.Id, new() { new QuoteLinePayload(q2.QuoteLines.Single().RfqLineId, 95_000_000, null) }, null), SubmissionKind.FinalOffer, vu.Id, q2.Id, null, 1, null, 0));
        q2.BafoResponded = true;
        (await db.Rfqs.SingleAsync()).BafoDeadline = DateTime.Now.AddMinutes(-1);
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();

        c = As(db, sp, buyer, AppRoles.Buyer);
        await c.OpenBafo(rfq);
        r = await db.Rfqs.Include(x => x.Lines).Include(x => x.Vendors).ThenInclude(v => v.QuoteLines).AsNoTracking().SingleAsync();
        Assert.NotNull(r.BafoOpenedAt);
        var after2 = r.Vendors.Single(x => x.Id == rv[1]);
        Assert.Equal((95_000_000m, 110_000_000m, 110_000_000m), (after2.TotalAmount, after2.OriginalTotalAmount!.Value, after2.QuoteLines.Single().OriginalUnitPrice!.Value));
        var saving = await db.SavingsEntries.SingleAsync();
        Assert.Equal((SavingsType.Negotiation, 110_000_000m, 104_500_000m), (saving.Type, saving.Baseline, saving.NewAmount));   // tốt nhất lần đầu 100 tr → 95 tr (gồm VAT)

        // NCC 1 gửi giá chào cuối qua email: người mua ghi nhận (không được cao hơn lần đầu)
        c = As(db, sp, buyer, AppRoles.Buyer);
        await c.FinalOffer(rv[0], new List<int> { r.Lines.Single().Id }, new List<decimal> { 101_000_000 }, "Email NCC");
        Assert.Contains("cao hơn", (string)c.TempData["Error"]!);
        c = As(db, sp, buyer, AppRoles.Buyer);
        await c.FinalOffer(rv[0], new List<int> { r.Lines.Single().Id }, new List<decimal> { 93_000_000 }, "Email NCC ngày hôm nay");
        Assert.Equal(93_000_000m, (await db.RfqVendors.AsNoTracking().SingleAsync(x => x.Id == rv[0])).TotalAmount);
        var cmp = (ComparisonViewModel)((ViewResult)await As(db, sp, buyer, AppRoles.Buyer).Compare(rfq)).Model!;
        Assert.Equal(vendor[0], cmp.Scores.Single(s => s.Rank == 1).Quote.VendorId);
    }

    [Fact]
    public async Task Risky_or_low_graded_vendors_need_the_director()
    {
        var (db, sp, buyer, rfq, rv, vendor) = await SetupAsync();
        db.VendorRiskSnapshots.Add(new VendorRiskSnapshot { VendorId = vendor[0], Level = RiskLevel.High, Score = 70, ComputedAt = DateTime.Now });
        await db.SaveChangesAsync();
        var st = (await VendorStanding.LoadAsync(db, new[] { vendor[0], vendor[1] }));
        Assert.Contains("rủi ro", st[vendor[0]].Concern(new PurchaseCheckSettings()));
        Assert.Null(st[vendor[1]].Concern(new PurchaseCheckSettings()));
        Assert.Null(st[vendor[0]].Concern(new PurchaseCheckSettings { RiskLevelThreshold = RiskLevel.Critical }));
        Assert.Contains("xếp loại D", new VendorStanding(1, null, null, "D", "Yếu", null).Concern(new PurchaseCheckSettings()));

        var cmp = (ComparisonViewModel)((ViewResult)await As(db, sp, buyer, AppRoles.Buyer).Compare(rfq)).Model!;
        Assert.True(cmp.Concerns.ContainsKey(vendor[0]));
        var c = As(db, sp, buyer, AppRoles.Buyer);
        await c.Award(rfq, vendor[0], "Giá thấp nhất");
        var r = await db.Rfqs.AsNoTracking().SingleAsync();
        Assert.Equal(RfqStatus.PendingApproval, r.Status);   // hạng 1, đủ báo giá, nhưng NCC rủi ro cao
        Assert.Contains("cần lưu ý", r.ResultApprovalReason);
    }

    [Fact]
    public async Task Buyers_ask_vendors_to_extend_quotes_by_email()
    {
        var (db, sp, buyer, rfq, rv, _) = await SetupAsync();
        var c = As(db, sp, buyer, AppRoles.Buyer);
        await c.RequestExtension(rv[0], DateTime.Today.AddDays(2), null);
        Assert.NotNull(c.TempData["Error"]);   // phải sau ngày hiệu lực hiện tại (+5 ngày)
        c = As(db, sp, buyer, AppRoles.Buyer);
        await c.RequestExtension(rv[0], DateTime.Today.AddDays(40), "Cần thêm thời gian duyệt");
        var q = await db.RfqVendors.AsNoTracking().SingleAsync(x => x.Id == rv[0]);
        Assert.Equal((DateTime.Today.AddDays(40), "Cần thêm thời gian duyệt"), (q.ExtensionRequestedUntil!.Value, q.ExtensionNote));
        Assert.Equal(1, await db.VendorEmails.CountAsync(e => e.Kind == VendorMailKind.QuoteExtensionRequest));
    }
}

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

namespace EProcurement.Tests;

/// <summary>Chia kết quả chào giá cho nhiều nhà cung cấp</summary>
public class SplitAwardTests
{
    /// <summary>Báo giá: đơn giá theo từng dòng (0 = không chào)</summary>
    private static Rfq Build(bool allow, params (int Vendor, decimal[] Prices, int Lead, decimal Vat)[] quotes)
    {
        var r = new Rfq { Number = "RFQ-1", Title = "Gói", EvaluationMethod = EvaluationMethod.LowestPrice, Status = RfqStatus.Opened, AllowSplitAward = allow, OpenedAt = DateTime.Now };
        var qty = new decimal[] { 10, 20, 30 };
        for (var i = 0; i < quotes[0].Prices.Length; i++) r.Lines.Add(new RfqLine { Id = i + 1, Description = "Hàng " + (i + 1), Unit = "Cái", Quantity = qty[i], SortOrder = i + 1 });
        foreach (var q in quotes)
        {
            var v = new RfqVendor { VendorId = q.Vendor, Vendor = new Vendor { Id = q.Vendor, Name = "V" + q.Vendor }, Responded = true, TechnicalPass = true, LeadTimeDays = q.Lead, VatPercent = q.Vat };
            for (var i = 0; i < q.Prices.Length; i++) if (q.Prices[i] > 0) v.QuoteLines.Add(new VendorQuoteLine { RfqLineId = i + 1, UnitPrice = q.Prices[i], Amount = q.Prices[i] * qty[i] });
            v.TotalAmount = v.QuoteLines.Sum(x => x.Amount);
            r.Vendors.Add(v);
        }
        return r;
    }

    private static Rfq Three(bool allow = true) => Build(allow, (1, new decimal[] { 100, 60, 10 }, 5, 10), (2, new decimal[] { 120, 50, 10.5m }, 9, 10), (3, new decimal[] { 130, 70, 9 }, 2, 10));
    private static SplitScenario? Find(Rfq r, string key) => SplitAwards.Scenarios(r).FirstOrDefault(s => s.Key == key);
    private static List<SplitPart> Parts(params (int L, int V, decimal Q)[] p) => p.Select(x => new SplitPart(x.L, x.V, x.Q)).ToList();

    [Fact]
    public void Best_scenario_gives_each_item_to_its_cheapest_supplier_and_beats_one_supplier()
    {
        var r = Three();
        var best = Find(r, "best")!;
        Assert.Equal(new[] { 1, 2, 3 }, best.Parts.OrderBy(p => p.LineId).Select(p => p.VendorId));
        Assert.Equal((1000 + 1000 + 270) * 1.1m, best.Total);
        Assert.True(best.Total < Find(r, "single")!.Total);
        Assert.Equal(9, best.LeadTimeDays);
        Assert.Empty(SplitAwards.ApprovalReasons(r, best.Parts, 3));
    }

    [Fact]
    public void Two_supplier_scenario_is_the_cheapest_pair()
    {
        var two = Find(Three(), "max2")!;
        Assert.Equal(2, two.Shares.Count);
        // 1+2: 1000+1000+300 = 2300; 1+3: 1000+1200+270 = 2470; 2+3: 1200+1000+270 = 2470
        Assert.Equal(2300 * 1.1m, two.Total);
        Assert.Null(Find(Three(), "max3"));   // phương án tốt nhất đã chỉ dùng 3 NCC
        Assert.All(Find(Three(), "fast")?.Parts ?? Parts((1, 3, 1)), p => Assert.Equal(3, p.VendorId));
    }

    [Fact]
    public void Ranking_uses_the_price_including_vat()
    {
        var r = Build(true, (1, new decimal[] { 100, 10 }, 5, 10), (2, new decimal[] { 101, 11 }, 5, 0));
        Assert.Equal(2, SplitAwards.Offers(r, 1)[0].Quote.VendorId);   // 101 < 110
        Assert.Equal(new[] { 1, 1 }, SplitAwards.Offers(r, 2).Select(o => o.Rank));   // 11 = 11: đồng hạng
    }

    [Fact]
    public void Weighted_method_ranks_items_by_total_score()
    {
        var r = Build(true, (1, new decimal[] { 100 }, 5, 10), (2, new decimal[] { 104 }, 5, 10));
        r.EvaluationMethod = EvaluationMethod.WeightedScore; r.PriceWeight = 60; r.TechnicalWeight = 30; r.DeliveryWeight = 10;
        r.Vendors.First().TechnicalScore = 60; r.Vendors.Last().TechnicalScore = 95;
        Assert.Equal(2, SplitAwards.Offers(r, 1)[0].Quote.VendorId);
        Assert.Contains(SplitAwards.ApprovalReasons(r, Parts((1, 1, 5), (1, 2, 5)), 1), x => x.Contains("V1 hạng 2"));
    }

    [Fact]
    public void Partial_quotes_count_only_when_the_invitation_allowed_splitting()
    {
        (int, decimal[], int, decimal)[] q = { (1, new decimal[] { 100, 0 }, 5, 10), (2, new decimal[] { 120, 50 }, 5, 10), (3, new decimal[] { 130, 60 }, 5, 10) };
        Assert.Equal(new[] { 1, 2, 3 }, SplitAwards.Candidates(Build(true, q)).Select(v => v.VendorId));
        Assert.Equal(new[] { 2, 3 }, SplitAwards.Candidates(Build(false, q)).Select(v => v.VendorId));
    }

    [Fact]
    public void Full_award_only_and_failed_suppliers_cannot_receive_a_part()
    {
        var r = Three(); r.Vendors.ElementAt(0).FullAwardOnly = true; r.Vendors.ElementAt(1).TechnicalPass = false;
        Assert.Equal(new[] { 3 }, SplitAwards.Candidates(r).Select(v => v.VendorId));
        Assert.NotEmpty(SplitAwards.Validate(r, Parts((1, 1, 10), (2, 3, 20), (3, 3, 30))));
    }

    [Fact]
    public void Allocation_must_cover_every_item_exactly()
    {
        var r = Three();
        Assert.Empty(SplitAwards.Validate(r, Parts((1, 1, 4), (1, 2, 6), (2, 2, 20), (3, 3, 30))));
        Assert.Single(SplitAwards.Validate(r, Parts((1, 1, 4), (2, 2, 20), (3, 3, 30))));                       // thiếu
        Assert.Single(SplitAwards.Validate(r, Parts((1, 1, 11), (2, 2, 20), (3, 3, 30))));                      // thừa
        Assert.Single(SplitAwards.Validate(r, Parts((1, 1, -1), (1, 2, 11), (2, 2, 20), (3, 3, 30))));          // âm
        Assert.Single(SplitAwards.Validate(r, Parts((1, 1, 9.999m), (1, 2, 0.001m), (2, 2, 20), (3, 3, 30))));  // quá hai số lẻ
        Assert.Single(SplitAwards.Validate(r, Parts((1, 1, 10), (2, 1, 20), (3, 1, 30))));                      // chỉ một NCC
        Assert.Single(SplitAwards.Validate(r, Parts((1, 99, 10), (2, 2, 20), (3, 3, 30))));                     // NCC lạ
        var partial = Build(true, (1, new decimal[] { 100, 0 }, 5, 10), (2, new decimal[] { 120, 50 }, 5, 10));
        Assert.Contains(SplitAwards.Validate(partial, Parts((1, 2, 10), (2, 1, 20))), e => e.Contains("V1"));   // không chào mà được giao
    }

    [Fact]
    public void Director_is_needed_when_not_announced_not_best_thin_or_dearer()
    {
        var best = Parts((1, 1, 10), (2, 2, 20), (3, 3, 30));
        Assert.Single(SplitAwards.ApprovalReasons(Three(allow: false), best, 3));
        Assert.Single(SplitAwards.ApprovalReasons(Three(), Parts((1, 1, 4), (1, 2, 6), (2, 2, 20), (3, 3, 30)), 3));
        Assert.Contains(SplitAwards.ApprovalReasons(Three(), best, 4), x => x.Contains("(3/4)"));
        Assert.Contains(SplitAwards.ApprovalReasons(Three(), Parts((1, 3, 10), (2, 3, 20), (3, 2, 30)), 3), x => x.Contains("cao hơn phương án một NCC"));
    }

    [Fact]
    public void Item_without_any_offer_is_reported_as_left_open()
    {
        var r = Build(true, (1, new decimal[] { 100, 0 }, 5, 10), (2, new decimal[] { 90, 0 }, 5, 10));
        var best = SplitAwards.Scenarios(r).Single(s => s.Key == "best");
        Assert.Equal(2, best.Parts.Single().VendorId);
        Assert.Equal(new[] { "Hàng 2" }, best.Missing);
        Assert.NotEmpty(SplitAwards.Validate(r, best.Parts));
        Assert.Empty(SplitAwards.Validate(r, best.Parts, allowRemainder: true));
    }

    // ----- luồng qua controller -----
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

    private static async Task<(EProcDbContext Db, int Rfq, int Buyer, int Director)> SetupAsync(bool allow)
    {
        var db = TestDb.Create();
        var (buyer, _, _, _, _, _) = TestDb.Seed(db);
        var dir = new AppUser { Username = "dir", FullName = "GĐ", Role = AppRoles.Director, Department = "BGĐ", PasswordHash = "x" };
        db.Users.Add(dir);
        for (var i = 2; i <= 3; i++) db.Vendors.Add(new Vendor { Code = "NCC00" + i, Name = "NCC " + i, TaxCode = "010000000" + i, Status = VendorStatus.Approved });
        await db.SaveChangesAsync();
        var ids = await db.Vendors.OrderBy(v => v.Id).Select(v => v.Id).ToListAsync();
        var r = Build(allow, (ids[0], new decimal[] { 100, 60, 10 }, 5, 10), (ids[1], new decimal[] { 120, 50, 11 }, 9, 10), (ids[2], new decimal[] { 130, 70, 9 }, 2, 10));
        foreach (var v in r.Vendors) v.Vendor = null;
        r.BuyerId = buyer.Id;
        db.Rfqs.Add(r); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        return (db, r.Id, buyer.Id, dir.Id);
    }

    private static async Task<List<SplitPartInput>> BestAsync(EProcDbContext db, int rfq)
    {
        var vids = await db.RfqVendors.Where(v => v.RfqId == rfq).OrderBy(v => v.VendorId).Select(v => v.VendorId).ToListAsync();
        var lines = await db.RfqLines.Where(l => l.RfqId == rfq).OrderBy(l => l.SortOrder).ToListAsync();
        return lines.Select((l, i) => new SplitPartInput { LineId = l.Id, VendorId = vids[i], Quantity = l.Quantity }).ToList();
    }

    [Fact]
    public async Task Announced_best_split_is_final_and_creates_one_order_per_supplier()
    {
        var (db, id, buyer, _) = await SetupAsync(allow: true);
        Assert.IsType<RedirectToActionResult>(await As(db, buyer, AppRoles.Buyer).Split(id, await BestAsync(db, id), "Giá tốt nhất từng món"));
        db.ChangeTracker.Clear();
        var r = await db.Rfqs.Include(x => x.Awards).ThenInclude(a => a.Vendor).Include(x => x.Vendors).SingleAsync();
        Assert.Equal(RfqStatus.Awarded, r.Status);
        Assert.Equal(3, r.Awards.Count);
        Assert.All(r.Vendors, v => Assert.True(r.WonBy(v.VendorId)));
        var pos = await db.PurchaseOrders.Include(p => p.Lines).ToListAsync();
        Assert.Equal(3, pos.Count);
        Assert.Equal(3, pos.Select(p => p.Number).Distinct().Count());
        Assert.All(pos, p => Assert.Single(p.Lines));
        Assert.Equal(r.PickedTotal, pos.Sum(p => p.Total));
        Assert.Equal(r.PickedSubTotal, pos.Sum(p => p.SubTotal));
    }

    [Fact]
    public async Task Director_returns_then_approves_and_the_signed_content_covers_the_allocation()
    {
        var (db, id, buyer, dir) = await SetupAsync(allow: false);
        await As(db, buyer, AppRoles.Buyer).Split(id, await BestAsync(db, id), "Chia");
        db.ChangeTracker.Clear();
        Assert.Equal(RfqStatus.PendingApproval, (await db.Rfqs.AsNoTracking().SingleAsync()).Status);
        Assert.Empty(db.PurchaseOrders);
        var sign = new SignatureService(db, new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider());
        var before = await sign.HashAsync(DocType.RFQ, id);

        await As(db, dir, AppRoles.Director).DecideResult(id, false, "Xem lại", null);
        db.ChangeTracker.Clear();
        var r = await db.Rfqs.Include(x => x.Awards).AsNoTracking().SingleAsync();
        Assert.Equal((RfqStatus.Opened, false, 0), (r.Status, r.IsSplitAward, r.Awards.Count));

        var parts = await BestAsync(db, id);
        parts.Add(new SplitPartInput { LineId = parts[0].LineId, VendorId = parts[1].VendorId, Quantity = 4 }); parts[0].Quantity = 6;
        await As(db, buyer, AppRoles.Buyer).Split(id, parts, "Chia số lượng"); db.ChangeTracker.Clear();
        Assert.NotEqual(before, await sign.HashAsync(DocType.RFQ, id));
        await As(db, dir, AppRoles.Director).DecideResult(id, true, null, null); db.ChangeTracker.Clear();
        var second = await db.PurchaseOrders.Include(p => p.Lines).SingleAsync(p => p.VendorId == parts[1].VendorId);
        Assert.Equal(new[] { 4m, 20m }, second.Lines.OrderBy(l => l.SortOrder).Select(l => l.Quantity));
    }

    [Fact]
    public async Task Invalid_allocation_keeps_the_form_and_changes_nothing()
    {
        var (db, id, buyer, _) = await SetupAsync(allow: true);
        var parts = await BestAsync(db, id); parts[0].Quantity = 9;
        var view = Assert.IsType<ViewResult>(await As(db, buyer, AppRoles.Buyer).Split(id, parts, "Chia"));
        Assert.Equal(9, ((SplitAwardViewModel)view.Model!).Parts[0].Quantity);
        db.ChangeTracker.Clear();
        Assert.Equal(RfqStatus.Opened, (await db.Rfqs.SingleAsync()).Status);
        Assert.Empty(db.RfqAwards);
    }

    [Fact]
    public void Amendment_threshold_counts_the_sibling_orders_of_a_split_rfq()
    {
        var po = new PurchaseOrder { VatPercent = 0, Status = PoStatus.Issued, Lines = { new PurchaseOrderLine { Id = 1, Description = "A", Quantity = 10, UnitPrice = 10 } } };
        po.Recalculate();
        var ch = PoChangeRules.Build(po, new[] { new PoLineInput(1, 11, 10) }, po.DeliveryDate, null, "x", 1, 1, DateTime.Today);
        Assert.Empty(PoChangeRules.ApprovalReasons(po, ch, 150, null, null, DateTime.Today));
        Assert.Single(PoChangeRules.ApprovalReasons(po, ch, 150, null, null, DateTime.Today, siblings: 60));
    }
}

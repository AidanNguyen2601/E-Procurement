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

/// <summary>Phần chưa có NCC của RFQ (để lại, đơn bị hủy), giá theo số lượng, sửa và thu hồi RFQ</summary>
public class RfqRemainderTests
{
    private static readonly RfqLine Line = new() { Id = 1, Description = "Hàng", Quantity = 100 };
    private static RfqVendor Quote(decimal price, params (decimal From, decimal Price)[] tiers) => new()
    { VendorId = 1, QuoteLines = { new VendorQuoteLine { RfqLineId = 1, UnitPrice = price, Tiers = tiers.Select(t => new VendorQuoteTier { MinQuantity = t.From, UnitPrice = t.Price }).ToList() } } };

    [Fact]
    public void Price_follows_the_quantity_break_and_the_smallest_break_is_the_minimum_order()
    {
        var v = Quote(90, (20, 110), (50, 100));
        Assert.Equal(0, SplitAwards.PriceOf(v, Line, 19));
        Assert.Equal(110, SplitAwards.PriceOf(v, Line, 20));
        Assert.Equal(110, SplitAwards.PriceOf(v, Line, 49.99m));
        Assert.Equal(100, SplitAwards.PriceOf(v, Line, 99));
        Assert.Equal(90, SplitAwards.PriceOf(v, Line, 100));
        Assert.Equal(90, SplitAwards.PriceOf(Quote(90), Line, 1));   // không khai mức: giá giữ nguyên
    }

    [Fact]
    public void Quantity_breaks_are_validated()
    {
        string? P(decimal basePrice, params (int L, decimal Q, decimal P)[] t) => SplitAwards.TierProblem(new[] { Line }, _ => basePrice, t.Select(x => new QuoteTierPayload(x.L, x.Q, x.P)).ToList());
        Assert.Null(P(90));
        Assert.Null(P(90, (1, 20, 110), (1, 50, 100)));
        Assert.NotNull(P(90, (2, 20, 110)));                    // mặt hàng lạ
        Assert.NotNull(P(0, (1, 20, 110)));                     // chưa có giá khi mua đủ
        Assert.NotNull(P(90, (1, 100, 95)));                    // bằng số lượng đủ
        Assert.NotNull(P(90, (1, 20, 0)));                      // thiếu giá
        Assert.NotNull(P(90, (1, 20, 110), (1, 20, 100)));      // trùng mức
        Assert.NotNull(P(90, (1, 20, 100), (1, 50, 110)));      // mua nhiều lại đắt hơn
        Assert.NotNull(P(90, (1, 20, 80)));                     // mua ít lại rẻ hơn giá mua đủ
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

    private record Ctx(EProcDbContext Db, int Rfq, int Buyer, int Director, int[] V, int[] L)
    {
        public RfqsController Buy => As(Db, Buyer, AppRoles.Buyer);
        public RfqsController Dir => As(Db, Director, AppRoles.Director);
        public Task<Rfq> RfqAsync(int? id = null)
        {
            Db.ChangeTracker.Clear();
            return Db.Rfqs.Include(r => r.Lines).Include(r => r.Awards).ThenInclude(a => a.Vendor).Include(r => r.Remainders).Include(r => r.Vendors).ThenInclude(v => v.QuoteLines).ThenInclude(q => q.Tiers).SingleAsync(r => r.Id == (id ?? Rfq));
        }
        /// <summary>Hủy đơn của một NCC như trang đơn hàng làm</summary>
        public async Task CancelOrderAsync(int vendor)
        {
            Db.ChangeTracker.Clear();
            var po = await Db.PurchaseOrders.SingleAsync(p => p.VendorId == vendor && p.Status != PoStatus.Cancelled);
            po.Status = PoStatus.Cancelled;
            Assert.NotNull(await RfqRemainders.OrderCancelledAsync(Db, po));
            await Db.SaveChangesAsync();
        }
        public List<SplitPartInput> Parts(params (int L, int V, decimal Q)[] p) => p.Select(x => new SplitPartInput { LineId = L[x.L], VendorId = V[x.V], Quantity = x.Q }).ToList();
    }

    /// <summary>Hai mặt hàng (10, 20), ba NCC; NCC 1 rẻ nhất món 1, NCC 2 rẻ nhất món 2, NCC 3 đắt nhất và có giá theo số lượng ở món 1</summary>
    private static async Task<Ctx> SetupAsync(bool package = false)
    {
        var db = TestDb.Create();
        var (buyer, _, _, _, _, _) = TestDb.Seed(db);
        var dir = new AppUser { Username = "dir", FullName = "GĐ", Role = AppRoles.Director, Department = "BGĐ", PasswordHash = "x" };
        db.Users.Add(dir);
        for (var i = 2; i <= 3; i++) db.Vendors.Add(new Vendor { Code = "NCC00" + i, Name = "NCC " + i, TaxCode = "010000000" + i, Status = VendorStatus.Approved });
        ProcurementPackage? pkg = null;
        if (package) { pkg = new ProcurementPackage { Number = "GM-1", Title = "Gói", BuyerId = buyer.Id, Status = PackageStatus.Executing, Method = ProcurementMethod.CompetitiveQuotation }; db.ProcurementPackages.Add(pkg); }
        await db.SaveChangesAsync();
        var v = await db.Vendors.OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync();
        var r = new Rfq { Number = "RFQ-1", Title = "Gói", BuyerId = buyer.Id, PackageId = pkg?.Id, Status = RfqStatus.Opened, OpenedAt = DateTime.Now, AllowSplitAward = true,
            Lines = { new RfqLine { Description = "Bàn", Unit = "Cái", Quantity = 10, SortOrder = 1 }, new RfqLine { Description = "Ghế", Unit = "Cái", Quantity = 20, SortOrder = 2 } } };
        db.Rfqs.Add(r); await db.SaveChangesAsync();
        var l = r.Lines.OrderBy(x => x.SortOrder).Select(x => x.Id).ToArray();
        void Add(int vendor, decimal p1, decimal p2) => db.RfqVendors.Add(new RfqVendor { RfqId = r.Id, VendorId = v[vendor], Responded = true, TechnicalPass = true, LeadTimeDays = 5, VatPercent = 10, TotalAmount = p1 * 10 + p2 * 20,
            QuoteLines = { new VendorQuoteLine { RfqLineId = l[0], UnitPrice = p1, Amount = p1 * 10 }, new VendorQuoteLine { RfqLineId = l[1], UnitPrice = p2, Amount = p2 * 20 } } });
        Add(0, 100, 60); Add(1, 110, 50); Add(2, 120, 70);
        await db.SaveChangesAsync();
        var q3 = await db.VendorQuoteLines.FirstAsync(q => q.RfqLineId == l[0] && q.UnitPrice == 120);
        db.VendorQuoteTiers.Add(new VendorQuoteTier { VendorQuoteLineId = q3.Id, MinQuantity = 4, UnitPrice = 150 });
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        return new Ctx(db, r.Id, buyer.Id, dir.Id, v, l);
    }

    [Fact]
    public async Task Leaving_a_part_open_needs_consent_and_the_director()
    {
        var c = await SetupAsync();
        var parts = c.Parts((0, 0, 10));
        Assert.IsType<ViewResult>(await c.Buy.Split(c.Rfq, parts, "Chưa mua ghế"));                     // không tích "để lại" thì báo thiếu
        Assert.IsType<RedirectToActionResult>(await c.Buy.Split(c.Rfq, parts, "Chưa mua ghế", allowRemainder: true));
        var r = await c.RfqAsync();
        Assert.Equal(RfqStatus.PendingApproval, r.Status);
        Assert.Contains("Để lại chưa chọn NCC: Ghế (20)", r.ResultApprovalReason);
        await c.Dir.DecideResult(c.Rfq, true, null, null);
        r = await c.RfqAsync();
        Assert.Equal((RfqStatus.Awarded, 20m), (r.Status, SplitAwards.Need(r)[c.L[1]]));
        Assert.Single(c.Db.PurchaseOrders);
    }

    [Fact]
    public async Task Cancelled_order_moves_to_the_next_supplier_only_after_the_director_signs()
    {
        var c = await SetupAsync();
        await c.Buy.Split(c.Rfq, c.Parts((0, 0, 10), (1, 1, 20)), "Tốt nhất");
        await c.CancelOrderAsync(c.V[0]);
        var r = await c.RfqAsync();
        Assert.Equal(10, SplitAwards.Need(r)[c.L[0]]);
        Assert.False(r.WonBy(c.V[0])); Assert.True(r.WonBy(c.V[1]));
        Assert.DoesNotContain(SplitAwards.Candidates(r), v => v.VendorId == c.V[0]);                    // không xét lại NCC đã bỏ đơn
        Assert.Equal(c.V[1], SplitAwards.Scenarios(r)[0].Parts.Single().VendorId);                       // NCC kế tiếp: 110 < 120

        await c.Buy.Split(c.Rfq, c.Parts((0, 1, 10)), "NCC 1 từ chối");
        r = await c.RfqAsync();
        Assert.Equal((RfqStatus.PendingApproval, 1), (r.Status, r.Round));
        Assert.True(r.HasResult); Assert.True(r.WonBy(c.V[1]));                                          // kết quả cũ vẫn hiệu lực trong lúc chờ
        Assert.Contains("đơn đã hủy: NCC thử", r.ResultApprovalReason);
        Assert.IsType<BadRequestResult>(await c.Buy.Cancel(c.Rfq, "x"));

        await c.Dir.DecideResult(c.Rfq, false, "Xem lại", null);
        r = await c.RfqAsync();
        Assert.Equal((RfqStatus.Awarded, true, 10m), (r.Status, r.IsSplitAward, SplitAwards.Need(r)[c.L[0]]));
        Assert.Equal(2, r.Awards.Count);

        // chia phần còn lại theo số lượng: NCC 3 nhận 4 với giá của mức từ 4
        Assert.IsType<ViewResult>(await c.Buy.Split(c.Rfq, c.Parts((0, 1, 7), (0, 2, 3)), "Chia"));      // dưới số lượng tối thiểu
        await c.Buy.Split(c.Rfq, c.Parts((0, 1, 6), (0, 2, 4)), "Chia");
        await c.Dir.DecideResult(c.Rfq, true, null, null);
        r = await c.RfqAsync();
        Assert.Empty(SplitAwards.Need(r));
        var pos = await c.Db.PurchaseOrders.Include(p => p.Lines).Where(p => p.Status != PoStatus.Cancelled).ToListAsync();
        Assert.Equal(3, pos.Count);                                                                      // đơn ghế cũ + hai đơn mới
        var third = pos.Single(p => p.VendorId == c.V[2]).Lines.Single();
        Assert.Equal((4m, 150m), (third.Quantity, third.UnitPrice));
        Assert.Equal(pos.Sum(p => p.SubTotal), r.WonSubTotal);
        Assert.Equal(pos.Sum(p => p.Total), r.PickedTotal);
    }

    [Fact]
    public async Task Single_winner_that_drops_out_can_be_replaced_too()
    {
        var c = await SetupAsync();
        await c.Buy.Award(c.Rfq, c.V[1], "Rẻ nhất cả gói");
        var r = await c.RfqAsync();
        Assert.False(r.IsSplitAward); Assert.Empty(SplitAwards.Need(r));
        await c.CancelOrderAsync(c.V[1]);
        r = await c.RfqAsync();
        Assert.Equal(2, SplitAwards.Need(r).Count); Assert.False(r.WonBy(c.V[1])); Assert.Null(r.WonNames);
        await c.Buy.Split(c.Rfq, c.Parts((0, 0, 10), (1, 0, 20)), "Giao cả gói cho NCC kế tiếp");        // một NCC nhận cả phần còn lại là hợp lệ
        await c.Dir.DecideResult(c.Rfq, true, null, null);
        r = await c.RfqAsync();
        Assert.Equal(c.V[0], r.AwardedVendorId); Assert.Empty(SplitAwards.Need(r));
        Assert.Equal(2, (await c.Db.PurchaseOrders.Include(p => p.Lines).SingleAsync(p => p.VendorId == c.V[0])).Lines.Count);
    }

    [Fact]
    public async Task Full_award_only_supplier_can_take_over_the_whole_package_but_not_a_part()
    {
        var c = await SetupAsync();
        var q = await c.Db.RfqVendors.SingleAsync(v => v.VendorId == c.V[0]); q.FullAwardOnly = true; await c.Db.SaveChangesAsync();
        await c.Buy.Award(c.Rfq, c.V[1], "x"); await c.CancelOrderAsync(c.V[1]);
        var r = await c.RfqAsync();
        Assert.Contains(SplitAwards.Candidates(r), v => v.VendorId == c.V[0]);
        List<SplitPart> P(params (int L, int V, decimal Q)[] p) => p.Select(x => new SplitPart(c.L[x.L], c.V[x.V], x.Q)).ToList();
        Assert.Empty(SplitAwards.Validate(r, P((0, 0, 10), (1, 0, 20))));
        Assert.NotEmpty(SplitAwards.Validate(r, P((0, 0, 10), (1, 2, 20))));
        Assert.NotEmpty(SplitAwards.Validate(r, P((0, 0, 10)), allowRemainder: true));
    }

    [Fact]
    public async Task Follow_up_rfq_takes_the_open_part_and_cancelling_it_gives_the_part_back()
    {
        var c = await SetupAsync();
        await c.Buy.Split(c.Rfq, c.Parts((0, 0, 10), (1, 1, 20)), "x"); await c.CancelOrderAsync(c.V[0]);
        await c.Buy.FollowUp(c.Rfq);
        var child = await c.RfqAsync(await c.Db.Rfqs.Where(x => x.ParentRfqId == c.Rfq).Select(x => x.Id).SingleAsync());
        Assert.Equal((RfqStatus.Draft, 10m), (child.Status, child.Lines.Single().Quantity));
        Assert.Equal(new[] { c.V[1], c.V[2] }, child.Vendors.Select(v => v.VendorId).OrderBy(x => x));   // không mời lại NCC đã bỏ đơn
        Assert.Empty(SplitAwards.Need(await c.RfqAsync()));
        Assert.Equal(new[] { c.Rfq, child.Id }, (await RfqRemainders.FamilyAsync(c.Db, child.Id)).OrderBy(x => x));
        await c.Buy.Publish(child.Id);
        Assert.Equal(RfqStatus.Draft, (await c.RfqAsync(child.Id)).Status);                              // chưa đủ số NCC tối thiểu
        await c.Buy.Cancel(child.Id, "Không mời nữa");
        Assert.Equal(10, SplitAwards.Need(await c.RfqAsync())[c.L[0]]);
    }

    [Fact]
    public async Task Package_stays_open_until_every_part_is_settled()
    {
        var c = await SetupAsync(package: true);
        var pkg = await c.Db.ProcurementPackages.Select(p => p.Id).SingleAsync();
        await c.Buy.Split(c.Rfq, c.Parts((0, 0, 10), (1, 1, 20)), "x"); await c.CancelOrderAsync(c.V[0]);
        (await c.Db.PurchaseOrders.SingleAsync(p => p.VendorId == c.V[1])).Status = PoStatus.Received; await c.Db.SaveChangesAsync();
        await Packages.CompleteIfDoneAsync(c.Db, pkg); await c.Db.SaveChangesAsync();
        Assert.Equal(PackageStatus.Executing, (await c.Db.ProcurementPackages.SingleAsync()).Status);
        await c.Buy.CloseRemainder(c.Rfq, null);
        Assert.Single(SplitAwards.Need(await c.RfqAsync()));                                             // thiếu lý do: không đóng
        await c.Buy.CloseRemainder(c.Rfq, "Hết nhu cầu");
        Assert.Empty(SplitAwards.Need(await c.RfqAsync()));
        Assert.Equal(PackageStatus.Completed, (await c.Db.ProcurementPackages.SingleAsync()).Status);
    }

    [Fact]
    public async Task Draft_can_be_edited_and_published_rfq_recalled_only_before_the_first_quote()
    {
        var c = await SetupAsync();
        async Task<int> NewAsync(RfqStatus s, bool responded)
        {
            var r = new Rfq { Number = "RFQ-" + Guid.NewGuid().ToString("N")[..8], Title = "Cũ", BuyerId = c.Buyer, Status = s, Deadline = DateTime.Today.AddDays(5), Lines = { new RfqLine { Description = "A", Quantity = 1, SortOrder = 1 } } };
            foreach (var v in c.V) r.Vendors.Add(new RfqVendor { VendorId = v, Responded = responded && v == c.V[0] });
            c.Db.Rfqs.Add(r); await c.Db.SaveChangesAsync(); c.Db.ChangeTracker.Clear(); return r.Id;
        }
        RfqCreateViewModel Form(int id, params int[] vendors) => new() { Id = id, Title = "Mới", Deadline = DateTime.Today.AddDays(9), AllowSplitAward = true, VendorIds = vendors.ToList(),
            Lines = { new LineInput { Description = "B", Quantity = 2 }, new LineInput { Description = "C", Quantity = 3 } } };

        var quoted = await NewAsync(RfqStatus.Open, true);
        await c.Buy.Recall(quoted, "Sửa"); Assert.Equal(RfqStatus.Open, (await c.RfqAsync(quoted)).Status);
        var open = await NewAsync(RfqStatus.Open, false);
        Assert.IsType<BadRequestResult>(await c.Buy.Edit(Form(open, c.V)));
        await c.Buy.Recall(open, null); Assert.Equal(RfqStatus.Open, (await c.RfqAsync(open)).Status);   // bắt buộc lý do
        await c.Buy.Recall(open, "Sửa số lượng"); Assert.Equal(RfqStatus.Draft, (await c.RfqAsync(open)).Status);

        var extra = new Vendor { Code = "NCC009", Name = "NCC 9", TaxCode = "0100000009", Status = VendorStatus.Approved };
        c.Db.Vendors.Add(extra); await c.Db.SaveChangesAsync(); c.Db.ChangeTracker.Clear();
        Assert.IsType<RedirectToActionResult>(await c.Buy.Edit(Form(open, c.V[0], c.V[1], extra.Id)));
        var r = await c.RfqAsync(open);
        Assert.Equal(("Mới", true, "B,C"), (r.Title, r.AllowSplitAward, string.Join(",", r.Lines.OrderBy(l => l.SortOrder).Select(l => l.Description))));
        Assert.Equal(new[] { c.V[0], c.V[1], extra.Id }, r.Vendors.Select(v => v.VendorId).OrderBy(x => x));
        Assert.Contains(await c.Db.ApprovalHistories.ToListAsync(), h => h.Action == "Sửa RFQ" && h.Comment!.Contains("cho phép chia kết quả") && h.Comment.Contains("+1 / −1"));
    }
}

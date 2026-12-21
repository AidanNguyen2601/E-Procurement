using System.Security.Claims;
using System.Text.Json;
using EProcurement.Web.Controllers;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Infrastructure.Reporting;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection;

namespace EProcurement.Tests;

/// <summary>Cảnh báo đề nghị trùng / không cần thiết, gợi ý giá trên PR / PO, báo cáo chi tiêu lẻ</summary>
public class PurchaseHintTailSpendTests
{
    private class NoTempData : Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private static T As<T>(T c, EProcDbContext db, int user, string role, IServiceProvider? sp = null) where T : Controller
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, user.ToString()), new Claim(ClaimTypes.Role, role) }, "t")) };
        http.RequestServices = sp ?? TestServices.Create(db);
        c.ControllerContext = new ControllerContext { HttpContext = http };
        c.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(http, new NoTempData());
        return c;
    }

    private static PurchaseOrder Po(Vendor v, string no, DateTime date, int itemId, decimal qty, decimal price, PoStatus status = PoStatus.Received, decimal received = -1) => new()
    {
        Number = no, VendorId = v.Id, CompanyId = 1, Status = status, OrderDate = date, DeliveryDate = date, PaymentTerms = "30 ngày",
        Lines = { new PurchaseOrderLine { Description = "Hàng " + itemId, Unit = "Cái", ItemId = itemId, Quantity = qty, ReceivedQuantity = received < 0 ? qty : received, UnitPrice = price, Amount = qty * price } }
    };

    /// <summary>Laptop: mua 3 lần (2 NCC), một PO đang chờ giao 3 cái, một PR khác đang chờ duyệt, tồn kho 4 cái, có hợp đồng khung</summary>
    private static (EProcDbContext Db, AppUser User, Item Laptop, Item Paper, PurchaseRequest Pr) Seed()
    {
        var db = TestDb.Create();
        var (user, v1, _, _, laptop, paper) = TestDb.Seed(db);
        var v2 = new Vendor { Code = "NCC002", Name = "NCC hai", Status = VendorStatus.Approved };
        db.Add(v2); db.SaveChanges();
        var t = DateTime.Today;
        db.AddRange(Po(v1, "PO-1", t.AddMonths(-14), laptop.Id, 1, 18_000_000), Po(v1, "PO-2", t.AddMonths(-5), laptop.Id, 2, 19_000_000),
            Po(v2, "PO-3", t.AddDays(-20), laptop.Id, 1, 20_000_000), Po(v2, "PO-4", t.AddDays(-2), laptop.Id, 3, 25_000_000, PoStatus.Issued, received: 0),
            Po(v1, "PO-X", t.AddDays(-1), laptop.Id, 1, 1_000, PoStatus.Cancelled));
        var other = new PurchaseRequest { Number = "PR-OTHER", Title = "Laptop", Department = "Phòng CNTT", RequesterId = user.Id, CompanyId = 1, Status = PrStatus.Submitted,
            Lines = { new PurchaseRequestLine { ItemId = laptop.Id, Description = "Laptop", Quantity = 2, EstimatedPrice = 20_000_000 } } };
        var mine = new PurchaseRequest { Number = "PR-MINE", Title = "Laptop", Department = "Phòng CNTT", RequesterId = user.Id, CompanyId = 1, Status = PrStatus.Draft,
            Lines = { new PurchaseRequestLine { ItemId = laptop.Id, Description = "Laptop", Quantity = 1, EstimatedPrice = 20_000_000 }, new PurchaseRequestLine { ItemId = paper.Id, Description = "Giấy", Quantity = 5 } } };
        db.AddRange(other, mine,
            new ItemStockPolicy { CompanyId = 1, ItemId = laptop.Id, Opening = 4, TrackFrom = t.AddDays(-1), IsActive = true },
            new Contract { Number = "HDK-1", Title = "Khung laptop", VendorId = v2.Id, CompanyId = 1, IsFramework = true, Status = ContractStatus.Active, EndDate = t.AddMonths(6),
                Lines = { new ContractLine { ItemId = laptop.Id, Description = "Laptop", Quantity = 50, UnitPrice = 19_500_000 } } });
        db.SaveChanges();
        return (db, user, laptop, paper, mine);
    }

    [Fact]
    public void Price_history_and_alert_follow_the_latest_purchase()
    {
        var t = new DateTime(2026, 12, 1);
        var h = PurchaseHints.History(new[] { (t.AddMonths(-13), 100m, 1m, "A", "PO-1"), (t.AddMonths(-2), 120m, 3m, "B", "PO-2"), (t.AddDays(-3), 110m, 1m, "A", "PO-3"), (t.AddDays(-1), 0m, 1m, "C", "PO-0") }, t);
        Assert.Equal((110m, "PO-3", "A", 117.5m, 110m, 120m, 2, 2), (h.LastPrice!.Value, h.LastPo, h.LastVendor, h.Avg12!.Value, h.Min12!.Value, h.Max12!.Value, h.Count12, h.Vendors.Count));
        Assert.Null(PurchaseHints.PriceAlert(121, h, 10));               // +10% đúng ngưỡng: không báo
        Assert.Contains("12%", PurchaseHints.PriceAlert(123.2m, h, 10));
        Assert.Null(PurchaseHints.PriceAlert(500, PurchaseHints.History(Array.Empty<(DateTime, decimal, decimal, string, string)>(), t), 10));
    }

    [Fact]
    public async Task Open_requests_orders_stock_and_framework_contracts_are_flagged()
    {
        var (db, _, laptop, paper, pr) = Seed();
        var hints = await PurchaseHints.ForItemsAsync(db, new[] { laptop.Id, paper.Id }, excludePrId: pr.Id);
        var h = hints[laptop.Id];
        Assert.Equal(("PR-OTHER", "PO-4", 3m, 4m, "HDK-1"), (h.OpenRequests.Single().Number, h.OpenOrders.Single().Number, h.OpenOrders.Single().Quantity, h.OnHand!.Value, h.Framework!.Value.Number));
        Assert.Equal(("PO-4", 25_000_000m), (h.Price.LastPo, h.Price.LastPrice!.Value));   // PO đã gửi NCC cũng là giá đã chốt; PO hủy không tính
        var detailed = h.NeedWarnings();
        Assert.Equal(4, detailed.Count);
        Assert.Contains(detailed, w => w.Contains("PR-OTHER"));
        var plain = h.NeedWarnings(detailed: false);
        Assert.DoesNotContain(plain, w => w.Contains("PR-OTHER") || w.Contains("PO-4") || w.Contains("19.500.000") || w.Contains("19,500,000"));
        Assert.Empty(hints[paper.Id].NeedWarnings());
        Assert.Null(hints[paper.Id].PriceSummary());
        // PO đang xem không tự tính vào giá và PO chờ giao
        var forPo4 = (await PurchaseHints.ForItemsAsync(db, new[] { laptop.Id }, excludePoId: db.PurchaseOrders.Single(p => p.Number == "PO-4").Id))[laptop.Id];
        Assert.Equal(("PO-3", 0), (forPo4.Price.LastPo, forPo4.OpenOrders.Count));
        Assert.Contains("25%", PurchaseHints.PriceAlert(25_000_000, forPo4.Price, 10));
    }

    [Fact]
    public async Task Requesters_get_quantities_only_and_cannot_read_order_prices()
    {
        var (db, user, laptop, _, pr) = Seed();
        static JsonElement J(IActionResult r) => JsonDocument.Parse(JsonSerializer.Serialize(((JsonResult)r).Value)).RootElement;
        var asRequester = J(await As(new PurchaseRequestsController(db, TestDb.Settings()), db, user.Id, AppRoles.Requester).ItemHint(laptop.Id, pr.Id));
        Assert.Equal(JsonValueKind.Null, asRequester.GetProperty("price").ValueKind);
        Assert.DoesNotContain(asRequester.GetProperty("messages").EnumerateArray(), m => m.GetString()!.Contains("PR-OTHER"));
        var asBuyer = J(await As(new PurchaseRequestsController(db, TestDb.Settings()), db, user.Id, AppRoles.Buyer).ItemHint(laptop.Id, pr.Id));
        Assert.Contains("PO-4", asBuyer.GetProperty("price").GetString());
        Assert.IsType<ForbidResult>(await As(new PurchaseOrdersController(db, TestDb.Settings()), db, user.Id, AppRoles.Requester).ItemHint(laptop.Id, 1, null));
        var po = J(await As(new PurchaseOrdersController(db, TestDb.Settings()), db, user.Id, AppRoles.Buyer).ItemHint(laptop.Id, 30_000_000, null));
        Assert.Contains("20%", po.GetProperty("messages")[0].GetString());
    }

    [Fact]
    public void Tail_vendors_are_those_after_the_first_80_percent()
    {
        Assert.Equal(new HashSet<int> { 3, 4 }, TailSpend.TailVendors(new[] { (1, 600m), (2, 250m), (3, 100m), (4, 50m), (5, 0m) }));
        Assert.Empty(TailSpend.TailVendors(new[] { (1, 100m) }));
        Assert.StartsWith("Gom nhà cung cấp", TailSpend.Suggest(5, 3, 0, false, 100));
        Assert.StartsWith("Đã có hợp đồng khung", TailSpend.Suggest(5, 3, 0, true, 40));
        Assert.StartsWith("Gom đơn nhỏ", TailSpend.Suggest(6, 1, 5, false, 100));
        Assert.Null(TailSpend.Suggest(2, 1, 1, false, 100));
    }

    [Fact]
    public async Task Tail_spend_report_lists_small_one_time_vendors_and_categories_to_consolidate()
    {
        var db = TestDb.Create();
        var (_, big, _, _, laptop, paper) = TestDb.Seed(db);
        var smalls = Enumerable.Range(1, 5).Select(i => new Vendor { Code = "L" + i, Name = "NCC lẻ " + i, Status = VendorStatus.Approved }).ToList();
        db.AddRange(smalls); db.SaveChanges();
        var t = DateTime.Today.AddDays(-10);
        db.Add(Po(big, "PO-B", t, laptop.Id, 10, 20_000_000));
        for (var i = 0; i < 5; i++) db.Add(Po(smalls[i], "PO-S" + i, t, paper.Id, 10, 100_000));
        db.SaveChanges();
        var r = await new StandardReports(db, Options.Create(new ProcurementSettings())).BuildAsync("tail-spend", new ReportFilter { From = DateTime.Today.AddDays(-30), To = DateTime.Today });
        Assert.StartsWith("5.000.000", r.Kpis[1].Value.Replace(",", "."));
        Assert.Equal("5", r.Kpis[2].Value);   // 5 đơn nhỏ
        Assert.Equal("6", r.Kpis[3].Value);   // cả 6 NCC đều chỉ có một PO trong kỳ
        var vpp = r.Tables[0].Rows.First();
        Assert.Equal(("Văn phòng phẩm", 5, 5, "Không"), ((string)vpp[0]!, (int)vpp[2]!, (int)vpp[4]!, (string)vpp[7]!));
        Assert.StartsWith("Gom nhà cung cấp", (string)vpp[8]!);
        Assert.Equal(5, r.Tables[1].Rows.Count);
    }
}

/// <summary>Quy đổi đơn vị tính, chế độ chặn / bắt buộc lý do, ngưỡng báo cáo cấu hình được</summary>
public class PurchaseCheckSettingsTests
{
    private class NoTempData : Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private static T As<T>(T c, IServiceProvider sp, int user, string role) where T : Controller
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, user.ToString()), new Claim(ClaimTypes.Role, role) }, "t")), RequestServices = sp };
        c.ControllerContext = new ControllerContext { HttpContext = http };
        c.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(http, new NoTempData());
        return c;
    }

    [Fact]
    public void Unit_conversion_text_is_parsed_and_validated()
    {
        var (map, err) = UnitConversion.Parse("Thùng=24\nhộp = 10,5; Lốc=6");
        Assert.Null(err);
        Assert.Equal((24m, 10.5m, 1m, 1m, (decimal?)null), (UnitConversion.Factor("THÙNG", "Chai", map)!.Value, UnitConversion.Factor("Hộp", "Chai", map)!.Value,
            UnitConversion.Factor(" chai ", "Chai", map)!.Value, UnitConversion.Factor(null, "Chai", map)!.Value, UnitConversion.Factor("Két", "Chai", map)));
        Assert.NotNull(UnitConversion.Parse("Thùng=0").Error);
        Assert.NotNull(UnitConversion.Parse("Thùng 24").Error);
    }

    [Fact]
    public async Task Prices_and_quantities_in_other_units_are_converted_or_set_aside()
    {
        var db = TestDb.Create();
        var (user, v, _, _, _, paper) = TestDb.Seed(db);   // giấy: đơn vị gốc Ram
        paper.UnitConversions = "Thùng=5"; db.SaveChanges();
        var t = DateTime.Today;
        PurchaseOrder Po(string no, int days, string unit, decimal qty, decimal price, PoStatus st = PoStatus.Received) => new()
        {
            Number = no, VendorId = v.Id, CompanyId = 1, Status = st, OrderDate = t.AddDays(-days), DeliveryDate = t, PaymentTerms = "30 ngày",
            Lines = { new PurchaseOrderLine { Description = "Giấy", Unit = unit, ItemId = paper.Id, Quantity = qty, ReceivedQuantity = st == PoStatus.Issued ? 0 : qty, UnitPrice = price } }
        };
        db.AddRange(Po("PO-RAM", 30, "Ram", 10, 80_000), Po("PO-THUNG", 5, "Thùng", 2, 450_000), Po("PO-KET", 3, "Két", 1, 1_000_000), Po("PO-OPEN", 1, "Thùng", 3, 450_000, PoStatus.Issued));
        db.SaveChanges();
        var h = (await PurchaseHints.ForItemsAsync(db, new[] { paper.Id }))[paper.Id];
        Assert.Equal(("PO-OPEN", 90_000m, 1), (h.Price.LastPo, h.Price.LastPrice!.Value, h.SkippedPriceRows));   // Thùng 450.000 = 90.000/Ram; Két không quy đổi được
        Assert.Contains("450.000", h.PriceSummary("Thùng")!.Replace(",", "."));
        Assert.Contains("chưa có quy đổi", h.PriceSummary("Két")!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("15 Ram", h.NeedWarnings()[0]);                                                     // 3 Thùng chờ giao = 15 Ram
        Assert.Contains("%", h.PriceAlert(110_000, "Ram", 10)!);
        Assert.Null(h.PriceAlert(490_000, "Thùng", 10));                                                    // 98.000/Ram: +8,9%
        var off = (await PurchaseHints.ForItemsAsync(db, new[] { paper.Id }, convertUnits: false))[paper.Id];
        Assert.Equal(("PO-RAM", 3), (off.Price.LastPo, off.SkippedPriceRows));   // tắt quy đổi: chỉ so cùng đơn vị gốc (2 dòng Thùng + 1 Két bỏ qua)
    }

    [Fact]
    public async Task Submission_policy_can_block_or_require_a_reason()
    {
        var db = TestDb.Create();
        var (user, v, _, _, laptop, _) = TestDb.Seed(db);
        var other = new PurchaseRequest { Number = "PR-A", Title = "Laptop", Department = "P", RequesterId = user.Id, CompanyId = 1, Status = PrStatus.Approved, Lines = { new PurchaseRequestLine { ItemId = laptop.Id, Description = "Laptop", Quantity = 1 } } };
        var mine = new PurchaseRequest { Number = "PR-B", Title = "Laptop", Department = "P", RequesterId = user.Id, CompanyId = 1, Status = PrStatus.Draft, Lines = { new PurchaseRequestLine { ItemId = laptop.Id, Description = "Laptop", Quantity = 1 } } };
        db.AddRange(other, mine); db.SaveChanges();
        var sp = TestServices.Create(db);
        var store = sp.GetRequiredService<SettingsStore>();
        Assert.Single(await PurchaseHints.PrWarningsAsync(db, mine, await store.PurchaseChecksAsync()));
        Assert.Empty(await PurchaseHints.PrWarningsAsync(db, mine, new PurchaseCheckSettings { CheckOpenRequests = false }));

        await store.SaveAsync(SettingsStore.PurchaseChecks, new PurchaseCheckSettings { PrPolicy = CheckPolicy.Block });
        var c = As(new PurchaseRequestsController(db, TestDb.Settings()), sp, user.Id, AppRoles.Requester);
        await c.Submit(mine.Id, "cần gấp");
        Assert.Equal(PrStatus.Draft, mine.Status);
        Assert.StartsWith("Không gửi duyệt được", (string)c.TempData["Error"]!);

        await store.SaveAsync(SettingsStore.PurchaseChecks, new PurchaseCheckSettings { PrPolicy = CheckPolicy.RequireReason });
        c = As(new PurchaseRequestsController(db, TestDb.Settings()), sp, user.Id, AppRoles.Requester);
        await c.Submit(mine.Id, null);
        Assert.Equal(PrStatus.Draft, mine.Status);
        Assert.Contains("nhập lý do", (string)c.TempData["Error"]!);

        // đơn hàng: chặn khi giá cao hơn lần mua gần nhất
        db.Add(new PurchaseOrder { Number = "PO-OLD", VendorId = v.Id, CompanyId = 1, Status = PoStatus.Received, OrderDate = DateTime.Today.AddDays(-9), DeliveryDate = DateTime.Today, PaymentTerms = "30 ngày",
            Lines = { new PurchaseOrderLine { Description = "Laptop", Unit = "Cái", ItemId = laptop.Id, Quantity = 1, ReceivedQuantity = 1, UnitPrice = 20_000_000 } } });
        var po = new PurchaseOrder { Number = "PO-NEW", VendorId = v.Id, CompanyId = 1, Status = PoStatus.Draft, DeliveryDate = DateTime.Today, PaymentTerms = "30 ngày",
            Lines = { new PurchaseOrderLine { Description = "Laptop", Unit = "Cái", ItemId = laptop.Id, Quantity = 1, UnitPrice = 25_000_000 } } };
        db.Add(po); db.SaveChanges();
        await store.SaveAsync(SettingsStore.PurchaseChecks, new PurchaseCheckSettings { PoPricePolicy = CheckPolicy.Block, PriceAlertPercent = 15 });
        var pc = As(new PurchaseOrdersController(db, TestDb.Settings()), sp, user.Id, AppRoles.Buyer);
        await pc.Submit(po.Id, null);
        Assert.Equal(PoStatus.Draft, po.Status);
        Assert.Contains("25%", (string)pc.TempData["Error"]!);
    }

    [Fact]
    public async Task Tail_spend_thresholds_come_from_settings()
    {
        Assert.Equal(new HashSet<int> { 4 }, TailSpend.TailVendors(new[] { (1, 600m), (2, 250m), (3, 100m), (4, 50m) }, 95));
        Assert.Null(TailSpend.Suggest(5, 3, 0, false, 100, new PurchaseCheckSettings { MinPosToConsolidate = 6 }));
        var db = TestDb.Create();
        var (_, v, _, _, _, paper) = TestDb.Seed(db);
        db.Add(new PurchaseOrder { Number = "PO-1", VendorId = v.Id, CompanyId = 1, Status = PoStatus.Approved, OrderDate = DateTime.Today, DeliveryDate = DateTime.Today, PaymentTerms = "30 ngày",
            Lines = { new PurchaseOrderLine { Description = "Giấy", ItemId = paper.Id, Quantity = 10, UnitPrice = 100_000, Amount = 1_000_000 } } });
        db.SaveChanges();
        var store = TestServices.Create(db).GetRequiredService<SettingsStore>();
        await store.SaveAsync(SettingsStore.PurchaseChecks, new PurchaseCheckSettings { SmallPoAmount = 500_000, SavingRatePercent = 10 });
        var r = await new StandardReports(db, Options.Create(new ProcurementSettings()), store).BuildAsync("tail-spend", new ReportFilter { From = DateTime.Today.AddDays(-1), To = DateTime.Today });
        Assert.Equal("0", r.Kpis[2].Value);              // 1 triệu không còn là đơn nhỏ khi ngưỡng là 500 nghìn
        Assert.Contains("10%", r.Kpis[4].Hint);
    }
}

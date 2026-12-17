using System.Globalization;
using System.Security.Claims;
using EProcurement.Web.Controllers;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Infrastructure.Reporting;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Tests;

/// <summary>Kho nhận trên đơn hàng, kiểm kê / trả hàng theo lô, khóa sổ kho, báo cáo tiếng Anh</summary>
public class GapFillTests
{
    private class NoTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private static T As<T>(T c, EProcDbContext db, int user, string role = AppRoles.Buyer) where T : Controller
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, user.ToString()), new Claim(ClaimTypes.Role, role) }, "t")) };
        http.RequestServices = TestServices.Create(db);
        c.ControllerContext = new ControllerContext { HttpContext = http }; c.TempData = new TempDataDictionary(http, new NoTempData());
        return c;
    }

    private static readonly DateTime Today = DateTime.Today;

    private record Ctx(EProcDbContext Db, int User, int Item, int Main, int Second, PurchaseOrder Po);

    /// <summary>Kho chính nhận lô A (10, hạn 30 ngày) và lô B (10, hạn 90 ngày) cách đây 40 ngày</summary>
    private static async Task<Ctx> SetupAsync()
    {
        var db = TestDb.Create();
        var (user, vendor, _, _, item, _) = TestDb.Seed(db);
        var main = await WarehouseStock.EnsureDefaultAsync(db, 1);
        var second = new Warehouse { CompanyId = 1, Code = "K2", Name = "Kho 2", IsActive = true };
        var po = new PurchaseOrder { Number = "PO-G", VendorId = vendor.Id, CompanyId = 1, Status = PoStatus.Received, DeliveryDate = Today };
        po.Lines.Add(new PurchaseOrderLine { ItemId = item.Id, Description = "x", Unit = "c", Quantity = 20, ReceivedQuantity = 20, UnitPrice = 100 });
        db.AddRange(second, po, new ItemStockPolicy { CompanyId = 1, ItemId = item.Id, TrackFrom = Today.AddDays(-90), IsActive = true });
        await db.SaveChangesAsync();
        var g = new GoodsReceipt { Number = "GRN-G", CompanyId = 1, PurchaseOrderId = po.Id, ReceivedById = user.Id, ReceiptDate = Today.AddDays(-40) };
        g.Lines.Add(new GoodsReceiptLine { PurchaseOrderLineId = po.Lines.First().Id, QuantityAccepted = 10, LotNo = "A", ExpiryDate = Today.AddDays(30), UnitCost = 100 });
        g.Lines.Add(new GoodsReceiptLine { PurchaseOrderLineId = po.Lines.First().Id, QuantityAccepted = 10, LotNo = "B", ExpiryDate = Today.AddDays(90), UnitCost = 100 });
        db.Add(g); await db.SaveChangesAsync();
        return new Ctx(db, user.Id, item.Id, main.Id, second.Id, po);
    }

    private static async Task<string> LotsAsync(Ctx c, int wh) => string.Join(" ", (await LotStock.LoadAsync(c.Db)).Where(l => l.WarehouseId == wh).Select(l => $"{l.LotNo ?? "-"}:{l.Qty:0.##}"));

    [Fact]
    public void Incoming_orders_for_a_warehouse_count_first_and_only_for_that_warehouse()
    {
        var levels = new[] { new WarehouseLevel(1, 2, 10, 20), new WarehouseLevel(2, 1, 10, 20), new WarehouseLevel(3, 50, 0, 0) };
        var plan = WarehouseReorders.Plan(9, levels, onOrder: 0, incomingTo: new Dictionary<int, decimal> { [1] = 15 });
        var w1 = plan.Single(p => p.WarehouseId == 1); var w2 = plan.Single(p => p.WarehouseId == 2);
        Assert.Equal((15m, 3m, 0m), (w1.Incoming, w1.Transfers.Sum(t => t.Quantity), w1.Buy));   // cần 18: 15 đang về đúng kho, 3 chuyển
        Assert.Equal((0m, 19m), (w2.Incoming, w2.Transfers.Sum(t => t.Quantity)));             // đơn của kho 1 không bù cho kho 2
    }

    [Fact]
    public async Task A_receipt_without_a_chosen_warehouse_goes_to_the_order_warehouse()
    {
        var c = await SetupAsync();
        var po = new PurchaseOrder { Number = "PO-W", VendorId = c.Po.VendorId, CompanyId = 1, Status = PoStatus.Issued, DeliveryDate = Today, WarehouseId = c.Second };
        po.Lines.Add(new PurchaseOrderLine { ItemId = c.Item, Description = "x", Unit = "c", Quantity = 4, UnitPrice = 7 });
        c.Db.Add(po); await c.Db.SaveChangesAsync();
        var ctl = As(new GoodsReceiptsController(c.Db, TestDb.Settings()), c.Db, c.User);
        await ctl.Create(new EProcurement.Web.ViewModels.ReceiptFormViewModel { PurchaseOrderId = po.Id, ReceiptDate = Today, Lines = { new() { PurchaseOrderLineId = po.Lines.First().Id, QuantityAccepted = 4 } } });
        var g = await c.Db.GoodsReceipts.Include(x => x.Lines).SingleAsync(x => x.PurchaseOrderId == po.Id);
        Assert.Equal((c.Second, 7m), (g.WarehouseId!.Value, g.Lines.Single().UnitCost!.Value));
    }

    [Fact]
    public async Task Stocktake_counts_each_lot_and_the_approval_adjusts_that_lot()
    {
        var c = await SetupAsync();
        c.Db.Add(new StockMovement { CompanyId = 1, ItemId = c.Item, Type = StockMovementType.Issue, Quantity = 3, Date = Today.AddDays(-1), WarehouseId = c.Main, UserId = c.User });   // không ghi lô
        await c.Db.SaveChangesAsync();
        var lines = StocktakesController.LotLines(c.Item, 17, (await LotStock.LoadAsync(c.Db)).Where(l => l.WarehouseId == c.Main));
        Assert.Equal(new[] { "A:7", "B:10" }, lines.Select(l => $"{l.LotNo}:{l.SystemQty:0.##}"));   // phần không ghi lô đã được ước tính trừ vào lô A
        Assert.Equal(new[] { "A:7", "B:10", "-:5" }, StocktakesController.LotLines(c.Item, 22, (await LotStock.LoadAsync(c.Db)).Where(l => l.WarehouseId == c.Main)).Select(l => $"{l.LotNo ?? "-"}:{l.SystemQty:0.##}"));

        var director = new AppUser { Username = "gd", FullName = "GĐ", Role = AppRoles.Director, Department = "BGĐ", PasswordHash = "x" }; c.Db.Add(director); await c.Db.SaveChangesAsync();
        var kk = As(new StocktakesController(c.Db, TestDb.Settings()), c.Db, c.User);
        await kk.Create(c.Main, Today, null);
        var st = await c.Db.Stocktakes.Include(s => s.Lines).SingleAsync();
        var a = st.Lines.Single(l => l.LotNo == "A"); var b = st.Lines.Single(l => l.LotNo == "B");
        await As(new StocktakesController(c.Db, TestDb.Settings()), c.Db, c.User).Count(st.Id, new() { new CountInput { LineId = a.Id, Counted = 5 }, new CountInput { LineId = b.Id, Counted = 11 } }, submit: true);
        await As(new StocktakesController(c.Db, TestDb.Settings()), c.Db, director.Id, AppRoles.Director).Decide(st.Id, true, null);
        Assert.Equal(StocktakeStatus.Approved, st.Status);
        Assert.Equal("A:5 B:11", await LotsAsync(c, c.Main));
        Assert.Equal(16, await WarehouseStock.OnHandAsync(c.Db, c.Item, c.Main));
    }

    [Fact]
    public async Task A_return_with_a_lot_takes_it_out_of_that_lot_once_confirmed()
    {
        var c = await SetupAsync();
        var ctl = As(new VendorReturnsController(c.Db, TestDb.Settings()), c.Db, c.User);
        var b = LotStock.KeyOf("B", Today.AddDays(90));
        await ctl.Create(new ReturnForm { PurchaseOrderId = c.Po.Id, Reason = ReturnReason.Defective, ReturnDate = Today, Lines = { new ReturnLineInput { PurchaseOrderLineId = c.Po.Lines.First().Id, Quantity = 11, Lot = b } } });
        Assert.Contains("chỉ còn", (string)ctl.TempData["Error"]!);
        ctl = As(new VendorReturnsController(c.Db, TestDb.Settings()), c.Db, c.User);
        await ctl.Create(new ReturnForm { PurchaseOrderId = c.Po.Id, Reason = ReturnReason.Defective, ReturnDate = Today, Lines = { new ReturnLineInput { PurchaseOrderLineId = c.Po.Lines.First().Id, Quantity = 4, Lot = b } } });
        var r = await c.Db.VendorReturns.Include(x => x.Lines).SingleAsync();
        Assert.Equal("B", r.Lines.Single().LotNo);
        Assert.Equal("A:10 B:10", await LotsAsync(c, c.Main));   // chưa xác nhận: chưa trừ
        r.Status = ReturnStatus.Confirmed; r.ConfirmedAt = DateTime.Now; await c.Db.SaveChangesAsync();
        Assert.Equal("A:10 B:6", await LotsAsync(c, c.Main));
    }

    [Fact]
    public void Only_finished_months_after_the_current_lock_can_be_closed()
    {
        var today = new DateTime(2026, 12, 17);
        Assert.Null(InventoryLock.CloseProblem(new DateTime(2026, 11, 30), today, null));
        Assert.NotNull(InventoryLock.CloseProblem(new DateTime(2026, 11, 29), today, null));      // không phải cuối tháng
        Assert.NotNull(InventoryLock.CloseProblem(new DateTime(2026, 12, 31), today, null));      // tháng chưa kết thúc
        Assert.NotNull(InventoryLock.CloseProblem(new DateTime(2026, 10, 31), today, new DateTime(2026, 11, 30)));
        Assert.Equal(new DateTime(2024, 2, 29), InventoryLock.MonthEnd(new DateTime(2024, 2, 3)));
    }

    [Fact]
    public async Task Closing_freezes_values_and_blocks_documents_dated_in_the_closed_period_until_reopened()
    {
        var c = await SetupAsync();
        var end = InventoryLock.MonthEnd(Today.AddMonths(-1));
        var accountant = new AppUser { Username = "kt", FullName = "KT", Role = AppRoles.Accountant, Department = "KT", PasswordHash = "x" };
        var director = new AppUser { Username = "gd", FullName = "GĐ", Role = AppRoles.Director, Department = "BGĐ", PasswordHash = "x" };
        c.Db.AddRange(accountant, director); await c.Db.SaveChangesAsync();
        await As(new InventoryController(c.Db, TestDb.Settings()), c.Db, accountant.Id, AppRoles.Accountant).ClosePeriod(end, "tháng trước");
        var close = await c.Db.InventoryCloses.Include(x => x.Lines).SingleAsync();
        Assert.Equal((2000m, 20m), (close.TotalValue, close.Lines.Single().Qty));

        // chứng từ ngày trong kỳ đã khóa: bị chặn khi lưu
        c.Db.Add(new StockMovement { CompanyId = 1, ItemId = c.Item, Type = StockMovementType.Issue, Quantity = 1, Date = end, WarehouseId = c.Main, UserId = c.User });
        Assert.Throws<InventoryLockedException>(() => c.Db.SaveChanges());
        c.Db.ChangeTracker.Clear();
        // như khi lập trên web: chứng từ mới chưa ghi pháp nhân, hệ thống tự gán rồi mới xét khóa sổ
        c.Db.Add(new StockMovement { ItemId = c.Item, Type = StockMovementType.Issue, Quantity = 1, Date = end, WarehouseId = c.Main, UserId = c.User });
        await Assert.ThrowsAsync<InventoryLockedException>(() => c.Db.SaveChangesAsync());
        c.Db.ChangeTracker.Clear();
        var web = As(new InventoryController(c.Db, TestDb.Settings()), c.Db, c.User);
        await Assert.ThrowsAsync<InventoryLockedException>(() => web.Move(c.Item, StockMovementType.Issue, 1, end, null, "E2E"));
        c.Db.ChangeTracker.Clear();
        var g = await c.Db.GoodsReceipts.SingleAsync(); g.CancelledAt = DateTime.Now;
        await Assert.ThrowsAsync<InventoryLockedException>(() => c.Db.SaveChangesAsync());
        c.Db.ChangeTracker.Clear();
        var pol = await c.Db.ItemStockPolicies.SingleAsync(); pol.Opening = 99;
        await Assert.ThrowsAsync<InventoryLockedException>(() => c.Db.SaveChangesAsync());
        c.Db.ChangeTracker.Clear();
        // sau ngày khóa: bình thường
        c.Db.Add(new StockMovement { CompanyId = 1, ItemId = c.Item, Type = StockMovementType.Issue, Quantity = 1, Date = Today, WarehouseId = c.Main, UserId = c.User });
        await c.Db.SaveChangesAsync();

        var reopen = As(new InventoryController(c.Db, TestDb.Settings()), c.Db, director.Id, AppRoles.Director);
        await reopen.ReopenPeriod(close.Id, " ");
        Assert.NotNull(reopen.TempData["Error"]);
        await As(new InventoryController(c.Db, TestDb.Settings()), c.Db, director.Id, AppRoles.Director).ReopenPeriod(close.Id, "sửa phiếu nhận");
        c.Db.Add(new StockMovement { CompanyId = 1, ItemId = c.Item, Type = StockMovementType.Issue, Quantity = 1, Date = end, WarehouseId = c.Main, UserId = c.User });
        await c.Db.SaveChangesAsync();
        Assert.Equal(2000m, (await c.Db.InventoryCloses.SingleAsync()).TotalValue);   // số đã chốt vẫn giữ để đối chiếu
    }

    [Fact]
    public async Task A_later_price_change_on_the_order_does_not_change_the_cost_of_goods_already_received()
    {
        var c = await SetupAsync();
        var before = (await StockValuation.LoadAsync(c.Db)).TotalValue;
        c.Po.Lines.First().UnitPrice = 999; await c.Db.SaveChangesAsync();
        Assert.Equal(before, (await StockValuation.LoadAsync(c.Db)).TotalValue);
        Assert.Equal(2000, before);
    }

    [Fact]
    public void Reports_are_translated_when_English_is_chosen_but_names_stay_as_they_are()
    {
        var r = new ReportResult { Title = "Xuất kho & tiêu hao theo phòng ban", Kpis = { new("Lượt xuất", "3") } };
        r.Tables.Add(new ReportTable { Title = "Tiêu hao theo phòng ban", Columns = { new("Phòng ban"), new("Giá trị", ColumnKind.Money) }, Rows = { new object?[] { "Công ty TNHH Minh An", 10m } }, Totals = new object?[] { "Tổng", 10m } });
        var old = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("en");
            ReportI18n.Localize(r);
        }
        finally { CultureInfo.CurrentUICulture = old; }
        Assert.Equal("Stock issues & consumption by department", r.Title);
        Assert.Equal(("Issues", "Consumption by department", "Department"), (r.Kpis[0].Label, r.Tables[0].Title, r.Tables[0].Columns[0].Title));
        Assert.Equal(("Công ty TNHH Minh An", "Total"), ((string)r.Tables[0].Rows[0][0]!, (string)r.Tables[0].Totals![0]!));
    }
}

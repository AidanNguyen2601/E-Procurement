using System.Security.Claims;
using EProcurement.Web.Controllers;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Tests;

/// <summary>Xuất / chuyển kho có ghi lô; điểm đặt hàng lại theo từng kho</summary>
public class LotAndLevelTests
{
    private class NoTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private static T As<T>(T c, EProcDbContext db, int user) where T : Controller
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, user.ToString()), new Claim(ClaimTypes.Role, AppRoles.Buyer) }, "t")) };
        http.RequestServices = TestServices.Create(db);
        c.ControllerContext = new ControllerContext { HttpContext = http }; c.TempData = new TempDataDictionary(http, new NoTempData());
        return c;
    }

    private record Ctx(EProcDbContext Db, int User, int Item, int Main, int Second)
    {
        public InventoryController Inv() => As(new InventoryController(Db, TestDb.Settings()), Db, User);
        public WarehousesController Wh() => As(new WarehousesController(Db, TestDb.Settings()), Db, User);
        public async Task<string> LotsAsync(int wh) => string.Join(" ", (await LotStock.LoadAsync(Db)).Where(l => l.WarehouseId == wh).Select(l => $"{l.LotNo}:{l.Qty:0.##}"));
    }

    private static readonly DateTime Today = DateTime.Today;

    /// <summary>Kho chính nhận ba lô: OLD (đã hết hạn) 5, A (hạn 10 ngày) 10, B (hạn 90 ngày) 10</summary>
    private static async Task<Ctx> SetupAsync()
    {
        var db = TestDb.Create();
        var (user, vendor, _, _, item, _) = TestDb.Seed(db);
        var main = await WarehouseStock.EnsureDefaultAsync(db, 1);
        var second = new Warehouse { CompanyId = 1, Code = "K2", Name = "Kho 2", IsActive = true };
        var po = new PurchaseOrder { Number = "PO-L", VendorId = vendor.Id, CompanyId = 1, Status = PoStatus.Received, DeliveryDate = Today };
        po.Lines.Add(new PurchaseOrderLine { ItemId = item.Id, Description = "x", Unit = "c", Quantity = 25, ReceivedQuantity = 25, UnitPrice = 1 });
        db.AddRange(second, po, new ItemStockPolicy { CompanyId = 1, ItemId = item.Id, TrackFrom = Today.AddDays(-60), IsActive = true });
        await db.SaveChangesAsync();
        var g = new GoodsReceipt { Number = "GRN-L", CompanyId = 1, PurchaseOrderId = po.Id, ReceivedById = user.Id, ReceiptDate = Today.AddDays(-40) };
        foreach (var (lot, days, q) in new[] { ("OLD", -1, 5m), ("A", 10, 10m), ("B", 90, 10m) })
            g.Lines.Add(new GoodsReceiptLine { PurchaseOrderLineId = po.Lines.First().Id, QuantityAccepted = q, LotNo = lot, ExpiryDate = Today.AddDays(days) });
        db.Add(g); await db.SaveChangesAsync();
        return new Ctx(db, user.Id, item.Id, main.Id, second.Id);
    }

    [Fact]
    public async Task Automatic_issue_skips_expired_lots_splits_across_lots_and_records_them()
    {
        var c = await SetupAsync();
        var inv = c.Inv(); await inv.Move(c.Item, StockMovementType.Issue, 12, null, "P1", null);
        Assert.Null(inv.TempData["Error"]);
        Assert.Equal(new[] { "A:10", "B:2" }, (await c.Db.StockMovements.OrderBy(m => m.Id).ToListAsync()).Select(m => $"{m.LotNo}:{m.Quantity:0.##}"));
        Assert.Equal("OLD:5 B:8", await c.LotsAsync(c.Main));

        inv = c.Inv(); await inv.Move(c.Item, StockMovementType.Issue, 9, null, "P1", null);   // tồn 13 nhưng 5 đã hết hạn
        Assert.Contains("hết hạn", (string)inv.TempData["Error"]!);
        inv = c.Inv(); await inv.Move(c.Item, StockMovementType.Issue, 5, null, "Hủy hàng", null, lot: LotStock.KeyOf("OLD", Today.AddDays(-1)));
        Assert.Null(inv.TempData["Error"]);
        Assert.Equal("B:8", await c.LotsAsync(c.Main));
    }

    [Fact]
    public async Task A_chosen_lot_is_reduced_exactly_and_cannot_be_overdrawn()
    {
        var c = await SetupAsync();
        var b = LotStock.KeyOf("B", Today.AddDays(90));
        var inv = c.Inv(); await inv.Move(c.Item, StockMovementType.Issue, 11, null, null, null, lot: b);
        Assert.Contains("chỉ còn", (string)inv.TempData["Error"]!);
        await c.Inv().Move(c.Item, StockMovementType.Issue, 4, null, null, null, lot: b);
        Assert.Equal("OLD:5 A:10 B:6", await c.LotsAsync(c.Main));   // trước đây bị ước tính trừ vào OLD
        await c.Inv().Move(c.Item, StockMovementType.Issue, 3, null, null, null, lot: LotStock.None);   // không ghi lô: ước tính trừ lô hết hạn trước
        Assert.Equal("OLD:2 A:10 B:6", await c.LotsAsync(c.Main));
    }

    [Fact]
    public async Task A_transfer_carries_lot_and_expiry_to_the_other_warehouse()
    {
        var c = await SetupAsync();
        await c.Wh().CreateTransfer(new TransferForm { FromWarehouseId = c.Main, ToWarehouseId = c.Second, Date = Today, Lines = { new TransferLineInput { ItemId = c.Item, Quantity = 8 } } });
        Assert.Equal("A:7 B:10", await c.LotsAsync(c.Main));
        Assert.Equal("OLD:5 A:3", await c.LotsAsync(c.Second));
        var inv = c.Inv(); await inv.Move(c.Item, StockMovementType.Issue, 3, null, null, null, warehouseId: c.Second);
        Assert.Null(inv.TempData["Error"]);
        Assert.Equal("OLD:5", await c.LotsAsync(c.Second));
    }

    [Fact]
    public void Plan_moves_surplus_first_then_counts_incoming_then_buys()
    {
        var plan = WarehouseReorders.Plan(1, new[] { new WarehouseLevel(1, 30, 10, 20), new WarehouseLevel(2, 2, 10, 25), new WarehouseLevel(3, 0, 5, 10), new WarehouseLevel(4, 4, 0, 0) }, onOrder: 6);
        // kho 3 thiếu nặng nhất (0/5) được xét trước; kho 1 giữ lại 20 nên dư 10; kho 4 không đặt mức nên dư 4
        Assert.Equal(new[] { 3, 2 }, plan.Select(p => p.WarehouseId));
        Assert.Equal((10m, 0m, 0m), (plan[0].Transfers.Sum(t => t.Quantity), plan[0].Incoming, plan[0].Buy));
        Assert.Equal((4m, 6m, 13m), (plan[1].Transfers.Sum(t => t.Quantity), plan[1].Incoming, plan[1].Buy));   // cần 23 = 4 + 6 + 13
        Assert.Empty(WarehouseReorders.Plan(1, new[] { new WarehouseLevel(1, 11, 10, 20) }, 0));
        Assert.Equal(20, WarehouseReorders.TargetOf(10, null)); Assert.Equal(15, WarehouseReorders.TargetOf(10, 15));
    }

    [Fact]
    public async Task A_branch_below_its_own_point_is_reported_and_the_rest_becomes_a_draft_request()
    {
        var c = await SetupAsync();
        Assert.Empty(await WarehouseReorders.LoadAsync(c.Db));
        var bad = c.Inv(); await bad.SaveLevels(c.Item, new() { new WarehouseLevelInput { WarehouseId = c.Second, ReorderPoint = 10, TargetQty = 10 } });
        Assert.NotNull(bad.TempData["Error"]);
        await c.Inv().SaveLevels(c.Item, new() { new WarehouseLevelInput { WarehouseId = c.Second, ReorderPoint = 20, TargetQty = 40 }, new WarehouseLevelInput { WarehouseId = c.Main } });
        var s = Assert.Single(await WarehouseReorders.LoadAsync(c.Db));
        Assert.Equal((c.Second, 25m, 15m), (s.WarehouseId, s.Transfers.Single().Quantity, s.Buy));
        await c.Inv().CreateShortageRequest(new() { c.Item });
        Assert.Equal(15, (await c.Db.PurchaseRequests.Include(p => p.Lines).SingleAsync()).Lines.Single().Quantity);
        await c.Inv().SaveLevels(c.Item, new() { new WarehouseLevelInput { WarehouseId = c.Second, ReorderPoint = 0 } });
        Assert.Empty(c.Db.WarehouseStockLevels);
    }
}

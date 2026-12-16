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

/// <summary>Kho nhiều điểm: tồn theo kho, chuyển kho, kiểm kê có duyệt</summary>
public class WarehouseTests
{
    private static readonly DateTime Jan1 = new(2026, 1, 1);

    [Fact]
    public void Stock_per_warehouse_adds_up_to_the_company_wide_stock()
    {
        var pol = new ItemStockPolicy { CompanyId = 1, ItemId = 5, Opening = 100, TrackFrom = Jan1 };
        var defaults = new Dictionary<int, int> { [1] = 10 };
        var receipts = new[] { new StockFlow(5, 1, null, Jan1.AddDays(4), 50), new StockFlow(5, 1, 20, Jan1.AddDays(5), 30), new StockFlow(5, 1, 20, Jan1.AddDays(-1), 99) };   // dòng cuối trước ngày theo dõi
        var returns = new[] { new StockFlow(5, 1, 20, Jan1.AddDays(9), 5) };
        var moves = new[]
        {
            new StockMovement { CompanyId = 1, ItemId = 5, Type = StockMovementType.Issue, Quantity = 10, Date = Jan1.AddDays(6) },
            new StockMovement { CompanyId = 1, ItemId = 5, Type = StockMovementType.Adjust, Quantity = -2, WarehouseId = 20, Date = Jan1.AddDays(7) },
            new StockMovement { CompanyId = 1, ItemId = 5, Type = StockMovementType.TransferOut, Quantity = 15, WarehouseId = 10, Date = Jan1.AddDays(8) },
            new StockMovement { CompanyId = 1, ItemId = 5, Type = StockMovementType.TransferIn, Quantity = 15, WarehouseId = 20, Date = Jan1.AddDays(8) }
        };
        var q = WarehouseStock.Compute(new[] { pol }, defaults, receipts, returns, moves);
        Assert.Equal(125, q[(5, 10)]);   // 100 + 50 − 10 − 15
        Assert.Equal(38, q[(5, 20)]);    // 30 − 5 − 2 + 15
        var received = receipts.Where(r => r.Date >= Jan1).Sum(r => r.Qty) - returns.Sum(r => r.Qty);
        Assert.Equal(Stock.OnHand(pol, received, moves), q.Values.Sum());   // khớp công thức tồn toàn công ty

    }

    [Fact]
    public void Another_companys_default_and_untracked_items_never_leak_in()
    {
        var p1 = new ItemStockPolicy { CompanyId = 1, ItemId = 5, Opening = 10, TrackFrom = Jan1 }; var p2 = new ItemStockPolicy { CompanyId = 2, ItemId = 5, Opening = 7, TrackFrom = Jan1 };
        var q = WarehouseStock.Compute(new[] { p1, p2 }, new Dictionary<int, int> { [1] = 10, [2] = 30 },
            new[] { new StockFlow(5, 2, null, Jan1, 3), new StockFlow(9, 1, null, Jan1, 50) }, Array.Empty<StockFlow>(), Array.Empty<StockMovement>());
        Assert.Equal(10, q[(5, 10)]); Assert.Equal(10, q[(5, 30)]);   // 7 + 3
        Assert.DoesNotContain(q.Keys, k => k.Item == 9);
    }

    [Fact]
    public void Variances_ignore_uncounted_and_matching_lines_and_find_negative_results()
    {
        var lines = new[]
        {
            new StocktakeLine { ItemId = 1, SystemQty = 10, CountedQty = 8 }, new StocktakeLine { ItemId = 2, SystemQty = 5, CountedQty = 5 },
            new StocktakeLine { ItemId = 3, SystemQty = 4, CountedQty = null }, new StocktakeLine { ItemId = 4, SystemQty = 0, CountedQty = 3 }
        };
        Assert.Equal(new[] { -2m, 3m }, WarehouseStock.Variances(lines).Select(v => v.Diff));
        Assert.Equal(new[] { 1 }, WarehouseStock.WouldGoNegative(lines, item => item == 1 ? 1 : 100).Select(l => l.ItemId));   // đã xuất bớt sau khi chụp: trừ thêm 2 sẽ âm
        Assert.Empty(WarehouseStock.WouldGoNegative(lines, _ => 10));
    }

    // ----- luồng qua controller -----
    private class NoTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private static T As<T>(T c, EProcDbContext db, int user, string role) where T : Controller
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, user.ToString()), new Claim(ClaimTypes.Role, role) }, "t")) };
        http.RequestServices = TestServices.Create(db);
        c.ControllerContext = new ControllerContext { HttpContext = http }; c.TempData = new TempDataDictionary(http, new NoTempData());
        return c;
    }

    private record Ctx(EProcDbContext Db, int Buyer, int Director, int Pen, int Ink, int Wh1)
    {
        public WarehousesController Wh(string role = AppRoles.Buyer) => As(new WarehousesController(Db, TestDb.Settings()), Db, role == AppRoles.Buyer ? Buyer : Director, role);
        public StocktakesController Kk(string role = AppRoles.Buyer) => As(new StocktakesController(Db, TestDb.Settings()), Db, role == AppRoles.Buyer ? Buyer : Director, role);
        public async Task<decimal> QtyAsync(int item, int wh) => (await WarehouseStock.LoadAsync(Db)).GetValueOrDefault((item, wh));
    }

    /// <summary>Hai mặt hàng đang theo dõi (bút: tồn đầu 100; mực: tồn đầu 0) trong kho mặc định; kho thứ hai trống</summary>
    private static async Task<(Ctx C, int Second)> SetupAsync()
    {
        var db = TestDb.Create();
        var (buyer, _, _, _, pen, ink) = TestDb.Seed(db);
        var dir = new AppUser { Username = "dir", FullName = "GĐ", Role = AppRoles.Director, Department = "BGĐ", PasswordHash = "x" };
        db.Users.Add(dir);
        db.ItemStockPolicies.AddRange(new ItemStockPolicy { CompanyId = 1, ItemId = pen.Id, Opening = 100, TrackFrom = Jan1, IsActive = true }, new ItemStockPolicy { CompanyId = 1, ItemId = ink.Id, Opening = 0, TrackFrom = Jan1, IsActive = true });
        await db.SaveChangesAsync();
        var def = await WarehouseStock.EnsureDefaultAsync(db, 1);
        var second = new Warehouse { CompanyId = 1, Code = "HN", Name = "Kho Hà Nội" }; db.Warehouses.Add(second); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        return (new Ctx(db, buyer.Id, dir.Id, pen.Id, ink.Id, def.Id), second.Id);
    }

    [Fact]
    public async Task Default_warehouse_is_created_once_and_holds_the_opening_stock()
    {
        var (c, _) = await SetupAsync();
        Assert.Equal(1, await c.Db.Warehouses.CountAsync(w => w.IsDefault));
        Assert.Equal((await WarehouseStock.EnsureDefaultAsync(c.Db, 1)).Id, c.Wh1);
        Assert.Equal(100, await c.QtyAsync(c.Pen, c.Wh1));
    }

    [Fact]
    public async Task Transfer_moves_stock_between_warehouses_and_keeps_the_company_total()
    {
        var (c, wh2) = await SetupAsync();
        var form = new TransferForm { FromWarehouseId = c.Wh1, ToWarehouseId = wh2, Date = DateTime.Today, Lines = { new() { ItemId = c.Pen, Quantity = 30 }, new() { ItemId = c.Pen, Quantity = 5 } } };   // hai dòng cùng hàng được gộp
        Assert.IsType<RedirectToActionResult>(await c.Wh().CreateTransfer(form));
        Assert.Equal((65, 35), (await c.QtyAsync(c.Pen, c.Wh1), await c.QtyAsync(c.Pen, wh2)));
        Assert.Equal(100, (await Stock.LoadAsync(c.Db, DateTime.Today)).Single(r => r.Item.Id == c.Pen).OnHand);
        var t = await c.Db.StockTransfers.Include(x => x.Lines).SingleAsync();
        Assert.Equal((35m, 2), (t.Lines.Single().Quantity, await c.Db.StockMovements.CountAsync(m => m.TransferId == t.Id)));
    }

    [Fact]
    public async Task Transfer_validates_warehouses_quantities_and_available_stock()
    {
        var (c, wh2) = await SetupAsync();
        async Task<bool> Fails(TransferForm f) { var r = await c.Wh().CreateTransfer(f); return r is ViewResult && c.Db.StockTransfers.Count() == 0; }
        Assert.True(await Fails(new TransferForm { FromWarehouseId = c.Wh1, ToWarehouseId = c.Wh1, Lines = { new() { ItemId = c.Pen, Quantity = 1 } } }));            // cùng kho
        Assert.True(await Fails(new TransferForm { FromWarehouseId = c.Wh1, ToWarehouseId = wh2, Lines = { new() { ItemId = c.Pen, Quantity = 101 } } }));            // vượt tồn
        Assert.True(await Fails(new TransferForm { FromWarehouseId = c.Wh1, ToWarehouseId = wh2, Lines = { new() { ItemId = c.Pen, Quantity = -1 } } }));
        Assert.True(await Fails(new TransferForm { FromWarehouseId = c.Wh1, ToWarehouseId = wh2, Lines = { new() { ItemId = c.Pen, Quantity = 1.234m } } }));
        Assert.True(await Fails(new TransferForm { FromWarehouseId = c.Wh1, ToWarehouseId = wh2, Lines = { new() { ItemId = 9999, Quantity = 1 } } }));                 // chưa theo dõi tồn
        Assert.True(await Fails(new TransferForm { FromWarehouseId = c.Wh1, ToWarehouseId = wh2, Date = DateTime.Today.AddDays(1), Lines = { new() { ItemId = c.Pen, Quantity = 1 } } }));
        Assert.True(await Fails(new TransferForm { FromWarehouseId = c.Wh1, ToWarehouseId = wh2 }));
        c.Db.Warehouses.Single(w => w.Id == wh2).IsActive = false; await c.Db.SaveChangesAsync();
        Assert.True(await Fails(new TransferForm { FromWarehouseId = c.Wh1, ToWarehouseId = wh2, Lines = { new() { ItemId = c.Pen, Quantity = 1 } } }));            // kho ngừng dùng
    }

    [Fact]
    public async Task A_warehouse_with_stock_cannot_be_deactivated_and_the_default_cannot_either()
    {
        var (c, wh2) = await SetupAsync();
        await c.Wh().CreateTransfer(new TransferForm { FromWarehouseId = c.Wh1, ToWarehouseId = wh2, Lines = { new() { ItemId = c.Pen, Quantity = 10 } } });
        await c.Wh().Toggle(wh2); Assert.True((await c.Db.Warehouses.AsNoTracking().SingleAsync(w => w.Id == wh2)).IsActive);   // còn hàng
        await c.Wh().Toggle(c.Wh1); Assert.True((await c.Db.Warehouses.AsNoTracking().SingleAsync(w => w.Id == c.Wh1)).IsActive); // kho mặc định
        await c.Wh().CreateTransfer(new TransferForm { FromWarehouseId = wh2, ToWarehouseId = c.Wh1, Lines = { new() { ItemId = c.Pen, Quantity = 10 } } });
        await c.Wh().Toggle(wh2); Assert.False((await c.Db.Warehouses.AsNoTracking().SingleAsync(w => w.Id == wh2)).IsActive);
        Assert.IsType<ViewResult>(await c.Wh().Create(new Warehouse { Code = "hn", Name = "Trùng mã" }));      // mã kho không phân biệt hoa thường
        Assert.IsType<ViewResult>(await c.Wh().Create(new Warehouse { Code = "K 1", Name = "Mã có khoảng trắng" }));
        Assert.IsType<RedirectToActionResult>(await c.Wh().Create(new Warehouse { Code = "hcm", Name = "Kho HCM" }));
        Assert.Equal("HCM", (await c.Db.Warehouses.AsNoTracking().OrderBy(w => w.Id).LastAsync()).Code);
    }

    [Fact]
    public async Task Changing_the_default_warehouse_keeps_every_warehouses_stock_unchanged()
    {
        var (c, wh2) = await SetupAsync();
        await c.Wh().CreateTransfer(new TransferForm { FromWarehouseId = c.Wh1, ToWarehouseId = wh2, Lines = { new() { ItemId = c.Pen, Quantity = 40 } } });
        var before = (await c.QtyAsync(c.Pen, c.Wh1), await c.QtyAsync(c.Pen, wh2));
        await c.Wh().SetDefault(wh2); c.Db.ChangeTracker.Clear();
        Assert.True((await c.Db.Warehouses.SingleAsync(w => w.Id == wh2)).IsDefault);
        Assert.Equal(1, await c.Db.Warehouses.CountAsync(w => w.IsDefault));
        // tồn đầu kỳ và các dòng chưa ghi kho ở lại kho mặc định cũ: tồn từng kho không đổi
        Assert.Equal(before, (await c.QtyAsync(c.Pen, c.Wh1), await c.QtyAsync(c.Pen, wh2)));
        Assert.Equal(c.Wh1, (await c.Db.ItemStockPolicies.AsNoTracking().FirstAsync(p => p.ItemId == c.Pen)).OpeningWarehouseId);
    }

    [Fact]
    public async Task Stocktake_snapshot_count_director_approval_posts_adjustments_to_that_warehouse()
    {
        var (c, wh2) = await SetupAsync();
        Assert.IsType<RedirectToActionResult>(await c.Kk().Create(c.Wh1, DateTime.Today, "Cuối quý"));
        var s = await c.Db.Stocktakes.Include(x => x.Lines).SingleAsync();
        Assert.Equal((StocktakeStatus.Counting, 1, 100m), (s.Status, s.Lines.Count, s.Lines.Single().SystemQty));       // mực tồn 0 nên không có trong danh sách
        Assert.IsType<RedirectToActionResult>(await c.Kk().Create(c.Wh1, DateTime.Today, null));                       // đang kiểm: không mở đợt thứ hai
        Assert.Equal(1, await c.Db.Stocktakes.CountAsync());

        var line = s.Lines.Single();
        await c.Kk().Count(s.Id, new() { new CountInput { LineId = line.Id, Counted = 94, Note = "vỡ 6 hộp" } }, submit: false);
        Assert.Equal(StocktakeStatus.Counting, (await c.Db.Stocktakes.AsNoTracking().SingleAsync()).Status);
        Assert.Empty(c.Db.StockMovements.Where(m => m.StocktakeId != null));

        await c.Kk().Count(s.Id, new() { new CountInput { LineId = line.Id, Counted = 94, Note = "vỡ 6 hộp" } }, submit: true);
        Assert.Equal(StocktakeStatus.PendingApproval, (await c.Db.Stocktakes.AsNoTracking().SingleAsync()).Status);
        Assert.Equal(100, await c.QtyAsync(c.Pen, c.Wh1));                                                             // chưa duyệt: chưa điều chỉnh


        await c.Kk(AppRoles.Director).Decide(s.Id, true, "Đồng ý");
        var done = await c.Db.Stocktakes.AsNoTracking().SingleAsync();
        Assert.Equal((StocktakeStatus.Approved, c.Director), (done.Status, done.DecidedById));
        var adj = await c.Db.StockMovements.AsNoTracking().SingleAsync(m => m.StocktakeId == s.Id);
        Assert.Equal((StockMovementType.Adjust, -6m, c.Wh1), (adj.Type, adj.Quantity, adj.WarehouseId));
        Assert.Contains("vỡ 6 hộp", adj.Note);
        Assert.Equal(94, await c.QtyAsync(c.Pen, c.Wh1));
        Assert.Equal(94, (await Stock.LoadAsync(c.Db, DateTime.Today)).Single(r => r.Item.Id == c.Pen).OnHand);
        Assert.IsType<BadRequestResult>(await c.Kk(AppRoles.Director).Decide(s.Id, true, null));                      // duyệt hai lần: không điều chỉnh lần nữa
        Assert.Equal(1, await c.Db.StockMovements.CountAsync(m => m.StocktakeId == s.Id));
    }

    [Fact]
    public async Task Counting_equal_to_the_system_stock_completes_without_approval_or_adjustment()
    {
        var (c, _) = await SetupAsync();
        await c.Kk().Create(c.Wh1, DateTime.Today, null);
        var s = await c.Db.Stocktakes.Include(x => x.Lines).SingleAsync();
        await c.Kk().Count(s.Id, new() { new CountInput { LineId = s.Lines.Single().Id, Counted = 100 } }, submit: true);
        var done = await c.Db.Stocktakes.AsNoTracking().SingleAsync();
        Assert.Equal(StocktakeStatus.Approved, done.Status);
        Assert.Empty(c.Db.StockMovements.Where(m => m.StocktakeId != null));
        // chưa đếm gì thì không gửi được
        await c.Kk().Create(c.Wh1, DateTime.Today, null);
        var s2 = await c.Db.Stocktakes.Include(x => x.Lines).OrderBy(x => x.Id).LastAsync();
        await c.Kk().Count(s2.Id, new(), submit: true);
        Assert.Equal(StocktakeStatus.Counting, (await c.Db.Stocktakes.AsNoTracking().OrderBy(x => x.Id).LastAsync()).Status);
    }

    [Fact]
    public async Task Director_can_send_back_for_recount_and_negative_results_are_blocked()
    {
        var (c, _) = await SetupAsync();
        await c.Kk().Create(c.Wh1, DateTime.Today, null);
        var s = await c.Db.Stocktakes.Include(x => x.Lines).SingleAsync();
        await c.Kk().Count(s.Id, new() { new CountInput { LineId = s.Lines.Single().Id, Counted = 0 } }, submit: true);    // đếm 0: điều chỉnh −100
        await c.Kk(AppRoles.Director).Decide(s.Id, false, null);
        Assert.Equal(StocktakeStatus.PendingApproval, (await c.Db.Stocktakes.AsNoTracking().SingleAsync()).Status);          // trả lại bắt buộc có lý do
        await c.Kk(AppRoles.Director).Decide(s.Id, false, "Đếm lại kệ B");
        Assert.Equal(StocktakeStatus.Counting, (await c.Db.Stocktakes.AsNoTracking().SingleAsync()).Status);
        await c.Kk().Count(s.Id, new() { new CountInput { LineId = s.Lines.Single().Id, Counted = 0 } }, submit: true);
        // sau khi chụp số liệu, kho đã xuất bớt 30: trừ thêm 100 sẽ âm

        c.Db.StockMovements.Add(new StockMovement { CompanyId = 1, ItemId = c.Pen, Type = StockMovementType.Issue, Quantity = 30, WarehouseId = c.Wh1, Date = DateTime.Today }); await c.Db.SaveChangesAsync();
        await c.Kk(AppRoles.Director).Decide(s.Id, true, null);
        Assert.Equal(StocktakeStatus.PendingApproval, (await c.Db.Stocktakes.AsNoTracking().SingleAsync()).Status);
        Assert.Equal(70, await c.QtyAsync(c.Pen, c.Wh1));
    }

    [Fact]
    public async Task Items_found_outside_the_book_can_be_added_and_zero_stock_items_listed_on_request()
    {
        var (c, _) = await SetupAsync();
        await c.Kk().Create(c.Wh1, DateTime.Today, null, includeZero: true);
        var s = await c.Db.Stocktakes.Include(x => x.Lines).SingleAsync();
        Assert.Equal(2, s.Lines.Count);
        await c.Kk().Count(s.Id, new() { new CountInput { LineId = s.Lines.First(l => l.ItemId == c.Ink).Id, Counted = 12 } }, submit: true);
        await c.Kk(AppRoles.Director).Decide(s.Id, true, null);
        Assert.Equal(12, await c.QtyAsync(c.Ink, c.Wh1));
        Assert.Equal(100, await c.QtyAsync(c.Pen, c.Wh1));      // hàng chưa đếm không bị điều chỉnh
    }
}

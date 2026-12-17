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

/// <summary>Yêu cầu cấp phát từ kho và tồn theo lô / hạn dùng</summary>
public class StockRequestTests
{
    private class NoTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private static StockRequestsController As(EProcDbContext db, AppUser u)
    {
        var c = new StockRequestsController(db, TestDb.Settings());
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, u.Id.ToString()), new Claim(ClaimTypes.Role, u.Role), new Claim(ClaimsExtensions.DepartmentClaim, u.Department) }, "t")) };
        http.RequestServices = TestServices.Create(db);
        c.ControllerContext = new ControllerContext { HttpContext = http }; c.TempData = new TempDataDictionary(http, new NoTempData());
        return c;
    }

    private static AppUser User(EProcDbContext db, string name, string role, string dept)
    {
        var u = new AppUser { Username = name, FullName = name, Role = role, Department = dept, PasswordHash = "x" };
        db.Add(u); db.SaveChanges(); return u;
    }

    [Fact]
    public async Task Request_goes_through_the_department_head_then_issue_posts_stock_out_of_the_right_warehouse()
    {
        var db = TestDb.Create();
        var (buyer, _, _, _, item, _) = TestDb.Seed(db);
        var wh = await WarehouseStock.EnsureDefaultAsync(db, 1);
        db.Add(new ItemStockPolicy { CompanyId = 1, ItemId = item.Id, Opening = 5, TrackFrom = DateTime.Today.AddDays(-10), IsActive = true }); db.SaveChanges();
        var staff = User(db, "nv", AppRoles.Requester, "Phòng Kỹ thuật");
        var head = User(db, "tp", AppRoles.Approver, "Phòng Kỹ thuật");
        var otherHead = User(db, "tp2", AppRoles.Approver, "Phòng Kế toán");

        var create = As(db, staff);
        await create.Create(new StockRequestForm { WarehouseId = wh.Id, NeededDate = DateTime.Today, Lines = { new StockRequestLineInput { ItemId = item.Id, Quantity = 8 } } });
        var r = await db.StockRequests.Include(x => x.Lines).SingleAsync();
        Assert.Equal((StockRequestStatus.Pending, "Phòng Kỹ thuật"), (r.Status, r.Department));

        Assert.IsType<NotFoundResult>(await As(db, otherHead).Decide(r.Id, true, null));   // trưởng phòng khác: không thấy phiếu
        Assert.IsType<ForbidResult>(await As(db, staff).Decide(r.Id, true, null));       // tự duyệt
        await As(db, head).Decide(r.Id, true, "ok");
        Assert.Equal(StockRequestStatus.Approved, r.Status);

        var issue = As(db, buyer);
        await issue.Issue(r.Id, new() { new IssueInput { LineId = r.Lines.First().Id, Quantity = 8 } }, null);
        Assert.Contains("kho chỉ còn", (string)issue.TempData["Error"]!);   // tồn 5
        issue = As(db, buyer);
        await issue.Issue(r.Id, new() { new IssueInput { LineId = r.Lines.First().Id, Quantity = 5 } }, null);
        Assert.Null(issue.TempData["Error"]);
        Assert.Equal((StockRequestStatus.Issued, 5m), (r.Status, r.Lines.First().IssuedQty!.Value));
        var m = await db.StockMovements.SingleAsync();
        Assert.Equal((StockMovementType.Issue, 5m, wh.Id, "Phòng Kỹ thuật", r.Id), (m.Type, m.Quantity, m.WarehouseId!.Value, m.Department, m.StockRequestId!.Value));
        Assert.Equal(0, await WarehouseStock.OnHandAsync(db, item.Id, wh.Id));
    }

    [Fact]
    public async Task Only_tracked_items_can_be_requested_and_a_staff_member_sees_only_their_own_requests()
    {
        var db = TestDb.Create();
        var (_, _, _, _, item, paper) = TestDb.Seed(db);
        var wh = await WarehouseStock.EnsureDefaultAsync(db, 1);
        db.Add(new ItemStockPolicy { CompanyId = 1, ItemId = item.Id, TrackFrom = DateTime.Today, IsActive = true }); db.SaveChanges();
        var a = User(db, "a", AppRoles.Requester, "P1"); var b = User(db, "b", AppRoles.Requester, "P1");
        var c = As(db, a);
        var res = await c.Create(new StockRequestForm { WarehouseId = wh.Id, Lines = { new StockRequestLineInput { ItemId = paper.Id, Quantity = 1 } } });
        Assert.IsType<ViewResult>(res); Assert.Empty(db.StockRequests);
        await As(db, a).Create(new StockRequestForm { WarehouseId = wh.Id, Lines = { new StockRequestLineInput { ItemId = item.Id, Quantity = 1 } } });
        var id = db.StockRequests.Single().Id;
        Assert.IsType<NotFoundResult>(await As(db, b).Details(id));
    }

    [Fact]
    public void Issue_errors_cover_over_request_over_stock_and_nothing_issued()
    {
        Assert.Contains("số xuất phải", StockRequestRules.IssueErrors(new[] { ("A", 2m, 3m, 10m) }).Single());
        Assert.Contains("kho chỉ còn", StockRequestRules.IssueErrors(new[] { ("A", 5m, 4m, 3m) }).Single());
        Assert.Contains("ít nhất một dòng", StockRequestRules.IssueErrors(new[] { ("A", 5m, 0m, 3m) }).Single());
        Assert.Empty(StockRequestRules.IssueErrors(new[] { ("A", 5m, 0m, 3m), ("B", 2m, 2m, 2m) }));
    }

    [Fact]
    public void Remaining_lots_follow_first_expired_first_out()
    {
        var d = new DateTime(2027, 1, 1);
        var lots = new[] { new LotIn("L1", d, 10, d.AddMonths(-6), "GRN-1"), new LotIn("L2", d.AddMonths(3), 10, d.AddMonths(-5), "GRN-2"), new LotIn("L3", d.AddMonths(6), 10, d.AddMonths(-4), "GRN-3") };
        var left = LotStock.Remaining(14, lots, 0);   // đã xuất 16: hết L1, L2 còn 4
        Assert.Equal(new[] { ("L2", 4m), ("L3", 10m) }, left.Select(x => (x.Lot.LotNo!, x.Left)));
        Assert.Equal(new[] { ("L3", 3m) }, LotStock.Remaining(8, lots, 5).Select(x => (x.Lot.LotNo!, x.Left)));   // 5 cái không hạn dùng xuất sau cùng
        Assert.Empty(LotStock.Remaining(0, lots, 0));
    }

    [Fact]
    public async Task Lots_are_estimated_per_warehouse_from_receipts()
    {
        var db = TestDb.Create();
        var (user, vendor, _, _, item, _) = TestDb.Seed(db);
        var wh = await WarehouseStock.EnsureDefaultAsync(db, 1);
        var po = new PurchaseOrder { Number = "PO-L", VendorId = vendor.Id, CompanyId = 1, Status = PoStatus.Received, DeliveryDate = DateTime.Today };
        po.Lines.Add(new PurchaseOrderLine { ItemId = item.Id, Description = "x", Unit = "c", Quantity = 20, ReceivedQuantity = 20, UnitPrice = 1 });
        db.AddRange(po, new ItemStockPolicy { CompanyId = 1, ItemId = item.Id, TrackFrom = DateTime.Today.AddDays(-30), IsActive = true }); db.SaveChanges();
        var g = new GoodsReceipt { Number = "GRN-L", CompanyId = 1, PurchaseOrderId = po.Id, ReceivedById = user.Id, ReceiptDate = DateTime.Today.AddDays(-2) };
        g.Lines.Add(new GoodsReceiptLine { PurchaseOrderLineId = po.Lines.First().Id, QuantityAccepted = 12, LotNo = "A", ExpiryDate = DateTime.Today.AddDays(10) });
        g.Lines.Add(new GoodsReceiptLine { PurchaseOrderLineId = po.Lines.First().Id, QuantityAccepted = 8, LotNo = "B", ExpiryDate = DateTime.Today.AddDays(90) });
        db.AddRange(g, new StockMovement { CompanyId = 1, ItemId = item.Id, Type = StockMovementType.Issue, Quantity = 5, Date = DateTime.Today, UserId = user.Id }); db.SaveChanges();
        var lots = await LotStock.LoadAsync(db);
        Assert.Equal(new[] { ("A", 7m), ("B", 8m) }, lots.Select(l => (l.LotNo!, l.Qty)));
        Assert.Equal("A", LotStock.First(lots, item.Id, wh.Id)!.LotNo);
    }
}

using System.Security.Claims;
using System.Text.Json;
using EProcurement.Web.Controllers;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Infrastructure.Reporting;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Tests;

/// <summary>Phân công người mua, tải việc, thời gian chu kỳ mua sắm, thời gian giao thực tế</summary>
public class BuyerCycleTests
{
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

    [Fact]
    public void Default_buyer_is_inherited_from_parent_categories_and_taken_from_the_largest_line()
    {
        var cats = new Dictionary<int, (int? Parent, int? Buyer)> { [1] = (null, 10), [2] = (1, null), [3] = (null, null), [4] = (null, 20) };
        Assert.Equal(10, BuyerAssignment.DefaultFor(2, cats));
        Assert.Null(BuyerAssignment.DefaultFor(3, cats));
        Assert.Equal(20, BuyerAssignment.Pick(new (int?, decimal)[] { (2, 100), (4, 500), (3, 900) }, cats));   // dòng lớn nhất không có người phụ trách → dòng kế tiếp
    }

    [Fact]
    public async Task Approved_requests_get_a_timestamp_and_the_category_buyer_who_is_notified()
    {
        var db = TestDb.Create();
        var (requester, _, it, _, laptop, _) = TestDb.Seed(db);
        var buyer = new AppUser { Username = "b2", FullName = "Người mua IT", Role = AppRoles.Buyer, Department = "Mua hàng", PasswordHash = "x" };
        db.Add(buyer); db.SaveChanges();
        it.DefaultBuyerId = buyer.Id; db.SaveChanges();
        var pr = new PurchaseRequest { Number = "PR-A1", Title = "Laptop", Department = "IT", RequesterId = requester.Id, CompanyId = 1, Status = PrStatus.Submitted,
            Lines = { new PurchaseRequestLine { ItemId = laptop.Id, Description = "Laptop", Quantity = 1, EstimatedPrice = 20_000_000, Amount = 20_000_000 } } };
        db.Add(pr); db.SaveChanges();
        Assert.Null(pr.ApprovedAt);
        db.ChangeTracker.Clear();
        var tracked = await db.PurchaseRequests.SingleAsync();   // dòng chưa nạp: tự đọc từ CSDL
        tracked.Status = PrStatus.Approved;
        await db.SaveChangesAsync();
        Assert.NotNull(tracked.ApprovedAt);
        Assert.Equal(buyer.Id, tracked.AssignedBuyerId);
        Assert.Contains(db.Notifications, n => n.UserId == buyer.Id && n.Title.Contains("PR-A1"));
    }

    [Fact]
    public async Task Buyer_desk_assigns_balances_and_transfers_work()
    {
        var db = TestDb.Create();
        var (u, v, it, _, laptop, _) = TestDb.Seed(db);
        var b1 = new AppUser { Username = "b1", FullName = "A", Role = AppRoles.Buyer, Department = "MH", PasswordHash = "x" };
        var b2 = new AppUser { Username = "b2", FullName = "B", Role = AppRoles.Buyer, Department = "MH", PasswordHash = "x" };
        db.AddRange(b1, b2); db.SaveChanges();
        PurchaseRequest Pr(string no) => new() { Number = no, Title = no, Department = "IT", RequesterId = u.Id, CompanyId = 1, Status = PrStatus.Submitted, NeededDate = DateTime.Today.AddDays(-1),
            Lines = { new PurchaseRequestLine { ItemId = laptop.Id, Description = "Laptop", Quantity = 1, Amount = 10 } } };
        var p1 = Pr("PR-1"); var p2 = Pr("PR-2");
        db.AddRange(p1, p2); db.SaveChanges();
        p1.Status = PrStatus.Approved; p2.Status = PrStatus.Approved; db.SaveChanges();   // chưa khai báo người phụ trách nhóm hàng → chờ phân công
        Assert.Null(p1.AssignedBuyerId);
        db.Add(new PurchaseOrder { Number = "PO-OPEN", VendorId = v.Id, CompanyId = 1, BuyerId = b1.Id, Status = PoStatus.Issued, DeliveryDate = DateTime.Today.AddDays(-2), PaymentTerms = "x", Total = 500 });
        db.SaveChanges();

        var c = As(new BuyerDeskController(db, TestDb.Settings()), db, b1.Id, AppRoles.Buyer);
        await c.Index();
        Assert.Equal(2, ((List<PurchaseRequest>)c.ViewBag.Unassigned).Count);
        await c.Assign(p1.Id, b1.Id, null);
        await As(new BuyerDeskController(db, TestDb.Settings()), db, b1.Id, AppRoles.Buyer).CategoryBuyers(new List<int> { it.Id }, new List<int?> { b2.Id });
        await As(new BuyerDeskController(db, TestDb.Settings()), db, b1.Id, AppRoles.Buyer).AutoAssign();
        Assert.Equal((b1.Id, b2.Id), (p1.AssignedBuyerId!.Value, p2.AssignedBuyerId!.Value));

        c = As(new BuyerDeskController(db, TestDb.Settings()), db, b1.Id, AppRoles.Buyer);
        await c.Index();
        var load = ((List<BuyerLoad>)c.ViewBag.Loads).Single(l => l.Buyer.Id == b1.Id);
        Assert.Equal((1, 1, 1, 2), (load.Requests, load.Orders, load.LateOrders, load.Overdue));   // PR quá ngày cần + PO giao trễ

        c = As(new BuyerDeskController(db, TestDb.Settings()), db, b1.Id, AppRoles.Buyer);
        await c.Transfer(b1.Id, b2.Id, includeDocuments: true, reason: "Nghỉ phép");
        Assert.Equal(b2.Id, p1.AssignedBuyerId);
        Assert.Equal(b2.Id, db.PurchaseOrders.Single().BuyerId);
        Assert.Contains(db.ApprovalHistories, h => h.DocumentType == DocType.PR && h.DocumentId == p1.Id && h.Action == "Chuyển người mua phụ trách");
    }

    /// <summary>Ba đơn laptop đã nhận đủ: đề nghị gửi d-40, duyệt d-38, RFQ d-35, PO d-30, gửi NCC d-29, hẹn giao d-20, nhận d-15 (trễ 5 ngày)</summary>
    private static (EProcDbContext Db, AppUser User, Vendor Vendor, Item Laptop) SeedCycles()
    {
        var db = TestDb.Create();
        var (u, v, _, _, laptop, _) = TestDb.Seed(db);
        var t = DateTime.Today;
        for (var i = 0; i < 3; i++)
        {
            var pr = new PurchaseRequest { Number = "PR-C" + i, Title = "Laptop", Department = "IT", RequesterId = u.Id, CompanyId = 1, Status = PrStatus.Completed,
                SubmittedAt = t.AddDays(-40), ApprovedAt = t.AddDays(-38), NeededDate = t.AddDays(-18) };
            db.Add(pr); db.SaveChanges();
            var rfq = new Rfq { Number = "RFQ-C" + i, Title = "x", BuyerId = u.Id, Status = RfqStatus.Awarded, IssueDate = t.AddDays(-35), Deadline = t.AddDays(-32) };
            db.Add(rfq); db.SaveChanges();
            var po = new PurchaseOrder { Number = "PO-C" + i, VendorId = v.Id, CompanyId = 1, BuyerId = u.Id, Status = PoStatus.Received, PurchaseRequestId = pr.Id, RfqId = rfq.Id,
                CreatedAt = t.AddDays(-30), OrderDate = t.AddDays(-30), IssuedAt = t.AddDays(-29), DeliveryDate = t.AddDays(-20), PaymentTerms = "x", Method = ProcurementMethod.CompetitiveQuotation,
                Lines = { new PurchaseOrderLine { ItemId = laptop.Id, Description = "Laptop", Quantity = 1, ReceivedQuantity = 1, UnitPrice = 10, Amount = 10 } } };
            db.Add(po); db.SaveChanges();
            db.Add(new GoodsReceipt { Number = "GR-C" + i, PurchaseOrderId = po.Id, CompanyId = 1, ReceiptDate = t.AddDays(-15), ReceivedById = u.Id });
            db.SaveChanges();
        }
        return (db, u, v, laptop);
    }

    [Fact]
    public async Task Cycle_stages_lead_times_and_the_report_follow_the_document_dates()
    {
        var (db, _, v, _) = SeedCycles();
        var rows = await CycleTimes.LoadAsync(db, DateTime.Today.AddDays(-60), DateTime.Today);
        var c = rows.First();
        Assert.Equal((2d, 3d, 5d, 1d, 14d, 25d), (c.Approval!.Value, c.Waiting!.Value, c.Sourcing!.Value, c.PoApproval!.Value, c.Delivery!.Value, c.Total!.Value));
        Assert.Equal((false, false, 5d), (c.MetNeedDate!.Value, c.MetPromise!.Value, c.LateDays!.Value));
        Assert.Equal(new CycleStat(4, 2.5, 2, 4), CycleTimes.Stat(new double?[] { 4, 1, 3, 2, null }));

        var lead = (await CycleTimes.VendorLeadAsync(db, new[] { v.Id }))[v.Id];
        Assert.Equal((3, 14d, 100d, 5d), (lead.Orders, lead.AverageDays!.Value, lead.LatePercent!.Value, lead.AverageLateDays!.Value));
        Assert.Contains("14", lead.PromiseWarning(5));   // hứa 5 ngày, thực tế 14
        Assert.Null(lead.PromiseWarning(12));

        var rep = await new StandardReports(db, Options.Create(new ProcurementSettings())).BuildAsync("cycle-time", new ReportFilter { From = DateTime.Today.AddDays(-60), To = DateTime.Today });
        Assert.Equal("3", rep.Kpis[0].Value);
        Assert.Equal("0%", rep.Kpis[2].Value);
        Assert.Equal(25m, (decimal)rep.Tables[0].Rows.Last()[3]!);   // trung vị tổng (dòng cuối)
        Assert.Single(rep.Tables[4].Rows);                        // NCC giao trễ
    }

    [Fact]
    public async Task Packages_count_each_request_vendor_confirmation_and_overdue_open_orders()
    {
        var db = TestDb.Create();
        var (u, v, _, _, laptop, _) = TestDb.Seed(db);
        var t = DateTime.Today;
        var pkg = new ProcurementPackage { Number = "GM-1", Title = "Gói", BuyerId = u.Id, Status = PackageStatus.Executing, Method = ProcurementMethod.CompetitiveQuotation };
        db.Add(pkg); db.SaveChanges();
        // hai đề nghị gom vào gói: A gửi d-40 duyệt d-39 (cần d-10), B gửi d-30 duyệt d-25 (cần d-1, ước tính)
        db.AddRange(new PurchaseRequest { Number = "PR-A", Title = "A", Department = "IT", RequesterId = u.Id, CompanyId = 1, Status = PrStatus.Completed, PackageId = pkg.Id, SubmittedAt = t.AddDays(-40), ApprovedAt = t.AddDays(-39), NeededDate = t.AddDays(-10) },
            new PurchaseRequest { Number = "PR-B", Title = "B", Department = "IT", RequesterId = u.Id, CompanyId = 1, Status = PrStatus.Completed, PackageId = pkg.Id, SubmittedAt = t.AddDays(-30), ApprovedAt = t.AddDays(-25), ApprovedAtEstimated = true, NeededDate = t.AddDays(-1) });
        var po = new PurchaseOrder { Number = "PO-P", VendorId = v.Id, CompanyId = 1, BuyerId = u.Id, Status = PoStatus.Received, PackageId = pkg.Id, CreatedAt = t.AddDays(-20), OrderDate = t.AddDays(-20),
            IssuedAt = t.AddDays(-19), VendorConfirmedAt = t.AddDays(-17), DeliveryDate = t.AddDays(-8), PaymentTerms = "x",
            Lines = { new PurchaseOrderLine { ItemId = laptop.Id, Description = "Laptop", Quantity = 1, ReceivedQuantity = 1, UnitPrice = 10, Amount = 10 } } };
        // đơn đã gửi NCC, quá ngày giao hẹn mà chưa nhận
        var open = new PurchaseOrder { Number = "PO-O", VendorId = v.Id, CompanyId = 1, BuyerId = u.Id, Status = PoStatus.Issued, CreatedAt = t.AddDays(-15), OrderDate = t.AddDays(-15), IssuedAt = t.AddDays(-15), DeliveryDate = t.AddDays(-3), PaymentTerms = "x" };
        db.AddRange(po, open); db.SaveChanges();
        db.Add(new GoodsReceipt { Number = "GR-P", PurchaseOrderId = po.Id, CompanyId = 1, ReceiptDate = t.AddDays(-5), ReceivedById = u.Id }); db.SaveChanges();

        var c = (await CycleTimes.LoadAsync(db, t.AddDays(-60), t)).Single(x => x.PoNumber == "PO-P");
        Assert.Equal(("PR-A, PR-B", 5d, 5d, 2d, 14d), (c.PrNumber, c.Approval!.Value, c.Waiting!.Value, c.VendorConfirmation!.Value, c.FirstDelivery!.Value));   // chờ mua từ đề nghị duyệt sau cùng
        Assert.Equal(new[] { false, true }, c.NeedDateByRequest);
        var lead = (await CycleTimes.VendorLeadAsync(db, new[] { v.Id }))[v.Id];
        Assert.Equal((1, 1, 100d), (lead.Orders, lead.OpenOverdue, lead.LatePercent!.Value));   // đơn nhận đủ trễ 3 ngày + đơn quá hạn chưa giao
        var rep = await new StandardReports(db, Options.Create(new ProcurementSettings())).BuildAsync("cycle-time", new ReportFilter { From = t.AddDays(-60), To = t });
        Assert.Equal("50%", rep.Kpis[2].Value);
        Assert.Contains("ước tính", rep.Tables[0].Note);
        Assert.Contains(rep.Tables[0].Rows, r => (string)r[0]! == "NCC xác nhận");
    }

    [Fact]
    public async Task Sourcing_documents_claim_unassigned_requests_and_follow_reassignment()
    {
        var db = TestDb.Create();
        var (u, v, _, _, laptop, _) = TestDb.Seed(db);
        var b2 = new AppUser { Username = "b2", FullName = "B", Role = AppRoles.Buyer, Department = "MH", PasswordHash = "x" };
        db.Add(b2); db.SaveChanges();
        var pr = new PurchaseRequest { Number = "PR-S", Title = "x", Department = "IT", RequesterId = u.Id, CompanyId = 1, Status = PrStatus.Approved };
        db.Add(pr); db.SaveChanges();
        db.Add(new Rfq { Number = "RFQ-S", Title = "x", BuyerId = u.Id, PurchaseRequestId = pr.Id, Status = RfqStatus.Open });
        db.SaveChanges();
        Assert.Equal(u.Id, pr.AssignedBuyerId);   // người lập RFQ nhận phụ trách đề nghị
        var c = As(new BuyerDeskController(db, TestDb.Settings()), db, u.Id, AppRoles.Buyer);
        await c.Assign(pr.Id, b2.Id, null);
        Assert.Equal(b2.Id, db.Rfqs.Single().BuyerId);   // RFQ đang mở đi theo người phụ trách mới
    }

    [Fact]
    public async Task Requesters_are_warned_when_the_need_date_is_shorter_than_the_usual_cycle()
    {
        var (db, u, _, laptop) = SeedCycles();
        var typical = await CycleTimes.CategoryCycleAsync(db);
        Assert.Equal(25d, typical[laptop.CategoryId!.Value].Median);
        Assert.Contains("25 ngày", CycleTimes.NeedDateWarning(DateTime.Today.AddDays(10), DateTime.Today, "IT", typical[laptop.CategoryId.Value]));
        Assert.Null(CycleTimes.NeedDateWarning(DateTime.Today.AddDays(30), DateTime.Today, "IT", typical[laptop.CategoryId.Value]));
        var c = As(new PurchaseRequestsController(db, TestDb.Settings()), db, u.Id, AppRoles.Requester);
        var json = JsonDocument.Parse(JsonSerializer.Serialize(((JsonResult)await c.ItemHint(laptop.Id, null, null, DateTime.Today.AddDays(7))).Value)).RootElement;
        Assert.Contains(json.GetProperty("messages").EnumerateArray(), m => m.GetString()!.Contains("ngày cần hàng chỉ còn 7 ngày"));
    }
}

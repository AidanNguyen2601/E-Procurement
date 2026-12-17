using System.Security.Claims;
using EProcurement.Web.Controllers;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EProcurement.Tests;

/// <summary>Hủy phiếu nhận nhập sai, trả hàng đúng kho, email tiếng Anh cho NCC, thông báo đẩy</summary>
public class ReceiptCancelTests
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

    private record Ctx(EProcDbContext Db, int User, Item Item, PurchaseOrder Po, GoodsReceipt Grn, int Main, int Second);

    /// <summary>Đơn 10 cái đã nhận đủ vào kho thứ hai; mặt hàng đang theo dõi tồn</summary>
    private static async Task<Ctx> SetupAsync()
    {
        var db = TestDb.Create();
        var (user, vendor, _, _, item, _) = TestDb.Seed(db);
        var main = await WarehouseStock.EnsureDefaultAsync(db, 1);
        var second = new Warehouse { CompanyId = 1, Code = "K2", Name = "Kho 2", IsActive = true };
        var po = new PurchaseOrder { Number = "PO-HUY", VendorId = vendor.Id, CompanyId = 1, Status = PoStatus.Received, DeliveryDate = DateTime.Today };
        po.Lines.Add(new PurchaseOrderLine { ItemId = item.Id, Description = item.Name, Unit = item.Unit, Quantity = 10, ReceivedQuantity = 10, UnitPrice = 100 });
        db.AddRange(second, po, new ItemStockPolicy { CompanyId = 1, ItemId = item.Id, TrackFrom = DateTime.Today.AddDays(-30), IsActive = true });
        await db.SaveChangesAsync();
        var grn = new GoodsReceipt { Number = "GRN-HUY", CompanyId = 1, PurchaseOrderId = po.Id, WarehouseId = second.Id, ReceivedById = user.Id, ReceiptDate = DateTime.Today };
        grn.Lines.Add(new GoodsReceiptLine { PurchaseOrderLineId = po.Lines.First().Id, QuantityAccepted = 10 });
        db.Add(grn); await db.SaveChangesAsync();
        return new Ctx(db, user.Id, item, po, grn, main.Id, second.Id);
    }

    private static GoodsReceiptsController Receipts(Ctx c) => As(new GoodsReceiptsController(c.Db, TestDb.Settings()), c.Db, c.User);
    private static async Task<decimal> QtyAsync(Ctx c, int wh) => (await WarehouseStock.LoadAsync(c.Db)).GetValueOrDefault((c.Item.Id, wh));

    [Fact]
    public async Task Cancelling_a_receipt_reopens_the_order_removes_the_stock_and_keeps_the_record()
    {
        var c = await SetupAsync();
        Assert.Equal(10, await QtyAsync(c, c.Second));
        var ctl = Receipts(c);
        await ctl.Cancel(c.Grn.Id, "nhập sai kho");
        Assert.Null(ctl.TempData["Error"]);
        Assert.Equal(0, await QtyAsync(c, c.Second));
        Assert.Equal(PoStatus.Issued, c.Po.Status); Assert.Equal(0, c.Po.Lines.First().ReceivedQuantity);
        Assert.Empty(await c.Db.GoodsReceipts.ToListAsync());
        Assert.Empty(await c.Db.GoodsReceiptLines.ToListAsync());
        var kept = await c.Db.GoodsReceipts.IgnoreQueryFilters().SingleAsync();
        Assert.Equal(("nhập sai kho", c.User), (kept.CancelReason, kept.CancelledById!.Value));
    }

    [Fact]
    public async Task A_cancelled_receipt_number_is_not_used_again()
    {
        var c = await SetupAsync();
        c.Grn.Number = await DocNumbers.NextAsync(c.Db.GoodsReceipts.IgnoreQueryFilters().Select(x => x.Number), "GRN"); await c.Db.SaveChangesAsync();
        await Receipts(c).Cancel(c.Grn.Id, "sai");
        var next = await DocNumbers.NextAsync(c.Db.GoodsReceipts.IgnoreQueryFilters().Select(x => x.Number), "GRN");
        Assert.NotEqual(c.Grn.Number, next);
    }

    [Fact]
    public async Task Cancel_needs_a_reason_and_is_refused_once_the_goods_left_or_were_invoiced_or_counted()
    {
        var c = await SetupAsync();
        var ctl = Receipts(c);
        await ctl.Cancel(c.Grn.Id, "  ");
        Assert.NotNull(ctl.TempData["Error"]);

        var issue = new StockMovement { CompanyId = 1, ItemId = c.Item.Id, Type = StockMovementType.Issue, Quantity = 3, WarehouseId = c.Second, Date = DateTime.Today, UserId = c.User };
        c.Db.Add(issue); await c.Db.SaveChangesAsync();
        ctl = Receipts(c); await ctl.Cancel(c.Grn.Id, "sai");
        Assert.Contains("tồn không đủ", (string)ctl.TempData["Error"]!);
        c.Db.Remove(issue); await c.Db.SaveChangesAsync();

        var invoice = new Invoice { PurchaseOrderId = c.Po.Id, CompanyId = 1, VendorId = c.Po.VendorId!.Value, InvoiceNo = "1", Status = InvoiceStatus.Received };
        invoice.Lines.Add(new InvoiceLine { PurchaseOrderLineId = c.Po.Lines.First().Id, Quantity = 5 });
        c.Db.Add(invoice); await c.Db.SaveChangesAsync();
        ctl = Receipts(c); await ctl.Cancel(c.Grn.Id, "sai");
        Assert.Contains("hóa đơn", (string)ctl.TempData["Error"]!);
        invoice.Status = InvoiceStatus.Rejected; await c.Db.SaveChangesAsync();

        var count = new Stocktake { Number = "KK-1", CompanyId = 1, WarehouseId = c.Second, Status = StocktakeStatus.Counting, CreatedById = c.User };
        count.Lines.Add(new StocktakeLine { ItemId = c.Item.Id, SystemQty = 10 });
        c.Db.Add(count); await c.Db.SaveChangesAsync();
        ctl = Receipts(c); await ctl.Cancel(c.Grn.Id, "sai");
        Assert.Contains("kiểm kê", (string)ctl.TempData["Error"]!);
        Assert.Null(c.Grn.CancelledAt);
    }

    [Fact]
    public async Task A_return_without_a_chosen_receipt_leaves_from_the_warehouse_that_got_the_goods()
    {
        var c = await SetupAsync();
        var ctl = As(new VendorReturnsController(c.Db, TestDb.Settings()), c.Db, c.User);
        await ctl.Create(new ReturnForm { PurchaseOrderId = c.Po.Id, Reason = ReturnReason.Defective, ReturnDate = DateTime.Today, Lines = { new ReturnLineInput { PurchaseOrderLineId = c.Po.Lines.First().Id, Quantity = 4 } } });
        var ret = await c.Db.VendorReturns.SingleAsync();
        Assert.Equal(c.Second, ret.WarehouseId);
        ret.Status = ReturnStatus.Confirmed; ret.ConfirmedAt = DateTime.Now; await c.Db.SaveChangesAsync();
        Assert.Equal(6, await QtyAsync(c, c.Second));
        Assert.Equal(0, await QtyAsync(c, c.Main));
    }

    [Fact]
    public async Task A_vendor_set_to_English_gets_the_mail_in_English_others_in_Vietnamese()
    {
        var db = TestDb.Create();
        var (_, v, _, _, _, _) = TestDb.Seed(db);
        v.Email = "ncc@doitac.vn"; db.SaveChanges();
        var sp = TestServices.Create(db);
        var mail = (VendorMailService)sp.GetService(typeof(VendorMailService))!;
        var po = new PurchaseOrder { Id = 3, Number = "PO-3", VendorId = v.Id, CompanyId = 1, Total = 2_200_000, IssuedAt = DateTime.Now, DeliveryDate = new DateTime(2026, 3, 5) };
        await mail.OrderIssuedAsync(po);
        v.MailLanguage = "en"; db.SaveChanges();
        await mail.OrderIssuedAsync(po);
        var all = db.VendorEmails.OrderBy(m => m.Id).ToList();
        Assert.Contains("Đơn đặt hàng mới PO-3", all[0].Subject); Assert.Contains("2.200.000 đ", all[0].Body);
        Assert.Contains("New purchase order PO-3", all[1].Subject);
        Assert.Contains("2,200,000 VND", all[1].Body); Assert.Contains("5 Mar 2026", all[1].Body);
        Assert.DoesNotContain("Kính gửi", all[1].Body); Assert.DoesNotContain("Email tự động", all[1].Body);
    }

    private class FakePush : IPushTransport
    {
        public List<string> Sent { get; } = new();
        public PushResult Result = PushResult.Sent;
        public Task<PushResult> SendAsync(string token, IReadOnlyDictionary<string, string> data, CancellationToken ct = default)
        { if (Result == PushResult.Sent) Sent.Add(token + "|" + string.Join(",", data.Select(d => d.Key + "=" + d.Value))); return Task.FromResult(Result); }
    }

    [Fact]
    public async Task Push_goes_once_to_live_sessions_only_retries_on_failure_and_drops_dead_tokens()
    {
        var db = TestDb.Create();
        var (user, _, _, _, _, _) = TestDb.Seed(db);
        var live = new MobileSession { UserId = user.Id, TokenHash = "a", ExpiresAt = DateTime.Now.AddDays(1), PushToken = "may-1" };
        db.AddRange(live, new MobileSession { UserId = user.Id, TokenHash = "b", ExpiresAt = DateTime.Now.AddDays(1), RevokedAt = DateTime.Now, PushToken = "may-cu" },
            new Notification { UserId = user.Id, Title = "Chờ duyệt PR-1" }, new Notification { UserId = user.Id, Title = "Cũ", CreatedAt = DateTime.Now.AddHours(-2) });
        db.SaveChanges();
        var fake = new FakePush { Result = PushResult.Failed };
        var settings = Options.Create(new PushSettings { ProjectId = "p", AppId = "a", ApiKey = "k", SenderId = "s", ServiceAccountFile = "f" });
        var push = new PushService(db, fake, settings, NullLogger<PushService>.Instance);
        Assert.Equal(0, await push.SendPendingAsync());
        fake.Result = PushResult.Sent;
        Assert.Equal(1, await push.SendPendingAsync());
        var id = db.Notifications.Single(n => n.Title == "Chờ duyệt PR-1").Id;
        Assert.Equal("may-1|notificationId=" + id, Assert.Single(fake.Sent));   // không có tiêu đề hay nội dung
        Assert.Equal(0, await push.SendPendingAsync());

        db.Add(new Notification { UserId = user.Id, Title = "Mới" }); db.SaveChanges();
        fake.Result = PushResult.InvalidToken;
        await push.SendPendingAsync();
        Assert.Null(live.PushToken);
        Assert.Equal(0, await new PushService(db, fake, Options.Create(new PushSettings()), NullLogger<PushService>.Instance).SendPendingAsync());   // chưa cấu hình: tắt
    }

    [Fact]
    public void The_service_account_assertion_is_a_signed_rs256_jwt()
    {
        using var rsa = System.Security.Cryptography.RSA.Create(2048);
        var jwt = FcmTransport.Assertion("svc@p.iam", rsa.ExportPkcs8PrivateKeyPem(), "https://oauth2.googleapis.com/token", DateTimeOffset.UtcNow);
        var parts = jwt.Split('.');
        static byte[] B(string s) => Convert.FromBase64String(s.Replace('-', '+').Replace('_', '/').PadRight((s.Length + 3) / 4 * 4, '='));
        Assert.True(rsa.VerifyData(System.Text.Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), B(parts[2]), System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1));
        Assert.Contains("firebase.messaging", System.Text.Encoding.UTF8.GetString(B(parts[1])));
    }
}

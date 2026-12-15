using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace EProcurement.Tests;

/// <summary>Điều chỉnh / đóng đơn hàng đã gửi NCC</summary>
public class OrderChangeTests
{
    private static readonly DateTime Today = new(2026, 12, 15);
    private static readonly HashSet<int> NoInvoice = new();

    private static PurchaseOrder Po(decimal received = 0)
    {
        var po = new PurchaseOrder
        {
            Id = 7, CompanyId = 1, Number = "PO-1", OrderDate = Today.AddDays(-10), DeliveryDate = Today.AddDays(5), DeliveryAddress = "Kho A", VatPercent = 10,
            Status = received > 0 ? PoStatus.PartiallyReceived : PoStatus.Issued, VendorConfirmedAt = Today, VendorPromisedDate = Today.AddDays(5),
            Lines = { new() { Id = 1, Description = "Giấy", Quantity = 10, UnitPrice = 100_000, ReceivedQuantity = received, SortOrder = 1 }, new() { Id = 2, Description = "Bút", Quantity = 20, UnitPrice = 5_000, SortOrder = 2 } }
        };
        po.Recalculate();
        return po;
    }

    private static PurchaseOrderChange Change(PurchaseOrder po, decimal q1 = 10, decimal p1 = 100_000, decimal q2 = 20, DateTime? date = null, string? address = null) =>
        PoChangeRules.Build(po, new[] { new PoLineInput(1, q1, p1), new PoLineInput(2, q2, 5_000) }, date ?? po.DeliveryDate, address, "lý do", 1, 3, Today);

    private static List<string> Reasons(PurchaseOrder po, PurchaseOrderChange ch, decimal limit = 100_000_000, decimal? award = null, string? budget = null) =>
        PoChangeRules.ApprovalReasons(po, ch, limit, award, budget, Today);

    [Fact]
    public void Nothing_changed_is_rejected() => Assert.Single(PoChangeRules.Validate(Po(), Change(Po()), NoInvoice));

    [Fact]
    public void Quantity_cannot_go_below_received_and_price_is_locked_after_receipt_or_invoice()
    {
        var po = Po(received: 4);
        Assert.NotEmpty(PoChangeRules.Validate(po, Change(po, q1: 3), NoInvoice));
        Assert.Empty(PoChangeRules.Validate(po, Change(po, q1: 4), NoInvoice));
        Assert.NotEmpty(PoChangeRules.Validate(po, Change(po, p1: 90_000), NoInvoice));
        var fresh = Po();
        Assert.Empty(PoChangeRules.Validate(fresh, Change(fresh, p1: 90_000), NoInvoice));
        Assert.NotEmpty(PoChangeRules.Validate(fresh, Change(fresh, p1: 90_000), new HashSet<int> { 1 }));
        fresh.ContractId = 5;
        Assert.NotEmpty(PoChangeRules.Validate(fresh, Change(fresh, p1: 90_000), NoInvoice));
    }

    [Fact]
    public void Order_cannot_be_emptied() { var po = Po(); Assert.NotEmpty(PoChangeRules.Validate(po, Change(po, q1: 0, q2: 0), NoInvoice)); }

    [Fact]
    public void Only_changes_that_raise_the_obligation_need_the_director()
    {
        var po = Po();
        Assert.Empty(Reasons(po, Change(po, q1: 5)));
        Assert.Empty(Reasons(po, Change(po, p1: 90_000)));
        Assert.Empty(Reasons(po, Change(po, q1: 12)));                       // tăng số lượng, vẫn dưới ngưỡng
        Assert.Empty(Reasons(po, Change(po, date: Today.AddDays(20))));      // đơn chưa trễ
        Assert.Single(Reasons(po, Change(po, p1: 100_001)));                 // tăng giá
        Assert.Single(Reasons(po, Change(po, q1: 12), limit: 1_250_000));    // vượt ngưỡng
        Assert.Single(Reasons(po, Change(po, q1: 12), award: 1_210_000));    // vượt tờ trình
        Assert.Single(Reasons(po, Change(po, q1: 12), budget: "thiếu"));
        // giảm giá trị mà vẫn trên ngưỡng: không phải trình lại
        Assert.Empty(Reasons(po, Change(po, q1: 9), limit: 1_000));
    }

    [Fact]
    public void Postponing_a_late_order_needs_the_director()
    {
        var po = Po(); po.DeliveryDate = Today.AddDays(-1);
        Assert.Single(Reasons(po, Change(po, date: Today.AddDays(3))));
    }

    [Fact]
    public void Apply_updates_lines_totals_and_asks_vendor_to_confirm_again()
    {
        var po = Po(); var ch = Change(po, q1: 5, q2: 0, date: Today.AddDays(9), address: "Kho B");
        PoChangeRules.Apply(po, ch, Today);
        Assert.Equal((500_000m, 550_000m), (po.SubTotal, po.Total));
        Assert.Equal(("Kho B", 1, PoStatus.Issued), (po.DeliveryAddress, po.Revision, po.Status));
        Assert.Null(po.VendorConfirmedAt); Assert.True(po.NeedsReconfirm);
        Assert.Equal(PoChangeStatus.Applied, ch.Status);
        Assert.Equal(1_210_000m, ch.OldTotal);
    }

    [Fact]
    public void Reducing_to_the_received_quantity_completes_the_order()
    {
        var po = Po(received: 4);
        PoChangeRules.Apply(po, Change(po, q1: 4, q2: 0), Today);
        Assert.Equal(PoStatus.Received, po.Status);
    }

    [Fact]
    public void Close_short_cuts_to_received_and_keeps_vendor_confirmation()
    {
        Assert.False(PoChangeRules.CanCloseShort(Po()));
        var po = Po(received: 4); Assert.True(PoChangeRules.CanCloseShort(po));
        var ch = PoChangeRules.BuildCloseShort(po, "NCC hết hàng", 1, 3, Today);
        PoChangeRules.Apply(po, ch, Today);
        Assert.Equal(PoStatus.Received, po.Status);
        Assert.Equal(400_000m, po.SubTotal);
        Assert.NotNull(po.ClosedShortAt); Assert.NotNull(po.VendorConfirmedAt); Assert.False(po.NeedsReconfirm);
        Assert.Equal(10, ch.Lines.First().OldQuantity); // số đặt gốc vẫn tra được
    }

    [Fact]
    public async Task Budget_increase_uses_the_reserved_part_first()
    {
        using var db = Db();
        db.PurchaseRequests.Add(new PurchaseRequest { Id = 1, CompanyId = 1, Number = "PR", Title = "x", Department = "IT", RequestDate = Today, Status = PrStatus.Processing, Lines = { new() { Description = "a", Quantity = 1, EstimatedPrice = 100, Amount = 100 } } });
        db.PurchaseOrders.Add(new PurchaseOrder { Id = 1, CompanyId = 1, Number = "PO", VendorId = 1, PurchaseRequestId = 1, OrderDate = Today, Status = PoStatus.Issued, Lines = { new() { Description = "a", Quantity = 1, UnitPrice = 60, Amount = 60 } } });
        db.Budgets.Add(new Budget { CompanyId = 1, Year = Today.Year, Department = "IT", Amount = 120 });
        await db.SaveChangesAsync();
        var b = new BudgetService(db); // đã đặt 60, giữ chỗ 40, còn 20
        Assert.Null(await b.IncreaseProblemAsync(1, Today.Year, new (int?, decimal)[] { (null, 60) }));
        Assert.NotNull(await b.IncreaseProblemAsync(1, Today.Year, new (int?, decimal)[] { (null, 61) }));
        Assert.Null(await b.IncreaseProblemAsync(1, 2000, new (int?, decimal)[] { (null, 999) })); // năm chưa lập ngân sách
    }

    private static EProcDbContext Db() => new(new DbContextOptionsBuilder<EProcDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    // ------------------------------------------------------------------ đề nghị định kỳ / sao chép
    [Fact]
    public void Next_run_keeps_the_day_of_month()
    {
        var s = new DateTime(2027, 1, 31);
        Assert.Equal(s, PrTemplates.NextRun(s, PrFrequency.Monthly, s.AddDays(-1)));
        Assert.Equal(new DateTime(2027, 2, 28), PrTemplates.NextRun(s, PrFrequency.Monthly, s));
        Assert.Equal(new DateTime(2027, 3, 31), PrTemplates.NextRun(s, PrFrequency.Monthly, new DateTime(2027, 2, 28)));
        Assert.Equal(new DateTime(2027, 2, 7), PrTemplates.NextRun(s, PrFrequency.Weekly, s));
        Assert.Equal(new DateTime(2027, 4, 30), PrTemplates.NextRun(s, PrFrequency.Quarterly, s));
        Assert.Equal(new DateTime(2028, 1, 31), PrTemplates.NextRun(s, PrFrequency.Yearly, s));
    }

    [Fact]
    public void Copy_uses_current_price_and_drops_inactive_items()
    {
        var src = new PurchaseRequest { Lines = { new() { ItemId = 1, Description = "A", EstimatedPrice = 10, Quantity = 2, SortOrder = 1 }, new() { ItemId = 2, Description = "B", EstimatedPrice = 5, Quantity = 1, SortOrder = 2 }, new() { Description = "C", EstimatedPrice = 7, Quantity = 1, SortOrder = 3 } } };
        var lines = PrTemplates.Lines(src, new Dictionary<int, Item> { [1] = new() { Id = 1, IsActive = true, ReferencePrice = 12 }, [2] = new() { Id = 2, IsActive = false } });
        Assert.Equal((1, 12m), (lines[0].ItemId!.Value, lines[0].Price)); Assert.NotNull(lines[0].Note);
        Assert.Null(lines[1].ItemId); Assert.Equal(5m, lines[1].Price); Assert.NotNull(lines[1].Note);
        Assert.Null(lines[2].Note);
        Assert.False(PrTemplates.CanReuse(new PurchaseRequest { ContractId = 1 }));
    }

    private static async Task<EProcDbContext> ScheduleDb(bool ownerActive = true, DateTime? end = null)
    {
        var db = Db();
        db.Users.Add(new AppUser { Id = 5, Username = "u", FullName = "U", Department = "IT", IsActive = ownerActive });
        db.LegalEntities.Add(new LegalEntity { Id = 2, Code = "CN", Name = "Chi nhánh", IsActive = true, UseCodeInNumber = true });
        db.PurchaseRequests.Add(new PurchaseRequest { Id = 1, CompanyId = 2, Number = "PR-X", Title = "Văn phòng phẩm", Department = "HC", RequesterId = 5, Status = PrStatus.Approved, Lines = { new() { Description = "Giấy", Quantity = 3, EstimatedPrice = 10 } } });
        db.PrSchedules.Add(new PrSchedule { Id = 1, CompanyId = 2, SourceRequestId = 1, OwnerId = 5, Frequency = PrFrequency.Monthly, StartDate = new(2026, 9, 1), NextRunDate = new(2026, 9, 1), EndDate = end, LeadDays = 7 });
        await db.SaveChangesAsync();
        return db;
    }

    [Fact]
    public async Task Due_schedule_creates_one_draft_even_after_missing_periods_and_not_twice()
    {
        using var db = await ScheduleDb();
        var svc = new PrScheduleService(db, NullLogger<PrScheduleService>.Instance);
        Assert.Equal(1, await svc.RunDueAsync(Today)); // lỡ kỳ 9, 10, 11, 12
        Assert.Equal(0, await svc.RunDueAsync(Today));
        var pr = await db.PurchaseRequests.Include(p => p.Lines).SingleAsync(p => p.Id != 1);
        Assert.Equal((PrStatus.Draft, 2, "IT", 30m), (pr.Status, pr.CompanyId, pr.Department, pr.EstimatedTotal));
        Assert.StartsWith("CN-", pr.Number);
        Assert.Equal(Today.AddDays(7), pr.NeededDate);
        Assert.Equal(new DateTime(2027, 1, 1), (await db.PrSchedules.SingleAsync()).NextRunDate);
        Assert.Equal(5, (await db.Notifications.SingleAsync()).UserId);
    }

    [Fact]
    public async Task Schedule_stops_when_owner_is_locked_or_period_is_over()
    {
        foreach (var db in new[] { await ScheduleDb(ownerActive: false), await ScheduleDb(end: new DateTime(2026, 10, 1)) })
        {
            Assert.Equal(0, await new PrScheduleService(db, NullLogger<PrScheduleService>.Instance).RunDueAsync(Today));
            Assert.False((await db.PrSchedules.SingleAsync()).IsActive);
            Assert.Equal(1, await db.PurchaseRequests.CountAsync());
            db.Dispose();
        }
    }

    // ------------------------------------------------------------------ tệp đính kèm của đề nghị
    private static System.Security.Claims.ClaimsPrincipal U(int id, string role, string dept) => new(new System.Security.Claims.ClaimsIdentity(new[]
    {
        new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, id.ToString()), new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, role),
        new System.Security.Claims.Claim(ClaimsExtensions.DepartmentClaim, dept)
    }, "test"));

    [Fact]
    public async Task Request_files_are_visible_only_to_people_who_can_see_the_request()
    {
        using var db = Db();
        db.PurchaseRequests.Add(new PurchaseRequest { Id = 1, CompanyId = 1, Number = "PR", Title = "x", Department = "IT", RequesterId = 5 });
        await db.SaveChangesAsync();
        Task<bool> Pr(System.Security.Claims.ClaimsPrincipal u) => AttachmentRules.CanReadAsync(db, u, DocType.PR, 1);
        Assert.True(await Pr(U(5, AppRoles.Requester, "IT")));
        Assert.True(await Pr(U(6, AppRoles.Approver, "IT")));
        Assert.True(await Pr(U(7, AppRoles.Buyer, "MH")));
        Assert.False(await Pr(U(8, AppRoles.Requester, "IT")));
        Assert.False(await Pr(U(9, AppRoles.Approver, "HC")));
        Assert.False(await Pr(U(10, AppRoles.Accountant, "KT")));
        // loại khác: người đề nghị vẫn không xem được tệp hợp đồng, gói thầu
        Assert.False(await AttachmentRules.CanReadAsync(db, U(5, AppRoles.Requester, "IT"), DocType.Contract, 1));
        Assert.True(await AttachmentRules.CanReadAsync(db, U(7, AppRoles.Buyer, "MH"), DocType.Contract, 1));
    }

    [Fact]
    public void Only_requester_edits_files_while_drafting()
    {
        Assert.True(AttachmentRules.CanEditPr(new PurchaseRequest { RequesterId = 5, Status = PrStatus.Rejected }, 5));
        Assert.False(AttachmentRules.CanEditPr(new PurchaseRequest { RequesterId = 5, Status = PrStatus.Rejected }, 6));
        Assert.False(AttachmentRules.CanEditPr(new PurchaseRequest { RequesterId = 5, Status = PrStatus.Submitted }, 5));
    }
}

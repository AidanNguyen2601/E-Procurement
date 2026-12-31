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
using Xunit;

namespace EProcurement.Tests;

/// <summary>Luồng duyệt cấu hình cho tờ trình chỉ định thầu, kế hoạch mua sắm, kế hoạch lựa chọn NCC</summary>
public class ApprovalFlowDocsTests
{
    private class NoTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private const int Buyer = 21, Acc = 22, Dir = 23, Head = 24;
    private const string Tech = "Phòng Kỹ thuật";

    private static T As<T>(T c, EProcDbContext db, int user, string role, string dept) where T : Controller
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, user.ToString()), new Claim(ClaimTypes.Role, role), new Claim(ClaimsExtensions.DepartmentClaim, dept) }, "t")) };
        http.RequestServices = TestServices.Create(db);
        c.ControllerContext = new ControllerContext { HttpContext = http }; c.TempData = new TempDataDictionary(http, new NoTempData());
        return c;
    }

    private static (int Id, string Role, string Dept)[] People => new[] { (Buyer, AppRoles.Buyer, "Phòng Mua hàng"), (Acc, AppRoles.Accountant, "Kế toán"), (Dir, AppRoles.Director, "BGĐ"), (Head, AppRoles.Approver, Tech) };

    private static async Task<EProcDbContext> DbAsync(DocType type, params ApprovalFlowStep[] steps)
    {
        var db = TestDb.Create();
        foreach (var (id, role, dept) in People)
            db.Users.Add(new AppUser { Id = id, Username = "u" + id, FullName = "User " + id, Role = role, Department = dept, IsActive = true, PasswordHash = "x" });
        if (steps.Length > 0)
        {
            var f = new ApprovalFlow { Name = "Luồng " + type, DocumentType = type, IsActive = true, SkipWeekend = false };
            foreach (var s in steps) f.Steps.Add(s);
            db.ApprovalFlows.Add(f);
        }
        await db.SaveChangesAsync();
        return db;
    }

    private static ApprovalFlowStep Step(int order, string name, string approver, decimal min = 0) => new() { Order = order, Name = name, Approver = approver, MinAmount = min };
    private static string Role(string r) => ApprovalFlowRules.Role(r);
    private static string RoleOf(int id) => People.Single(p => p.Id == id).Role;
    private static string DeptOf(int id) => People.Single(p => p.Id == id).Dept;

    private static Task<List<string>> LogAsync(EProcDbContext db, DocType t) => db.ApprovalHistories.Where(h => h.DocumentType == t).OrderBy(h => h.Id).Select(h => h.Action).ToListAsync();

    [Fact]
    public void Flow_settings_accept_direct_awards_plans_and_selection_plans_only()
    {
        ApprovalFlow F(DocType t) => new() { Name = "x", DocumentType = t, Steps = { Step(1, "GĐ", Role(AppRoles.Director)) } };
        foreach (var t in new[] { DocType.PR, DocType.PO, DocType.Payment, DocType.DirectAward, DocType.Plan, DocType.SelectionPlan })
            Assert.DoesNotContain(ApprovalFlowRules.Validate(F(t)), e => e.Contains("chưa áp dụng"));
        Assert.Contains(ApprovalFlowRules.Validate(F(DocType.Contract)), e => e.Contains("chưa áp dụng"));
    }

    // ------------------------------------------------------------------ tờ trình chỉ định thầu
    private static async Task<DirectAward> AwardAsync(EProcDbContext db)
    {
        var v = new Vendor { Code = "N1", Name = "NCC 1", TaxCode = "0100000001", Status = VendorStatus.Approved };
        var pr = new PurchaseRequest { Number = "PR-1", Title = "Máy chủ", Department = Tech, RequesterId = Head, Status = PrStatus.Approved, RequestDate = DateTime.Today, NeededDate = DateTime.Today.AddDays(30) };
        db.Vendors.Add(v); db.PurchaseRequests.Add(pr); await db.SaveChangesAsync();
        var d = new DirectAward { Number = "CD-1", Title = "Chỉ định bảo trì", PurchaseRequestId = pr.Id, VendorId = v.Id, BuyerId = Buyer, Justification = "Độc quyền", Status = DirectAwardStatus.PendingApproval, SubmittedAt = DateTime.Now };
        d.Lines.Add(new DirectAwardLine { Description = "Bảo trì", Unit = "gói", Quantity = 1, EstimatedPrice = 50_000_000, ProposedPrice = 48_000_000, NegotiatedPrice = 45_000_000, SortOrder = 1 });
        d.Recalculate();
        db.DirectAwards.Add(d); await db.SaveChangesAsync();
        return d;
    }

    private static DirectAwardsController Da(EProcDbContext db, int user) => As(new DirectAwardsController(db, TestDb.Settings()), db, user, RoleOf(user), DeptOf(user));

    [Fact]
    public async Task Direct_award_follows_the_configured_flow_and_the_flow_approver_can_open_it()
    {
        var db = await DbAsync(DocType.DirectAward, Step(1, "Kế toán trưởng", Role(AppRoles.Accountant)), Step(2, "Giám đốc", Role(AppRoles.Director)));
        var d = await AwardAsync(db);
        // trình lại qua controller (giả lập: đưa về nháp rồi gọi luồng như khi trình)
        var flows = new ApprovalFlowService(db);
        var start = await flows.StartAsync(DocType.DirectAward, d.Id, d.CompanyId, Buyer, Tech, new HashSet<int>(), d.NegotiatedGrandTotal);
        Assert.NotNull(start); await db.SaveChangesAsync();

        Assert.IsType<ForbidResult>(await Da(db, Dir).Decide(d.Id, true, null, null));             // Giám đốc chưa tới lượt
        var acc = Da(db, Acc);
        Assert.IsType<ViewResult>(await acc.Details(d.Id));                                       // kế toán không thuộc mua hàng vẫn mở được tờ trình mình duyệt
        Assert.True((bool)acc.ViewBag.CanDecide);
        Assert.IsType<RedirectToActionResult>(await Da(db, Acc).Decide(d.Id, true, "Đủ hồ sơ", null));
        Assert.Equal(DirectAwardStatus.PendingApproval, (await db.DirectAwards.AsNoTracking().SingleAsync()).Status);
        Assert.False(await db.PurchaseOrders.AnyAsync());

        // hộp thư: Giám đốc thấy tờ trình khi tới lượt mình
        var inbox = As(new ApprovalsController(db, TestDb.Settings()), db, Dir, AppRoles.Director, "BGĐ");
        var vm = Assert.IsType<ApprovalInboxViewModel>(Assert.IsType<ViewResult>(await inbox.Index()).Model);
        Assert.Single(vm.DirectAwards);

        Assert.IsType<RedirectToActionResult>(await Da(db, Dir).Decide(d.Id, true, null, null));
        Assert.Equal(DirectAwardStatus.Approved, (await db.DirectAwards.AsNoTracking().SingleAsync()).Status);
        Assert.True(await db.PurchaseOrders.AnyAsync(p => p.DirectAwardId == d.Id));               // duyệt bước cuối → sinh PO như Giám đốc duyệt
        Assert.Contains(await LogAsync(db, DocType.DirectAward), a => a.StartsWith("Duyệt bước 2/2"));

        // người ngoài luồng, không thuộc mua hàng: không mở được
        db.Users.Add(new AppUser { Id = 99, Username = "u99", FullName = "Ngoài", Role = AppRoles.Requester, Department = Tech, IsActive = true, PasswordHash = "x" }); await db.SaveChangesAsync();
        Assert.IsType<ForbidResult>(await As(new DirectAwardsController(db, TestDb.Settings()), db, 99, AppRoles.Requester, Tech).Details(d.Id));
    }

    [Fact]
    public async Task Direct_award_rejected_in_the_flow_returns_to_draft_and_without_a_flow_the_director_decides()
    {
        var db = await DbAsync(DocType.DirectAward, Step(1, "Kế toán trưởng", Role(AppRoles.Accountant)), Step(2, "Giám đốc", Role(AppRoles.Director)));
        var d = await AwardAsync(db);
        await new ApprovalFlowService(db).StartAsync(DocType.DirectAward, d.Id, d.CompanyId, Buyer, Tech, new HashSet<int>(), d.NegotiatedGrandTotal); await db.SaveChangesAsync();
        Assert.IsType<RedirectToActionResult>(await Da(db, Acc).Decide(d.Id, false, "Thiếu báo giá", null));
        Assert.Equal(DirectAwardStatus.Draft, (await db.DirectAwards.AsNoTracking().SingleAsync()).Status);
        Assert.False(await new ApprovalFlowService(db).IsRunningAsync(DocType.DirectAward, d.Id));

        var db2 = await DbAsync(DocType.DirectAward);
        var d2 = await AwardAsync(db2);
        Assert.IsType<ForbidResult>(await Da(db2, Acc).Decide(d2.Id, true, null, null));
        Assert.IsType<ForbidResult>(await Da(db2, Buyer).Decide(d2.Id, true, null, null));            // người lập không tự duyệt
        Assert.IsType<RedirectToActionResult>(await Da(db2, Dir).Decide(d2.Id, true, null, null));
        Assert.Equal(DirectAwardStatus.Approved, (await db2.DirectAwards.AsNoTracking().SingleAsync()).Status);
    }

    // ------------------------------------------------------------------ kế hoạch mua sắm
    private static PlansController Plans(EProcDbContext db, int user) => As(new PlansController(db, TestDb.Settings()), db, user, RoleOf(user), DeptOf(user));
    private static PlanForm PlanVm(decimal price) => new() { Year = DateTime.Today.Year + 1, Lines = { new LineInput { Description = "Máy tính", Unit = "bộ", Quantity = 2, Price = price, Quarter = 1 } } };

    [Fact]
    public async Task Plan_submitted_by_the_head_skips_the_head_step_and_follows_the_rest_of_the_flow()
    {
        var db = await DbAsync(DocType.Plan, Step(1, "Trưởng bộ phận", ApprovalFlowRules.Dept), Step(2, "Kế toán trưởng", Role(AppRoles.Accountant)), Step(3, "Giám đốc", Role(AppRoles.Director), min: 100_000_000));
        Assert.IsType<RedirectToActionResult>(await Plans(db, Head).Save(PlanVm(10_000_000), submit: true));
        var p = await db.ProcurementPlans.AsNoTracking().SingleAsync();
        Assert.Equal(PlanStatus.Submitted, p.Status);
        var log = await LogAsync(db, DocType.Plan);
        Assert.Contains(log, a => a.StartsWith("Trình duyệt theo luồng"));
        Assert.Contains(log, a => a == "Tự động duyệt bước Trưởng bộ phận");                       // người trình là trưởng bộ phận

        var acc = Plans(db, Acc);
        Assert.IsType<ViewResult>(await acc.Details(p.Id));                                     // kế toán (phòng khác) mở được kế hoạch mình duyệt
        Assert.True((bool)acc.ViewBag.CanDecide);
        Assert.IsType<ForbidResult>(await Plans(db, Dir).Decide(p.Id, true, null));              // 20 triệu: không tới bước Giám đốc
        Assert.IsType<RedirectToActionResult>(await Plans(db, Acc).Decide(p.Id, true, null));
        var done = await db.ProcurementPlans.AsNoTracking().SingleAsync();
        Assert.Equal(PlanStatus.Approved, done.Status); Assert.Equal(Acc, done.ApprovedById);
    }

    [Fact]
    public async Task Plan_without_a_matching_flow_waits_for_the_director()
    {
        var db = await DbAsync(DocType.Plan, Step(1, "Kế toán trưởng", Role(AppRoles.Accountant), min: 500_000_000)); // không bước nào áp dụng
        await Plans(db, Head).Save(PlanVm(10_000_000), submit: true);
        var p = await db.ProcurementPlans.AsNoTracking().SingleAsync();
        Assert.False(await new ApprovalFlowService(db).IsRunningAsync(DocType.Plan, p.Id));
        Assert.Contains(await LogAsync(db, DocType.Plan), a => a == "Trình Giám đốc duyệt kế hoạch mua sắm");
        Assert.IsType<ForbidResult>(await Plans(db, Acc).Details(p.Id));
        Assert.IsType<ForbidResult>(await Plans(db, Acc).Decide(p.Id, true, null));
        await Plans(db, Dir).Decide(p.Id, false, "Bổ sung báo giá");
        Assert.Equal(PlanStatus.Returned, (await db.ProcurementPlans.AsNoTracking().SingleAsync()).Status);
    }

    // ------------------------------------------------------------------ kế hoạch lựa chọn NCC
    [Fact]
    public async Task Selection_plan_waits_for_each_flow_step_before_approving_its_packages()
    {
        var db = await DbAsync(DocType.SelectionPlan, Step(1, "Kế toán trưởng", Role(AppRoles.Accountant)), Step(2, "Giám đốc", Role(AppRoles.Director)));
        var plan = new SelectionPlan { Number = "KH-1", Title = "KHLCNT quý 1", CreatedById = Buyer, CreatedAt = DateTime.Now, Status = SelectionPlanStatus.Submitted, SubmittedAt = DateTime.Now };
        db.SelectionPlans.Add(plan); await db.SaveChangesAsync();
        var pk = new ProcurementPackage { Number = "G-1", Title = "Gói 1", Budget = 300_000_000, BuyerId = Buyer, Status = PackageStatus.InPlan, SelectionPlanId = plan.Id, Method = ProcurementMethod.CompetitiveQuotation };
        db.ProcurementPackages.Add(pk); await db.SaveChangesAsync();
        await new ApprovalFlowService(db).StartAsync(DocType.SelectionPlan, plan.Id, plan.CompanyId, Buyer, "Phòng Mua hàng", new HashSet<int>(), pk.Budget); await db.SaveChangesAsync();

        SelectionPlansController Sp(int user) => As(new SelectionPlansController(db, TestDb.Settings()), db, user, RoleOf(user), DeptOf(user));
        Assert.IsType<ViewResult>(await Sp(Acc).Details(plan.Id));
        Assert.IsType<RedirectToActionResult>(await Sp(Acc).Decide(plan.Id, true, null, null));
        Assert.Equal(PackageStatus.InPlan, (await db.ProcurementPackages.AsNoTracking().SingleAsync()).Status);   // còn chờ Giám đốc
        Assert.IsType<RedirectToActionResult>(await Sp(Dir).Decide(plan.Id, true, null, null));
        Assert.Equal(SelectionPlanStatus.Approved, (await db.SelectionPlans.AsNoTracking().SingleAsync()).Status);
        Assert.Equal(PackageStatus.Approved, (await db.ProcurementPackages.AsNoTracking().SingleAsync()).Status);
    }
}

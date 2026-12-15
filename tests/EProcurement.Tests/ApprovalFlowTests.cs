using System.Security.Claims;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Tests;

/// <summary>Luồng duyệt cấu hình được: chọn luồng, nhiều cấp, song song, từ chối và trình lại, ủy quyền, chuyển cấp</summary>
public class ApprovalFlowTests
{
    private const string IT = "Phòng CNTT", HC = "Phòng Hành chính";
    private const int Req = 1, HeadIt = 2, HeadHc = 3, Dir = 4, Acc = 5, Cto = 6, Adm = 7, Buyer = 8, Acc2 = 9;
    private static readonly IReadOnlySet<int> NoCat = new HashSet<int>();
    private static string R(string role) => ApprovalFlowRules.Role(role);

    private static async Task<EProcDbContext> Db()
    {
        var db = new EProcDbContext(new DbContextOptionsBuilder<EProcDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        void U(int id, string role, string dept) => db.Users.Add(new AppUser { Id = id, Username = "u" + id, FullName = "User " + id, Role = role, Department = dept, IsActive = true });
        U(Req, AppRoles.Requester, IT); U(HeadIt, AppRoles.Approver, IT); U(HeadHc, AppRoles.Approver, HC); U(Dir, AppRoles.Director, "BGĐ"); U(Acc, AppRoles.Accountant, "KT"); U(Acc2, AppRoles.Accountant, "KT"); U(Cto, AppRoles.Requester, "Khối"); U(Adm, AppRoles.Admin, IT); U(Buyer, AppRoles.Buyer, "MH");
        await db.SaveChangesAsync();
        return db;
    }

    private static ClaimsPrincipal P(int id, string role, string dept) => new(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, id.ToString()), new Claim(ClaimTypes.Role, role), new Claim(ClaimsExtensions.DepartmentClaim, dept) }, "test"));
    private static readonly ClaimsPrincipal PHeadIt = P(HeadIt, AppRoles.Approver, IT), PHeadHc = P(HeadHc, AppRoles.Approver, HC), PDir = P(Dir, AppRoles.Director, "BGĐ"), PAcc = P(Acc, AppRoles.Accountant, "KT"), PAdm = P(Adm, AppRoles.Admin, IT), PReq = P(Req, AppRoles.Requester, IT), PCto = P(Cto, AppRoles.Requester, "Khối");

    private static ApprovalFlowStep S(int order, string name, string approver, bool all = true, decimal min = 0, int sla = 0, string? esc = null) => new() { Order = order, Name = name, Approver = approver, RequireAll = all, MinAmount = min, SlaHours = sla, EscalateTo = esc };
    private static ApprovalFlow F(params ApprovalFlowStep[] steps) => new() { Name = "Luồng", DocumentType = DocType.PR, IsActive = true, SkipWeekend = false, Steps = steps.ToList() };

    private static async Task<(EProcDbContext Db, ApprovalFlowService Svc, FlowStart Start)> Run(ApprovalFlow f, decimal amount = 100, int owner = Req, DocType type = DocType.PR, string? directorReason = null, Action<EProcDbContext>? seed = null)
    {
        var db = await Db(); seed?.Invoke(db); f.DocumentType = type; db.ApprovalFlows.Add(f); await db.SaveChangesAsync();
        var svc = new ApprovalFlowService(db);
        var start = await svc.StartAsync(type, 10, 1, owner, IT, NoCat, amount, directorReason);
        await db.SaveChangesAsync();
        return (db, svc, start!);
    }

    private static async Task<FlowDecision> Decide(EProcDbContext db, ApprovalFlowService svc, ClaimsPrincipal u, bool ok = true, string? note = null, DocType type = DocType.PR)
    { var d = await svc.DecideAsync(u, type, 10, ok, note); await db.SaveChangesAsync(); return d; }

    // ------------------------------------------------------------------ chọn luồng
    [Fact]
    public void Most_specific_flow_wins()
    {
        var any = F(S(1, "a", "dept")); any.Id = 1;
        var dept = F(S(1, "a", "dept")); dept.Id = 2; dept.Department = IT;
        var cat = F(S(1, "a", "dept")); cat.Id = 3; cat.CategoryId = 9;
        var high = F(S(1, "a", "dept")); high.Id = 4; high.MinAmount = 1000;
        ApprovalFlow? Pick(string d, decimal amt, params int[] c) => ApprovalFlowRules.Pick(new[] { any, dept, cat, high }, DocType.PR, 1, d, c.ToHashSet(), amt);
        Assert.Equal(1, Pick(HC, 5)!.Id); Assert.Equal(2, Pick(IT, 5)!.Id); Assert.Equal(3, Pick(IT, 5, 9)!.Id); Assert.Equal(4, Pick(HC, 1000)!.Id);
        Assert.Null(ApprovalFlowRules.Pick(new[] { any }, DocType.PO, 1, IT, NoCat, 5));
        any.IsActive = false; Assert.Null(ApprovalFlowRules.Pick(new[] { any }, DocType.PR, 1, HC, NoCat, 5));
        var range = F(S(1, "a", "dept")); range.MinAmount = 10; range.MaxAmount = 20; range.CompanyId = 2;
        Assert.Null(ApprovalFlowRules.Pick(new[] { range }, DocType.PR, 1, IT, NoCat, 15)); // pháp nhân khác
        range.CompanyId = 0; Assert.NotNull(ApprovalFlowRules.Pick(new[] { range }, DocType.PR, 1, IT, NoCat, 10)); Assert.Null(ApprovalFlowRules.Pick(new[] { range }, DocType.PR, 1, IT, NoCat, 20));
    }

    [Fact]
    public async Task Category_of_a_child_group_matches_the_parent_group()
    {
        using var db = await Db();
        db.Categories.AddRange(new Category { Id = 1, Code = "CNTT", Name = "CNTT" }, new Category { Id = 2, Code = "LAP", Name = "Laptop", ParentId = 1 });
        db.Items.Add(new Item { Id = 5, Code = "x", Name = "x", Unit = "c", CategoryId = 2 }); await db.SaveChangesAsync();
        Assert.Equal(new[] { 1, 2 }, (await new ApprovalFlowService(db).CategoriesAsync(new int?[] { 5, null })).OrderBy(x => x));
    }

    [Fact]
    public async Task No_matching_flow_falls_back_to_default_rules()
    {
        using var db = await Db();
        Assert.Null(await new ApprovalFlowService(db).StartAsync(DocType.PR, 10, 1, Req, IT, NoCat, 100));
        Assert.Empty(db.ApprovalTasks);
    }

    // ------------------------------------------------------------------ chạy luồng
    [Fact]
    public async Task Steps_run_in_order_and_only_the_right_person_can_decide()
    {
        var (db, svc, start) = await Run(F(S(1, "TBP", "dept"), S(2, "Kế toán", R(AppRoles.Accountant)), S(3, "Giám đốc", R(AppRoles.Director), min: 1000)), amount: 500);
        Assert.False(start.Completed);
        Assert.Equal(2, await db.ApprovalTasks.CountAsync()); // bước Giám đốc chỉ áp dụng trên 1000
        Assert.False(await svc.CanDecideAsync(PAcc, DocType.PR, 10)); Assert.False(await svc.CanDecideAsync(PHeadHc, DocType.PR, 10)); Assert.False(await svc.CanDecideAsync(PReq, DocType.PR, 10));
        Assert.Equal(new[] { 10 }, await svc.PendingIdsAsync(PHeadIt, DocType.PR)); Assert.Empty(await svc.PendingIdsAsync(PAcc, DocType.PR));
        Assert.NotNull((await Decide(db, svc, PAcc)).Error);

        var d = await Decide(db, svc, PHeadIt); Assert.Equal(FlowOutcome.Pending, d.Outcome); Assert.Equal("Duyệt bước 1/2: TBP", d.Action);
        Assert.Equal("2/2 · Kế toán", (await svc.StepTextAsync(DocType.PR, new[] { 10 }))[10]);
        Assert.True(await ApprovalFlowService.IsApproverOfAsync(db, PAcc, DocType.PR, 10)); Assert.False(await ApprovalFlowService.IsApproverOfAsync(db, PDir, DocType.PR, 10));
        Assert.Equal(FlowOutcome.Approved, (await Decide(db, svc, PAcc)).Outcome);
        Assert.NotNull((await Decide(db, svc, PAcc)).Error);
        Assert.True(await ApprovalFlowService.IsApproverOfAsync(db, PHeadIt, DocType.PR, 10)); // duyệt xong vẫn xem lại được
    }

    [Fact]
    public async Task Parallel_all_waits_for_everyone()
    {
        var (db, svc, _) = await Run(F(S(1, "Kế toán", R(AppRoles.Accountant)), S(1, "Giám đốc", R(AppRoles.Director)), S(2, "Khối", ApprovalFlowRules.User(Cto))));
        Assert.Equal(FlowOutcome.Pending, (await Decide(db, svc, PDir)).Outcome);
        Assert.False(await svc.CanDecideAsync(PCto, DocType.PR, 10));
        Assert.Equal(FlowOutcome.Pending, (await Decide(db, svc, PAcc)).Outcome);
        Assert.Equal(FlowOutcome.Approved, (await Decide(db, svc, PCto)).Outcome);
    }

    [Fact]
    public async Task Parallel_any_moves_on_after_one_approval()
    {
        var (db, svc, _) = await Run(F(S(1, "Kế toán", R(AppRoles.Accountant), all: false), S(1, "Giám đốc", R(AppRoles.Director), all: false)));
        Assert.Equal(FlowOutcome.Approved, (await Decide(db, svc, PAcc)).Outcome);
        Assert.Equal(ApprovalTaskStatus.Skipped, (await db.ApprovalTasks.SingleAsync(t => t.Name == "Giám đốc")).Status);
    }

    [Fact]
    public async Task Rejection_needs_a_reason_stops_the_round_and_resubmission_starts_over()
    {
        var (db, svc, _) = await Run(F(S(1, "TBP", "dept"), S(2, "Giám đốc", R(AppRoles.Director))));
        await Decide(db, svc, PHeadIt);
        Assert.NotNull((await Decide(db, svc, PDir, ok: false)).Error);
        Assert.Equal(FlowOutcome.Rejected, (await Decide(db, svc, PDir, ok: false, note: "đắt")).Outcome);
        Assert.Empty(await svc.PendingIdsAsync(PAdm, DocType.PR));
        await svc.StartAsync(DocType.PR, 10, 1, Req, IT, NoCat, 100); await db.SaveChangesAsync();
        var line = await svc.TimelineAsync(DocType.PR, 10);
        Assert.All(line, t => Assert.Equal(2, t.Round)); Assert.Equal(ApprovalTaskStatus.Pending, line[0].Status);
    }

    [Fact]
    public async Task Editing_the_flow_does_not_touch_documents_in_progress()
    {
        var (db, svc, _) = await Run(F(S(1, "TBP", "dept")));
        db.ApprovalFlowSteps.RemoveRange(db.ApprovalFlowSteps); db.ApprovalFlows.RemoveRange(db.ApprovalFlows); await db.SaveChangesAsync();
        Assert.Equal(FlowOutcome.Approved, (await Decide(db, svc, PHeadIt)).Outcome);
    }

    [Fact]
    public async Task Requester_who_holds_the_level_skips_it_like_the_default_rule()
    {
        var f = F(S(1, "TBP", "dept"), S(2, "Giám đốc", R(AppRoles.Director)));
        var (db, _, start) = await Run(f, owner: HeadIt);
        Assert.False(start.Completed); Assert.Equal("Giám đốc", (await db.ApprovalTasks.SingleAsync(t => t.Status == ApprovalTaskStatus.Pending)).Name);
        var (_, _, dir) = await Run(F(S(1, "TBP", "dept"), S(2, "Giám đốc", R(AppRoles.Director))), owner: Dir);
        Assert.True(dir.Completed);
        // đơn hàng: người lập không bao giờ được bỏ qua bước
        var (db3, svc3, po) = await Run(F(S(1, "Mua hàng", R(AppRoles.Buyer))), owner: Buyer, type: DocType.PO);
        Assert.False(po.Completed); Assert.False(await svc3.CanDecideAsync(P(Buyer, AppRoles.Buyer, "MH"), DocType.PO, 10));
        Assert.True(await svc3.CanDecideAsync(PAdm, DocType.PO, 10)); db3.Dispose();
    }

    [Fact]
    public async Task Order_over_ceiling_always_gets_a_director_step()
    {
        var (db, svc, _) = await Run(F(S(1, "Kế toán", R(AppRoles.Accountant))), owner: Buyer, type: DocType.PO, directorReason: "vượt giá trần");
        Assert.Equal(FlowOutcome.Pending, (await Decide(db, svc, PAcc, type: DocType.PO)).Outcome);
        Assert.Equal(FlowOutcome.Approved, (await Decide(db, svc, PDir, type: DocType.PO)).Outcome);
    }

    [Fact]
    public async Task Parent_manager_is_resolved_from_the_org_tree()
    {
        var (db, svc, _) = await Run(F(S(1, "Cấp trên", "parent")), seed: db => db.OrgUnits.AddRange(
            new OrgUnit { Id = 1, CompanyId = 1, Code = "K", Name = "Khối", ManagerId = Cto, IsActive = true }, new OrgUnit { Id = 2, CompanyId = 1, Code = "T", Name = "Trung gian", ParentId = 1, IsActive = true }, new OrgUnit { Id = 3, CompanyId = 1, Code = "IT", Name = IT, ParentId = 2, IsActive = true }));
        Assert.True(await svc.CanDecideAsync(PCto, DocType.PR, 10)); Assert.False(await svc.CanDecideAsync(PHeadIt, DocType.PR, 10)); db.Dispose();
    }

    [Fact]
    public async Task Delegate_decides_for_a_named_approver_and_the_log_says_so()
    {
        var (db, svc, _) = await Run(F(S(1, "Duyệt riêng", ApprovalFlowRules.User(Dir))), seed: d => d.ApprovalDelegations.Add(new ApprovalDelegation { FromUserId = Dir, ToUserId = HeadHc, StartDate = DateTime.Today, EndDate = DateTime.Today.AddDays(1), Reason = "x", CreatedById = Dir }));
        Assert.Contains(HeadHc, await ApprovalActors.NotifyAsync(db, await db.ApprovalTasks.SingleAsync()));
        var d = await Decide(db, svc, PHeadHc); Assert.Equal(FlowOutcome.Approved, d.Outcome); Assert.Contains("ủy quyền", d.Comment);
    }

    [Fact]
    public async Task Admin_can_step_in_and_the_log_says_so()
    {
        var (db, svc, _) = await Run(F(S(1, "TBP", "dept")));
        Assert.Contains("Quản trị duyệt thay", (await Decide(db, svc, PAdm)).Comment);
    }

    // ------------------------------------------------------------------ chuyển cấp
    [Fact]
    public async Task Overdue_step_is_escalated_once_and_both_can_decide()
    {
        var (db, svc, _) = await Run(F(S(1, "TBP", "dept", sla: 24, esc: R(AppRoles.Director))));
        Assert.Empty(await svc.EscalateDueAsync(DateTime.Now.AddHours(23)));
        Assert.False(await svc.CanDecideAsync(PDir, DocType.PR, 10));
        Assert.Single(await svc.EscalateDueAsync(DateTime.Now.AddHours(25)));
        Assert.Empty(await svc.EscalateDueAsync(DateTime.Now.AddHours(26)));
        Assert.True(await svc.CanDecideAsync(PDir, DocType.PR, 10)); Assert.True(await svc.CanDecideAsync(PHeadIt, DocType.PR, 10));
        Assert.Equal(new[] { HeadIt, Dir }, (await ApprovalActors.NotifyAsync(db, await db.ApprovalTasks.SingleAsync())).OrderBy(x => x));
        Assert.Contains("chuyển cấp", (await db.ApprovalHistories.SingleAsync()).Action);
        Assert.Equal(FlowOutcome.Approved, (await Decide(db, svc, PDir)).Outcome);
    }

    [Fact]
    public async Task Step_without_anyone_is_escalated_immediately_or_reported_to_admins()
    {
        var (db, svc, start) = await Run(F(S(1, "TBP", "dept", sla: 24, esc: R(AppRoles.Director))), seed: d => d.Users.Single(u => u.Id == HeadIt).IsActive = false);
        Assert.Contains(start.Logs, l => l.Action.Contains("chuyển cấp")); Assert.True(await svc.CanDecideAsync(PDir, DocType.PR, 10)); db.Dispose();
        var (db2, _, _) = await Run(F(S(1, "TBP", "dept")), seed: d => d.Users.Single(u => u.Id == HeadIt).IsActive = false);
        Assert.Equal(new[] { Adm }, await ApprovalActors.NotifyAsync(db2, await db2.ApprovalTasks.SingleAsync()));
    }

    [Fact]
    public void Deadline_can_skip_weekends()
    {
        var fri = new DateTime(2026, 12, 18, 16, 0, 0); // thứ Sáu
        Assert.Equal(fri.AddHours(24), ApprovalFlowRules.DueAt(fri, 24, false));
        Assert.Equal(new DateTime(2026, 12, 21, 16, 0, 0), ApprovalFlowRules.DueAt(fri, 24, true));
        Assert.Equal(new DateTime(2026, 12, 21, 8, 0, 0), ApprovalFlowRules.DueAt(new DateTime(2026, 12, 19, 10, 0, 0), 8, true)); // gửi thứ Bảy: tính từ 0h thứ Hai
        Assert.Equal(fri.AddHours(4), ApprovalFlowRules.DueAt(fri, 4, true));
    }

    [Fact]
    public void Configuration_mistakes_are_reported()
    {
        Assert.Empty(ApprovalFlowRules.Validate(F(S(1, "a", "dept", sla: 8, esc: R(AppRoles.Director)))));
        Assert.NotEmpty(ApprovalFlowRules.Validate(F()));
        Assert.NotEmpty(ApprovalFlowRules.Validate(F(S(1, "a", "role:Admin"))));
        Assert.NotEmpty(ApprovalFlowRules.Validate(F(S(1, "a", "dept", esc: R(AppRoles.Director))))); // chuyển cấp mà không có hạn
        Assert.NotEmpty(ApprovalFlowRules.Validate(F(S(1, "a", "dept", sla: 8, esc: "dept"))));
        var bad = F(S(1, "a", "dept")); bad.MinAmount = 10; bad.MaxAmount = 10; Assert.NotEmpty(ApprovalFlowRules.Validate(bad));
    }

    // ------------------------------------------------------------------ danh sách chờ duyệt
    [Fact]
    public async Task Orders_in_a_flow_leave_the_directors_default_queue()
    {
        using var db = await Db();
        foreach (var id in new[] { 1, 2 }) db.PurchaseOrders.Add(new PurchaseOrder { Id = id, CompanyId = 1, Number = "PO" + id, VendorId = 1, BuyerId = Buyer, Status = PoStatus.PendingApproval });
        db.ApprovalTasks.Add(new ApprovalTask { CompanyId = 1, DocumentType = DocType.PO, DocumentId = 2, Approver = R(AppRoles.Accountant), OwnerId = Buyer, Status = ApprovalTaskStatus.Pending, ActivatedAt = DateTime.Now, Order = 1, Name = "KT" });
        await db.SaveChangesAsync(); var svc = new ApprovalFlowService(db);
        async Task<List<int>> Q(ClaimsPrincipal u) => await ApprovalRules.PendingOrders(db.PurchaseOrders, db, u, await svc.PendingIdsAsync(u, DocType.PO)).Select(p => p.Id).OrderBy(i => i).ToListAsync();
        Assert.Equal(new[] { 1 }, await Q(PDir)); Assert.Equal(new[] { 2 }, await Q(PAcc)); Assert.Equal(new[] { 1, 2 }, await Q(PAdm)); Assert.Empty(await Q(PReq));
        var po2 = await db.PurchaseOrders.FirstAsync(p => p.Id == 2); Assert.False(await svc.CanDecideOrderAsync(po2, PDir)); Assert.True(await svc.CanDecideOrderAsync(po2, PAcc));
    }

    [Fact]
    public void Requester_never_sees_department_requests_in_the_queue()
    {
        var all = new[] { new PurchaseRequest { Id = 1, Status = PrStatus.Submitted, Department = IT, RequesterId = 99 } }.AsQueryable();
        Assert.Empty(ApprovalRules.PendingRequests(all, PReq)); Assert.Single(ApprovalRules.PendingRequests(all, PHeadIt));
    }
}

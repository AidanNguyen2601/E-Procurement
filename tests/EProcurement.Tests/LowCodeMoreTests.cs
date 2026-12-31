using System.Security.Claims;
using EProcurement.Web.Controllers;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Infrastructure.Reporting;
using EProcurement.Web.Models.Entities;
using EProcurement.Web.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EProcurement.Tests;

/// <summary>Tiến độ từng bước chào giá cạnh tranh, trường tùy biến trên danh sách / báo cáo / điện thoại / thiết kế form, luồng duyệt đề nghị thanh toán</summary>
public class LowCodeMoreTests
{
    private class NoTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private static T As<T>(T c, EProcDbContext db, int user, string role, string dept = "Phòng Mua hàng") where T : Controller
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, user.ToString()), new Claim(ClaimTypes.Role, role), new Claim(ClaimsExtensions.DepartmentClaim, dept) }, "t")) };
        http.RequestServices = TestServices.Create(db);
        c.ControllerContext = new ControllerContext { HttpContext = http }; c.TempData = new TempDataDictionary(http, new NoTempData());
        return c;
    }

    private static readonly DateTime Day0 = new(2026, 3, 2);

    // ------------------------------------------------------------------ tiến độ từng bước chào giá cạnh tranh
    private static RfqStepFacts Facts(DateTime? published = null, bool bafo = false, DateTime? bafoOpened = null, DateTime? proposed = null, DateTime? awarded = null, DateTime? ordered = null) =>
        new(published, bafo, bafoOpened, proposed, awarded, ordered, ProcessSteps.NoRecords);

    private static Rfq R(RfqStatus st) => new() { Id = 1, Number = "RFQ-1", Title = "Chào giá", Status = st, CreatedAt = Day0, IssueDate = Day0, Deadline = Day0.AddDays(10) };

    [Fact]
    public void Rfq_steps_follow_publication_deadline_opening_bafo_award_and_order()
    {
        var s = new StepSettings();
        var draft = RfqSteps.Compute(R(RfqStatus.Draft), s, Facts(), Day0.AddDays(1));
        Assert.Equal(StepProcess.Prepare, draft.Current!.Key);
        Assert.Equal(Day0.AddDays(3), draft.Current.Planned);
        Assert.Equal(Day0.AddDays(10), draft.Rows.Single(x => x.Key == StepProcess.Quotes).Planned);    // theo hạn nộp báo giá
        Assert.Equal(StepState.Skipped, draft.Rows.Single(x => x.Key == StepProcess.Bafo).State);        // chưa mời chào giá cuối

        var open = R(RfqStatus.Open);
        var waiting = RfqSteps.Compute(open, s, Facts(published: Day0.AddDays(2)), Day0.AddDays(5));
        Assert.Equal(StepProcess.Quotes, waiting.Current!.Key); Assert.False(waiting.Overdue);
        var late = RfqSteps.Compute(open, s, Facts(published: Day0.AddDays(2)), Day0.AddDays(13));
        Assert.Equal(StepProcess.Open, late.Current!.Key); Assert.Equal(2, late.Current.DaysLate);       // hạn mở = hạn nộp + 1 ngày

        var opened = R(RfqStatus.Opened); opened.OpenedAt = Day0.AddDays(11);
        var eval = RfqSteps.Compute(opened, s, Facts(published: Day0.AddDays(2)), Day0.AddDays(12));
        Assert.Equal(StepProcess.Evaluate, eval.Current!.Key); Assert.Equal(Day0.AddDays(14), eval.Current.Planned);
        var bafo = RfqSteps.Compute(opened, s, Facts(published: Day0.AddDays(2), bafo: true), Day0.AddDays(12));
        Assert.Equal(StepProcess.Bafo, bafo.Current!.Key); Assert.Equal(Day0.AddDays(16), bafo.Current.Planned);

        var awarded = R(RfqStatus.Awarded); awarded.OpenedAt = Day0.AddDays(11);
        var order = RfqSteps.Compute(awarded, s, Facts(published: Day0.AddDays(2), proposed: Day0.AddDays(14), awarded: Day0.AddDays(15)), Day0.AddDays(16));
        Assert.Equal(StepProcess.Order, order.Current!.Key); Assert.Equal(Day0.AddDays(18), order.Current.Planned);
        Assert.True(RfqSteps.Compute(awarded, s, Facts(published: Day0.AddDays(2), proposed: Day0.AddDays(14), awarded: Day0.AddDays(15), ordered: Day0.AddDays(17)), Day0.AddDays(20)).Finished);
        // kết quả bị Giám đốc trả lại: RFQ về Opened → bước đánh giá chưa xong dù đã từng đề xuất
        Assert.Equal(StepProcess.Evaluate, RfqSteps.Compute(opened, s, Facts(published: Day0.AddDays(2), proposed: Day0.AddDays(14)), Day0.AddDays(15)).Current!.Key);
        // tắt bước chào giá cuối: không hiện kể cả khi có mời
        var off = new StepSettings(); off.Steps.Add(new StepDef { Key = StepProcess.Bafo, Enabled = false });
        Assert.DoesNotContain(RfqSteps.Compute(opened, off, Facts(published: Day0.AddDays(2), bafo: true), Day0.AddDays(12)).Rows, x => x.Key == StepProcess.Bafo);
    }

    [Fact]
    public async Task Rfq_step_facts_come_from_history_and_orders_and_buyer_can_update_a_step()
    {
        var db = TestDb.Create(); var (u, v, _, _, _, _) = TestDb.Seed(db);
        var r = new Rfq { Number = "RFQ-9", Title = "Mua máy in", BuyerId = u.Id, Status = RfqStatus.Awarded, CreatedAt = Day0, IssueDate = Day0, Deadline = Day0.AddDays(7), OpenedAt = Day0.AddDays(8) };
        db.Rfqs.Add(r); await db.SaveChangesAsync();
        db.ApprovalHistories.AddRange(
            new ApprovalHistory { DocumentType = DocType.RFQ, DocumentId = r.Id, Action = RfqLogActions.Publish, UserId = u.Id, CreatedAt = Day0.AddDays(1) },
            new ApprovalHistory { DocumentType = DocType.RFQ, DocumentId = r.Id, Action = "Đề xuất NCC trúng: NCC thử (hạng 1, 1 đ gồm VAT)", UserId = u.Id, CreatedAt = Day0.AddDays(10) },
            new ApprovalHistory { DocumentType = DocType.RFQ, DocumentId = r.Id, Action = "Giám đốc duyệt kết quả", UserId = u.Id, CreatedAt = Day0.AddDays(11) });
        db.PurchaseOrders.Add(new PurchaseOrder { Number = "PO-9", VendorId = v.Id, BuyerId = u.Id, RfqId = r.Id, Status = PoStatus.Approved, CreatedAt = Day0.AddDays(12), OrderDate = Day0.AddDays(12), DeliveryDate = Day0.AddDays(20) });
        await db.SaveChangesAsync();
        var res = Assert.Single(await RfqSteps.ComputeAsync(db, new StepSettings(), db.Rfqs, Day0.AddDays(13)));
        Assert.True(res.Finished);
        Assert.Equal(Day0.AddDays(1), res.Rows.Single(x => x.Key == StepProcess.Prepare).CompletedAt);
        Assert.Equal(Day0.AddDays(10), res.Rows.Single(x => x.Key == StepProcess.Evaluate).CompletedAt);
        Assert.Equal(Day0.AddDays(11), res.Rows.Single(x => x.Key == StepProcess.Award).CompletedAt);
        Assert.Equal(Day0.AddDays(12), res.Rows.Single(x => x.Key == StepProcess.Order).CompletedAt);

        var open = new Rfq { Number = "RFQ-10", Title = "Mua giấy", BuyerId = u.Id, Status = RfqStatus.Open, CreatedAt = DateTime.Today.AddDays(-2), IssueDate = DateTime.Today, Deadline = DateTime.Today.AddDays(5) };
        db.Rfqs.Add(open); await db.SaveChangesAsync();
        var ctl = As(new RfqsController(db, TestDb.Settings()), db, u.Id, AppRoles.Buyer);
        await ctl.SetStep(open.Id, StepProcess.Evaluate, DateTime.Today.AddDays(9), false, null, false, "Chờ tổ đánh giá");
        await ctl.SetStep(open.Id, StepProcess.Quotes, DateTime.Today.AddDays(9), false, null, false, null);
        Assert.Contains("hạn nộp báo giá", ctl.TempData["Error"]!.ToString());
        var rec = await db.ProcessStepRecords.SingleAsync(x => x.DocumentType == DocType.RFQ && x.DocumentId == open.Id);
        Assert.Equal(DateTime.Today.AddDays(9), rec.PlannedDate); Assert.Equal("Chờ tổ đánh giá", rec.Note);
        var page = Assert.IsType<ViewResult>(await ctl.Steps("open", null, null));
        Assert.Contains(((List<StepResult>)page.Model!), x => x.Id == open.Id && x.Rows.Single(r => r.Key == StepProcess.Evaluate).PlannedOverridden);
    }

    // ------------------------------------------------------------------ trường tùy biến trên danh sách
    private static async Task<(EProcDbContext Db, CustomField Code, CustomField Amount, CustomField Flag, CustomField Due, List<int> Ids)> ListSetup()
    {
        var db = TestDb.Create(); var (u, _, _, _, _, _) = TestDb.Seed(db);
        var ids = new List<int>();
        for (var i = 1; i <= 4; i++) { var p = new ProcurementPackage { Number = "GM-" + i, Title = "Gói " + i, BuyerId = u.Id, Status = PackageStatus.Draft }; db.ProcurementPackages.Add(p); await db.SaveChangesAsync(); ids.Add(p.Id); }
        CustomField F(string label, CustomFieldType t) => new() { Target = CustomFieldTarget.Package, Label = label, Type = t, ShowInList = t != CustomFieldType.Date, CreatedById = u.Id };
        var code = F("Mã dự án", CustomFieldType.Text); var amount = F("Vốn đối ứng", CustomFieldType.Number); var flag = F("Ưu tiên", CustomFieldType.Checkbox); var due = F("Hạn giải ngân", CustomFieldType.Date);
        db.CustomFields.AddRange(code, amount, flag, due); await db.SaveChangesAsync();
        void V(CustomField f, int i, string v) => db.CustomFieldValues.Add(new CustomFieldValue { FieldId = f.Id, Target = CustomFieldTarget.Package, RecordId = ids[i], Value = v });
        V(code, 0, "DA-01 Nhà xưởng"); V(code, 1, "da-02"); V(code, 2, "KH-03");
        V(amount, 0, "100"); V(amount, 1, "250.5"); V(amount, 2, "1000");
        V(flag, 0, "true"); V(flag, 2, "true");
        V(due, 0, "2026-01-15"); V(due, 1, "2026-06-30");
        await db.SaveChangesAsync();
        return (db, code, amount, flag, due, ids);
    }

    private static async Task<List<int>> Filter(EProcDbContext db, CustomField f, string? v, string? to = null)
    {
        var l = await CustomFieldList.LoadAsync(db, CustomFieldTarget.Package, f.Id.ToString(), v, to);
        return (await l.Apply(db.ProcurementPackages.AsQueryable(), p => p.Id).Select(p => p.Id).ToListAsync()).OrderBy(x => x).ToList();
    }

    [Fact]
    public async Task List_filter_matches_text_number_range_dates_and_yes_no()
    {
        var (db, code, amount, flag, due, ids) = await ListSetup();
        Assert.Equal(new[] { ids[0], ids[1] }, await Filter(db, code, "DA-0"));                 // chứa, không phân biệt hoa thường
        Assert.Equal(new[] { ids[1], ids[2] }, await Filter(db, amount, "200", null));
        Assert.Equal(new[] { ids[0], ids[1] }, await Filter(db, amount, null, "300"));
        Assert.Equal(new[] { ids[1] }, await Filter(db, due, "2026-03-01", "2026-12-31"));
        Assert.Equal(new[] { ids[0], ids[2] }, await Filter(db, flag, "true"));
        Assert.Equal(new[] { ids[1], ids[3] }, await Filter(db, flag, "false"));                // gồm cả gói chưa nhập
        Assert.Equal(ids, await Filter(db, code, null));                                           // chọn trường mà chưa nhập giá trị: không lọc
        var list = await CustomFieldList.LoadAsync(db, CustomFieldTarget.Package, null, null, null);
        Assert.Null(list.MatchIds);
        Assert.Equal(new[] { "Mã dự án", "Vốn đối ứng", "Ưu tiên" }, list.Columns.Select(c => c.Label));
        await list.LoadValuesAsync(db, ids.Take(2));
        Assert.Equal("da-02", list.Cell(code, ids[1])); Assert.Equal("Có", list.Cell(flag, ids[0])); Assert.Equal("", list.Cell(flag, ids[1]));
        Assert.Equal("", list.Cell(code, ids[2]));                                                 // dòng không nằm trong trang đang hiện
    }

    [Fact]
    public async Task Package_list_page_applies_the_custom_filter()
    {
        var (db, code, _, _, _, ids) = await ListSetup();
        var ctl = As(new PackagesController(db, TestDb.Settings()), db, 1, AppRoles.Buyer);
        ctl.HttpContext.Request.QueryString = new QueryString($"?cf={code.Id}&cfv=KH");
        var view = Assert.IsType<ViewResult>(await ctl.Index(null, null, null, null, null));
        var model = ((IEnumerable<ProcurementPackage>)view.Model!).ToList();
        Assert.Equal(new[] { ids[2] }, model.Select(p => p.Id));
        Assert.Equal("KH-03", ((CustomFieldList)ctl.ViewBag.Cf).Cell(code, ids[2]));
    }

    // ------------------------------------------------------------------ báo cáo động
    [Fact]
    public void Report_datasets_get_custom_fields_as_joined_columns()
    {
        var fields = new List<CustomField>
        {
            new() { Id = 7, Target = CustomFieldTarget.PurchaseRequest, Label = "Mã dự án", Type = CustomFieldType.Text },
            new() { Id = 8, Target = CustomFieldTarget.PurchaseRequest, Label = "Vốn", Type = CustomFieldType.Number, IsActive = false },
            new() { Id = 9, Target = CustomFieldTarget.Vendor, Label = "Hạng", Type = CustomFieldType.Select, Options = "A\nB" },
        };
        var sets = CustomReportFields.With(DynamicReports.Datasets, fields);
        var pr = DynamicReports.Dataset("purchase_requests", sets)!;
        Assert.Equal(new[] { "cf_7", "cf_8" }, pr.Fields.Where(f => f.Key.StartsWith("cf_")).Select(f => f.Key));
        Assert.EndsWith("ngừng dùng", pr.Field("cf_8")!.Label);
        Assert.Equal(FieldType.Number, pr.Field("cf_8")!.Type);
        var po = DynamicReports.Dataset("po_lines", sets)!;
        Assert.Equal("Hạng (NCC)", po.Field("cf_9")!.Label);
        Assert.Equal(DynamicReports.Dataset("purchase_requests")!.Fields.Count, DynamicReports.Datasets.Single(d => d.Key == "purchase_requests").Fields.Count);   // danh mục cố định không đổi
        var design = new ReportDesign { Dataset = "po_lines", Columns = { new DesignColumn { Field = "cf_9" }, new DesignColumn { Field = "amount", Agg = "sum" } }, Filters = { new DesignFilter { Field = "cf_7", Op = "contains", Value = "DA" } } };
        Assert.Empty(DynamicReports.Validate(design, sets));
        Assert.NotEmpty(DynamicReports.Validate(design));                                        // không có trường tùy biến thì cột không hợp lệ
        var b = DynamicReports.Build(design, sets: sets, companyId: 3);
        Assert.Contains("LEFT JOIN CustomFieldValues cf9 ON cf9.FieldId = 9 AND cf9.RecordId = v.Id", b.Sql);
        Assert.Contains("cf7.RecordId = pr.Id", b.Sql);
        Assert.Contains("GROUP BY", b.Sql);
        foreach (var f in sets.SelectMany(d => d.Fields)) Assert.DoesNotContain("SELECT", f.Sql);   // gộp nhóm được (không truy vấn con)
    }

    // ------------------------------------------------------------------ thiết kế form kéo thả
    [Fact]
    public async Task Form_designer_saves_order_width_section_and_list_visibility()
    {
        var db = TestDb.Create(); var (u, _, _, _, _, _) = TestDb.Seed(db);
        CustomField F(string l, int order, bool active = true) => new() { Target = CustomFieldTarget.Contract, Label = l, Type = CustomFieldType.Text, SortOrder = order, IsActive = active, CreatedById = u.Id };
        var a = F("A", 1); var b = F("B", 2); var c = F("C", 3); var old = F("Cũ", 4, active: false);
        db.CustomFields.AddRange(a, b, c, old); await db.SaveChangesAsync();
        var ctl = As(new CustomFieldsController(db, TestDb.Settings()), db, u.Id, AppRoles.Admin);
        var view = Assert.IsType<ViewResult>(await ctl.Designer(CustomFieldTarget.Contract));
        Assert.Equal(3, ((List<CustomField>)view.Model!).Count);                                  // chỉ trường đang dùng
        var layout = System.Text.Json.JsonSerializer.Serialize(new object[]
        {
            new { id = c.Id, width = 12, section = " Bảo lãnh ", showInList = true },
            new { id = a.Id, width = 5, section = (string?)null, showInList = false },
            new { id = b.Id, width = 6, section = "Bảo lãnh", showInList = true },
        });
        Assert.IsType<RedirectToActionResult>(await ctl.SaveLayout(CustomFieldTarget.Contract, layout));
        var all = await db.CustomFields.AsNoTracking().OrderBy(f => f.SortOrder).ToListAsync();
        Assert.Equal(new[] { "C", "A", "B", "Cũ" }, all.Select(f => f.Label));
        Assert.Equal((12, "Bảo lãnh", true), (all[0].Width, all[0].Section, all[0].ShowInList));
        Assert.Equal(4, all[1].Width);                                                             // độ rộng lạ: giữ mặc định
        Assert.IsType<BadRequestResult>(await ctl.SaveLayout(CustomFieldTarget.Contract, "không phải json"));
    }

    // ------------------------------------------------------------------ ứng dụng điện thoại
    [Fact]
    public async Task Mobile_values_are_validated_and_saved_with_the_request()
    {
        var db = TestDb.Create(); var (u, _, _, _, _, _) = TestDb.Seed(db);
        var code = new CustomField { Target = CustomFieldTarget.PurchaseRequest, Label = "Mã dự án", Type = CustomFieldType.Text, IsRequired = true, CreatedById = u.Id };
        var amount = new CustomField { Target = CustomFieldTarget.PurchaseRequest, Label = "Vốn", Type = CustomFieldType.Number, CreatedById = u.Id };
        db.CustomFields.AddRange(code, amount); await db.SaveChangesAsync();
        PrFormViewModel Vm() => new() { Title = "Mua máy chiếu", NeededDate = DateTime.Today.AddDays(20), Lines = { new LineInput { Description = "Máy chiếu", Unit = "Cái", Quantity = 1, Price = 15_000_000 } } };
        var missing = As(new PurchaseRequestsController(db, TestDb.Settings()), db, u.Id, AppRoles.Buyer);
        missing.UseMobileCustomFields(new Dictionary<int, string?> { [amount.Id] = "12,5" });
        await missing.Save(Vm());
        Assert.False(missing.ModelState.IsValid);
        Assert.False(await db.PurchaseRequests.AnyAsync());
        var ok = As(new PurchaseRequestsController(db, TestDb.Settings()), db, u.Id, AppRoles.Buyer);
        ok.UseMobileCustomFields(new Dictionary<int, string?> { [code.Id] = " DA-09 ", [amount.Id] = "12.5" });
        Assert.IsType<RedirectToActionResult>(await ok.Save(Vm()));
        var pr = await db.PurchaseRequests.SingleAsync();
        Assert.Equal(new Dictionary<int, string> { [code.Id] = "DA-09", [amount.Id] = "12.5" }, await CustomFieldStore.ValuesAsync(db, CustomFieldTarget.PurchaseRequest, pr.Id));
        var defs = (await CustomFieldStore.DefsAsync(db, CustomFieldTarget.PurchaseRequest)).Select(CustomFieldStore.ForMobile).ToList();
        Assert.Contains("\"type\":\"number\"", System.Text.Json.JsonSerializer.Serialize(defs));
    }

    // ------------------------------------------------------------------ luồng duyệt đề nghị thanh toán
    private const int Buyer = 11, Acc = 12, Dir = 13, Head = 14;

    private static async Task<(EProcDbContext Db, Payment Pay)> PaymentSetup(bool flow, bool headStep = false)
    {
        var db = TestDb.Create();
        foreach (var (id, role, dept) in new[] { (Buyer, AppRoles.Buyer, "Phòng Mua hàng"), (Acc, AppRoles.Accountant, "Kế toán"), (Dir, AppRoles.Director, "BGĐ"), (Head, AppRoles.Approver, "Phòng Mua hàng") })
            db.Users.Add(new AppUser { Id = id, Username = "u" + id, FullName = "User " + id, Role = role, Department = dept, IsActive = true, PasswordHash = "x" });
        var v = new Vendor { Code = "N1", Name = "NCC 1", TaxCode = "0100000001", Status = VendorStatus.Approved, PaymentTerms = "30 ngày" };
        db.Vendors.Add(v); await db.SaveChangesAsync();
        if (flow)
        {
            var f = new ApprovalFlow { CompanyId = 1, Name = "Thanh toán 2 cấp", DocumentType = DocType.Payment, IsActive = true, SkipWeekend = false };
            f.Steps.Add(new ApprovalFlowStep { Order = 1, Name = headStep ? "Trưởng phòng" : "Kế toán trưởng", Approver = headStep ? ApprovalFlowRules.User(Head) : ApprovalFlowRules.Role(AppRoles.Accountant) });
            f.Steps.Add(new ApprovalFlowStep { Order = 2, Name = "Giám đốc", Approver = ApprovalFlowRules.Role(AppRoles.Director) });
            db.ApprovalFlows.Add(f);
        }
        var p = new Payment { CompanyId = 1, Number = "TT-1", Type = PaymentType.Invoice, VendorId = v.Id, Amount = 50_000_000, NetAmount = 50_000_000, Status = PaymentStatus.Requested, RequestedById = Buyer };
        db.Payments.Add(p); await db.SaveChangesAsync();
        if (flow) { await new ApprovalFlowService(db).StartAsync(DocType.Payment, p.Id, 1, Buyer, "Phòng Mua hàng", new HashSet<int>(), p.NetAmount); await db.SaveChangesAsync(); }
        return (db, p);
    }

    private static PaymentsController Pay(EProcDbContext db, int user, string role, string dept = "") => As(new PaymentsController(db, TestDb.Settings()), db, user, role, dept);

    [Fact]
    public void Payment_flows_are_allowed_in_flow_settings()
    {
        Assert.DoesNotContain(ApprovalFlowRules.Validate(new ApprovalFlow { Name = "TT", DocumentType = DocType.Payment, Steps = { new ApprovalFlowStep { Order = 1, Name = "GĐ", Approver = ApprovalFlowRules.Role(AppRoles.Director) } } }),
            e => e.Contains("chưa áp dụng"));
        Assert.Contains(ApprovalFlowRules.Validate(new ApprovalFlow { Name = "HĐ", DocumentType = DocType.Contract, Steps = { new ApprovalFlowStep { Order = 1, Name = "GĐ", Approver = ApprovalFlowRules.Role(AppRoles.Director) } } }),
            e => e.Contains("chưa áp dụng"));
    }

    [Fact]
    public async Task Payment_follows_the_configured_flow_step_by_step()
    {
        var (db, p) = await PaymentSetup(flow: true);
        // Giám đốc chưa tới lượt
        Assert.IsType<ForbidResult>(await Pay(db, Dir, AppRoles.Director).Decide(p.Id, true, null));
        var acc = Pay(db, Acc, AppRoles.Accountant);
        Assert.IsType<RedirectToActionResult>(await acc.Decide(p.Id, true, "Chứng từ đủ"));
        Assert.Equal(PaymentStatus.Requested, (await db.Payments.AsNoTracking().SingleAsync()).Status);
        Assert.Contains(await db.ApprovalHistories.Where(h => h.DocumentType == DocType.Payment).Select(h => h.Action).ToListAsync(), a => a.StartsWith("Duyệt bước 1/2"));
        var dir = Pay(db, Dir, AppRoles.Director);
        Assert.IsType<RedirectToActionResult>(await dir.Decide(p.Id, true, null));
        var done = await db.Payments.AsNoTracking().SingleAsync();
        Assert.Equal(PaymentStatus.Approved, done.Status); Assert.Equal(Dir, done.ApprovedById);
        Assert.False(await new ApprovalFlowService(db).IsRunningAsync(DocType.Payment, p.Id));
    }

    [Fact]
    public async Task Rejecting_in_the_flow_rejects_the_payment_and_without_a_flow_only_the_director_decides()
    {
        var (db, p) = await PaymentSetup(flow: true);
        var acc = Pay(db, Acc, AppRoles.Accountant);
        await acc.Decide(p.Id, false, null);
        Assert.NotNull(acc.TempData["Error"]);                                                    // từ chối phải có lý do
        await acc.Decide(p.Id, false, "Thiếu biên bản nghiệm thu");
        Assert.Equal(PaymentStatus.Rejected, (await db.Payments.AsNoTracking().SingleAsync()).Status);

        var (db2, p2) = await PaymentSetup(flow: false);
        Assert.IsType<ForbidResult>(await Pay(db2, Acc, AppRoles.Accountant).Decide(p2.Id, true, null));
        Assert.IsType<RedirectToActionResult>(await Pay(db2, Dir, AppRoles.Director).Decide(p2.Id, true, null));
        Assert.Equal(PaymentStatus.Approved, (await db2.Payments.AsNoTracking().SingleAsync()).Status);
    }

    [Fact]
    public async Task A_flow_approver_outside_finance_can_open_and_decide_only_their_payment()
    {
        var (db, p) = await PaymentSetup(flow: true, headStep: true);
        var head = Pay(db, Head, AppRoles.Approver, "Phòng Mua hàng");
        var view = Assert.IsType<ViewResult>(await head.Details(p.Id));
        Assert.True((bool)head.ViewBag.CanDecide);
        Assert.IsType<RedirectToActionResult>(await head.Decide(p.Id, true, null));
        db.Payments.Add(new Payment { CompanyId = 1, Number = "TT-2", Type = PaymentType.Invoice, VendorId = p.VendorId, Amount = 1, NetAmount = 1, Status = PaymentStatus.Requested, RequestedById = Buyer });
        await db.SaveChangesAsync();
        var other = await db.Payments.SingleAsync(x => x.Number == "TT-2");
        Assert.IsType<ForbidResult>(await Pay(db, Head, AppRoles.Approver, "Phòng Mua hàng").Details(other.Id));
    }
}

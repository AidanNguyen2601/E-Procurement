using System.Security.Claims;
using EProcurement.Web.Controllers;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EProcurement.Tests;

/// <summary>Bộ tiêu chí mẫu theo lĩnh vực của gói, tiến độ từng bước của gói thầu</summary>
public class CriteriaFieldsAndStepsTests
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

    private static CriteriaSet Set(string name, CriteriaKind kind, params string[] fields)
    {
        var s = new CriteriaSet { Name = name, Kind = kind, CreatedById = 1 };
        foreach (var f in fields) s.Fields.Add(new CriteriaSetField { Field = f });
        s.Items.Add(new CriteriaItem { Name = "Tiêu chí " + name, MaxScore = 10, SortOrder = 1 });
        return s;
    }

    // ------------------------------------------------------------------ tiêu chí theo lĩnh vực
    [Fact]
    public void Sets_for_the_package_field_come_first_then_general_then_other_fields()
    {
        var works = Set("B Xây lắp", CriteriaKind.TenderTechnical, "Xây lắp");
        var general = Set("A Chung", CriteriaKind.TenderTechnical);
        var goods = Set("C Hàng hóa", CriteriaKind.TenderTechnical, "Hàng hóa");
        var mixed = Set("D Hỗn hợp", CriteriaKind.TenderTechnical, "Hỗn hợp", "Xây lắp");
        var fields = new[] { "Xây lắp" };
        Assert.Equal(new[] { "B Xây lắp", "D Hỗn hợp", "A Chung", "C Hàng hóa" }, CriteriaTemplates.Order(new[] { goods, general, mixed, works }, fields).Select(s => s.Name));
        Assert.Equal(0, CriteriaTemplates.Rank(mixed, fields));
        Assert.Equal(1, CriteriaTemplates.Rank(general, fields));
        Assert.Equal(2, CriteriaTemplates.Rank(goods, fields));
        Assert.Equal(0, CriteriaTemplates.Rank(works, new[] { "xây LẮP" }));   // không phân biệt hoa thường
    }

    [Fact]
    public void Only_a_set_of_the_package_field_is_prefilled_never_a_general_or_other_field_set()
    {
        var general = Set("Chung", CriteriaKind.TenderQualification);
        var works = Set("Năng lực xây lắp", CriteriaKind.TenderQualification, "Xây lắp");
        var inactive = Set("A cũ", CriteriaKind.TenderQualification, "Xây lắp"); inactive.IsActive = false;
        var sets = new[] { general, works, inactive };
        Assert.Same(works, CriteriaTemplates.Best(sets, CriteriaKind.TenderQualification, new[] { "Xây lắp" }));
        Assert.Null(CriteriaTemplates.Best(sets, CriteriaKind.TenderQualification, new[] { "Dịch vụ tư vấn" }));
        Assert.Null(CriteriaTemplates.Best(sets, CriteriaKind.TenderQualification, Array.Empty<string>()));
        Assert.Null(CriteriaTemplates.Best(sets, CriteriaKind.TenderTechnical, new[] { "Xây lắp" }));
    }

    [Fact]
    public async Task Field_template_sets_are_seeded_once_and_not_brought_back_after_deletion()
    {
        var db = TestDb.Create(); TestDb.Seed(db);
        await CriteriaSeed.EnsureAsync(db);
        var sets = await db.CriteriaSets.Include(s => s.Fields).Include(s => s.Items).ToListAsync();
        var works = sets.Single(s => s.Name == "Kỹ thuật – Xây lắp");
        Assert.Equal(new[] { "Hỗn hợp", "Xây lắp" }, works.Fields.Select(f => f.Field).OrderBy(f => f));
        Assert.Equal(100, works.Items.Sum(i => i.MaxScore));
        Assert.Contains(sets, s => s.Kind == CriteriaKind.TenderFinancial && s.Fields.Any(f => f.Field == "Dịch vụ tư vấn"));
        foreach (var field in new[] { "Hàng hóa", "Xây lắp", "Dịch vụ tư vấn", "Dịch vụ phi tư vấn" })
            Assert.NotNull(CriteriaTemplates.Best(sets, CriteriaKind.TenderTechnical, new[] { field }));
        Assert.Contains("Hàng hóa", sets.Single(s => s.Name == "Năng lực, kinh nghiệm – gói mua sắm hàng hóa").Fields.Select(f => f.Field));
        db.CriteriaItems.RemoveRange(works.Items); db.CriteriaSetFields.RemoveRange(works.Fields); db.CriteriaSets.Remove(works); await db.SaveChangesAsync();
        var count = await db.CriteriaSets.CountAsync();
        await CriteriaSeed.EnsureAsync(db);
        Assert.Equal(count, await db.CriteriaSets.CountAsync());
        Assert.DoesNotContain(await db.CriteriaSets.Select(s => s.Name).ToListAsync(), n => n == "Kỹ thuật – Xây lắp");
    }

    [Fact]
    public async Task Criteria_set_saves_fields_and_the_picker_ranks_them_for_the_package()
    {
        var db = TestDb.Create(); var (u, _, _, _, _, _) = TestDb.Seed(db);
        var ctl = As(new CriteriaSetsController(db), db, u.Id, AppRoles.Buyer);
        await ctl.Save(new CriteriaSetsController.CriteriaForm { Name = "Tài chính tư vấn", Kind = CriteriaKind.TenderFinancial, Fields = { "Dịch vụ tư vấn", " dịch vụ tư vấn " }, Items = { new CriteriaItem { Name = "Điểm giá" } } });
        await ctl.Save(new CriteriaSetsController.CriteriaForm { Name = "Tài chính chung", Kind = CriteriaKind.TenderFinancial, Items = { new CriteriaItem { Name = "Giá đánh giá" } } });
        var saved = await db.CriteriaSets.Include(s => s.Fields).SingleAsync(s => s.Name == "Tài chính tư vấn");
        Assert.Equal("Dịch vụ tư vấn", Assert.Single(saved.Fields).Field);        // trùng không phân biệt hoa thường, đã bỏ khoảng trắng
        var json = Assert.IsType<JsonResult>(await ctl.Pick("TenderFinancial", "Dịch vụ tư vấn"));
        var items = System.Text.Json.JsonSerializer.SerializeToElement(json.Value).EnumerateArray().Select(e => (Name: e.GetProperty("Name").GetString(), Match: e.GetProperty("Match").GetInt32())).ToList();
        Assert.Equal(("Tài chính tư vấn", 0), items[0]);
        Assert.Equal(("Tài chính chung", 1), items[1]);
        // sửa: bỏ lĩnh vực → thành bộ chung
        await ctl.Save(new CriteriaSetsController.CriteriaForm { Id = saved.Id, Name = saved.Name, Kind = CriteriaKind.TenderFinancial, Items = { new CriteriaItem { Name = "Điểm giá" } } });
        Assert.False(await db.CriteriaSetFields.AnyAsync(f => f.CriteriaSetId == saved.Id));
        await ctl.Delete(saved.Id);
        Assert.False(await db.CriteriaSets.AnyAsync(s => s.Id == saved.Id));
    }

    [Fact]
    public async Task Creating_a_tender_prefills_technical_qualification_and_financial_criteria_of_the_package_field()
    {
        var db = TestDb.Create(); var (u, _, _, _, laptop, _) = TestDb.Seed(db);
        await CriteriaSeed.EnsureAsync(db);
        var pr = new PurchaseRequest { Number = "PR-X", Title = "Cải tạo nhà xưởng", RequesterId = u.Id, Department = "Phòng Mua hàng", Status = PrStatus.Processing, Method = ProcurementMethod.OpenTender, Purpose = "Cải tạo mái", EstimatedTotal = 9_000_000_000 };
        pr.Lines.Add(new PurchaseRequestLine { ItemId = laptop.Id, Description = "Hạng mục", Unit = "Gói", Quantity = 1, EstimatedPrice = 9_000_000_000, Amount = 9_000_000_000, SortOrder = 1 });
        var p = new ProcurementPackage { Number = "GM-X", Title = "Cải tạo nhà xưởng", BuyerId = u.Id, Status = PackageStatus.Approved, Method = ProcurementMethod.OpenTender, Budget = 9_000_000_000, Field = "Xây lắp" };
        p.PurchaseRequests.Add(pr); db.ProcurementPackages.Add(p); await db.SaveChangesAsync();
        var ctl = As(new TendersController(db, TestDb.Settings()), db, u.Id, AppRoles.Buyer);
        var vm = Assert.IsType<EProcurement.Web.ViewModels.TenderFormViewModel>(Assert.IsType<ViewResult>(await ctl.Create(null, p.Id)).Model);
        Assert.StartsWith("Cải tạo mái", vm.TechnicalRequirements);                     // mục đích đề nghị giữ ở đầu
        Assert.Contains("Giải pháp kỹ thuật, biện pháp thi công (25 điểm)", vm.TechnicalRequirements);
        Assert.Contains("Hợp đồng tương tự (bắt buộc", vm.QualificationCriteria);
        Assert.Contains("Sửa lỗi số học", vm.FinancialCriteria);
        Assert.Equal(3, ((List<string>)ctl.ViewBag.CriteriaLoaded).Count);
        Assert.Equal("Xây lắp", (string)ctl.ViewBag.CriteriaFields);
        // gói tư vấn: tài chính theo kết hợp kỹ thuật và giá
        p.Field = "Dịch vụ tư vấn"; await db.SaveChangesAsync();
        vm = (EProcurement.Web.ViewModels.TenderFormViewModel)((ViewResult)await ctl.Create(null, p.Id)).Model!;
        Assert.Contains("Điểm tổng hợp", vm.FinancialCriteria);
    }

    // ------------------------------------------------------------------ tiến độ từng bước
    private static readonly DateTime Day0 = new(2026, 3, 2);

    private static TenderStepFacts Facts(DateTime? submitted = null, DateTime? proposed = null, DateTime? awarded = null, DateTime? negotiated = null, DateTime? appraised = null,
        bool hasAppraisal = false, bool pendingComplaint = false, DateTime? signed = null, Dictionary<string, ProcessStepRecord>? recs = null) =>
        new(submitted, proposed, awarded, negotiated, appraised, hasAppraisal, pendingComplaint, signed, recs ?? new());

    private static Tender T(TenderStatus st) => new() { Id = 1, Number = "TD-1", Title = "Gói thử", Status = st, CreatedAt = Day0, ClosingAt = Day0.AddDays(30).AddHours(9) };

    [Fact]
    public void Draft_tender_is_on_its_first_step_with_due_date_from_creation_and_later_steps_cascade()
    {
        var r = TenderSteps.Compute(T(TenderStatus.Draft), new StepSettings(), Facts(), 5, Day0.AddDays(2));
        Assert.Equal(StepProcess.Prepare, r.Current!.Key);
        Assert.Equal(Day0.AddDays(7), r.Current.Planned);
        Assert.False(r.Overdue);
        Assert.Equal(Day0.AddDays(10), r.Rows.Single(x => x.Key == StepProcess.Approve).Planned);
        Assert.Equal(Day0.AddDays(30), r.Rows.Single(x => x.Key == StepProcess.Bidding).Planned);      // theo thời điểm đóng thầu
        Assert.All(r.Rows.Skip(1), x => Assert.Equal(StepState.Pending, x.State));
        var late = TenderSteps.Compute(T(TenderStatus.Draft), new StepSettings(), Facts(), 5, Day0.AddDays(12));
        Assert.True(late.Overdue); Assert.Equal(5, late.Current!.DaysLate);
        // trễ hôm nay: bước sau tính từ hôm nay
        Assert.Equal(Day0.AddDays(15), late.Rows.Single(x => x.Key == StepProcess.Approve).Planned);
    }

    [Fact]
    public void Completed_steps_use_actual_dates_record_lateness_and_appraisal_is_skipped_when_not_used()
    {
        var t = T(TenderStatus.Awarded);
        t.PublishedAt = Day0.AddDays(12); t.OpenedAt = Day0.AddDays(30).AddHours(10); t.ComplaintDeadline = Day0.AddDays(60);
        var r = TenderSteps.Compute(t, new StepSettings(), Facts(submitted: Day0.AddDays(9), negotiated: Day0.AddDays(42), proposed: Day0.AddDays(45), awarded: Day0.AddDays(55)), 5, Day0.AddDays(56));
        var prepare = r.Rows.Single(x => x.Key == StepProcess.Prepare);
        Assert.Equal(StepState.Done, prepare.State); Assert.Equal(2, prepare.DaysLate);          // hạn ngày 7, xong ngày 9
        var approve = r.Rows.Single(x => x.Key == StepProcess.Approve);
        Assert.Equal(Day0.AddDays(12), approve.Planned); Assert.Equal(0, approve.DaysLate);    // tính từ ngày trình thực tế (9) + 3
        Assert.Equal(StepState.Done, r.Rows.Single(x => x.Key == StepProcess.Evaluate).State);
        Assert.Equal(StepState.Skipped, r.Rows.Single(x => x.Key == StepProcess.Appraise).State);
        Assert.Equal(StepProcess.Complaint, r.Current!.Key);
        Assert.Equal(Day0.AddDays(60), r.Current.Planned);
        // hết hạn kiến nghị, không còn kiến nghị chờ → sang bước ký hợp đồng (hạn = hạn kiến nghị + 7)
        var after = TenderSteps.Compute(t, new StepSettings(), Facts(submitted: Day0.AddDays(9), negotiated: Day0.AddDays(42), proposed: Day0.AddDays(45), awarded: Day0.AddDays(55)), 5, Day0.AddDays(61));
        Assert.Equal(StepProcess.Contract, after.Current!.Key); Assert.Equal(Day0.AddDays(67), after.Current.Planned);
        var pending = TenderSteps.Compute(t, new StepSettings(), Facts(submitted: Day0.AddDays(9), proposed: Day0.AddDays(45), awarded: Day0.AddDays(55), pendingComplaint: true), 5, Day0.AddDays(61));
        Assert.Equal(StepProcess.Complaint, pending.Current!.Key);
    }

    [Fact]
    public void Returned_result_is_not_counted_as_done_and_cancelled_tender_keeps_only_evidenced_steps()
    {
        var t = T(TenderStatus.Opened); t.PublishedAt = Day0.AddDays(10); t.OpenedAt = Day0.AddDays(30);
        // đã trình kết quả nhưng bị trả lại (trạng thái về Opened)
        var r = TenderSteps.Compute(t, new StepSettings(), Facts(submitted: Day0.AddDays(8), proposed: Day0.AddDays(40)), 5, Day0.AddDays(41));
        Assert.Equal(StepProcess.Evaluate, r.Current!.Key);
        var c = T(TenderStatus.Cancelled); c.PublishedAt = Day0.AddDays(10);
        var rc = TenderSteps.Compute(c, new StepSettings(), Facts(submitted: Day0.AddDays(8)), 5, Day0.AddDays(20));
        Assert.True(rc.Cancelled); Assert.Null(rc.Current); Assert.False(rc.Overdue);
        Assert.Equal(2, rc.DoneCount);
    }

    [Fact]
    public void Custom_steps_overrides_and_disabled_optional_steps_shape_the_timeline()
    {
        var settings = new StepSettings();
        settings.Steps.Add(new StepDef { Key = StepProcess.Negotiate, Enabled = false });
        settings.Steps.Add(new StepDef { Key = StepProcess.Prepare, Days = 5 });
        settings.Steps.Add(new StepDef { Key = "c-legal", Name = "Xin ý kiến pháp chế", Days = 2, Custom = true, After = StepProcess.Prepare });
        settings.Steps.Add(new StepDef { Key = "c-orphan", Name = "Bước lạc", Days = 1, Custom = true, After = "khong-co" });
        var ordered = settings.Ordered(StepProcess.Tender);
        Assert.Equal("c-legal", ordered[1].Key);
        Assert.Equal("c-orphan", ordered[ordered.FindIndex(d => d.Key == StepProcess.Contract) - 1].Key);
        Assert.NotEmpty(StepSettings.Validate(StepProcess.Tender, settings.Steps));                       // bước lạc: chưa chọn bước đứng trước
        var t = T(TenderStatus.Draft);
        var recs = new Dictionary<string, ProcessStepRecord> { ["c-legal"] = new() { StepKey = "c-legal", CompletedAt = Day0.AddDays(3) }, [StepProcess.Approve] = new() { StepKey = StepProcess.Approve, PlannedDate = Day0.AddDays(20), Note = "Chờ họp" } };
        // bước bổ sung đã xong nhưng bước trước chưa xong vẫn hiện xong; bước hiện tại là bước đầu chưa xong
        var r = TenderSteps.Compute(t, settings, Facts(recs: recs), 5, Day0.AddDays(4));
        Assert.Equal(StepProcess.Prepare, r.Current!.Key);
        Assert.Equal(StepState.Done, r.Rows.Single(x => x.Key == "c-legal").State);
        var approve = r.Rows.Single(x => x.Key == StepProcess.Approve);
        Assert.True(approve.PlannedOverridden); Assert.Equal(Day0.AddDays(20), approve.Planned); Assert.Equal("Chờ họp", approve.Note);
        Assert.DoesNotContain(r.Rows, x => x.Key == StepProcess.Negotiate);
        // không có bước đàm phán: đánh giá xong khi trình kết quả
        var o = T(TenderStatus.PendingResultApproval); o.PublishedAt = Day0.AddDays(8); o.OpenedAt = Day0.AddDays(30);
        var ro = TenderSteps.Compute(o, settings, Facts(submitted: Day0.AddDays(5), negotiated: Day0.AddDays(35), proposed: Day0.AddDays(38), hasAppraisal: true), 5, Day0.AddDays(39));
        Assert.Equal(Day0.AddDays(38), ro.Rows.Single(x => x.Key == StepProcess.Evaluate).CompletedAt);
        Assert.Equal(StepProcess.Appraise, ro.Current!.Key);                       // bước bổ sung quên đánh dấu không thành bước hiện tại
        Assert.True(ro.Rows.Single(x => x.Key == "c-legal").Missed);
    }

    [Fact]
    public async Task Step_facts_are_read_from_history_negotiations_appraisals_and_contracts()
    {
        var db = TestDb.Create(); var (u, v, _, _, _, _) = TestDb.Seed(db);
        var t = new Tender { Number = "TD-9", Title = "Gói 9", BuyerId = u.Id, PurchaseRequestId = 1, Status = TenderStatus.Contracted, CreatedAt = Day0, PublishedAt = Day0.AddDays(9), ClosingAt = Day0.AddDays(30), OpenedAt = Day0.AddDays(30), ComplaintDeadline = Day0.AddDays(50) };
        db.Tenders.Add(t); await db.SaveChangesAsync();
        db.ApprovalHistories.AddRange(
            new ApprovalHistory { DocumentType = DocType.Tender, DocumentId = t.Id, Action = TenderLogActions.SubmitPlan, UserId = u.Id, CreatedAt = Day0.AddDays(6) },
            new ApprovalHistory { DocumentType = DocType.Tender, DocumentId = t.Id, Action = TenderLogActions.ProposeResult + ": NCC thử – 1 đ", UserId = u.Id, CreatedAt = Day0.AddDays(41) },
            new ApprovalHistory { DocumentType = DocType.Tender, DocumentId = t.Id, Action = TenderLogActions.ApproveResult, UserId = u.Id, CreatedAt = Day0.AddDays(45) });
        db.TenderAppraisals.Add(new TenderAppraisal { TenderId = t.Id, AppraiserId = u.Id, AssignedById = u.Id, CompletedAt = Day0.AddDays(43), Agree = true });
        db.Contracts.Add(new Contract { Number = "HD-9", Title = "HĐ", TenderId = t.Id, VendorId = v.Id, SignedDate = Day0.AddDays(52), CreatedById = u.Id });
        await db.SaveChangesAsync();
        var r = Assert.Single(await TenderSteps.ComputeAsync(db, new StepSettings(), 5, db.Tenders, Day0.AddDays(60)));
        Assert.True(r.Finished);
        Assert.Equal(Day0.AddDays(6), r.Rows.Single(x => x.Key == StepProcess.Prepare).CompletedAt);
        Assert.Equal(Day0.AddDays(43), r.Rows.Single(x => x.Key == StepProcess.Appraise).CompletedAt);
        Assert.Equal(Day0.AddDays(52), r.Rows.Single(x => x.Key == StepProcess.Contract).CompletedAt);
    }

    [Fact]
    public async Task Buyer_sets_a_due_date_and_completes_a_custom_step_but_cannot_complete_system_steps()
    {
        var db = TestDb.Create(); var (u, _, _, _, _, _) = TestDb.Seed(db);
        var t = new Tender { Number = "TD-2", Title = "Gói 2", BuyerId = u.Id, PurchaseRequestId = 1, Status = TenderStatus.Draft, CreatedAt = DateTime.Today.AddDays(-3), ClosingAt = DateTime.Today.AddDays(20) };
        db.Tenders.Add(t); await db.SaveChangesAsync();
        var ctl = As(new TendersController(db, TestDb.Settings()), db, u.Id, AppRoles.Buyer);
        var store = ctl.HttpContext.RequestServices.GetService(typeof(SettingsStore)) as SettingsStore;
        var s = new StepSettings(); s.Steps.Add(new StepDef { Key = "c-hd", Name = "Họp hội đồng", Days = 2, Custom = true, After = StepProcess.Prepare });
        await store!.SaveAsync(StepProcess.Tender.SettingsKey, s);
        await ctl.SetStep(t.Id, StepProcess.Approve, DateTime.Today.AddDays(5), false, null, false, "Chờ Giám đốc về");
        await ctl.SetStep(t.Id, "c-hd", null, false, DateTime.Today, false, null);
        await ctl.SetStep(t.Id, StepProcess.Prepare, null, false, DateTime.Today, false, null);
        Assert.Contains("tự ghi nhận", ctl.TempData["Error"]!.ToString());
        await ctl.SetStep(t.Id, StepProcess.Bidding, DateTime.Today.AddDays(9), false, null, false, null);
        Assert.Contains("đóng thầu", ctl.TempData["Error"]!.ToString());
        var recs = await db.ProcessStepRecords.Where(r => r.DocumentType == DocType.Tender && r.DocumentId == t.Id).ToListAsync();
        Assert.Equal(DateTime.Today.AddDays(5), recs.Single(r => r.StepKey == StepProcess.Approve).PlannedDate);
        Assert.Equal(DateTime.Today, recs.Single(r => r.StepKey == "c-hd").CompletedAt);
        Assert.Equal(2, recs.Count);
        Assert.Equal(2, await db.ApprovalHistories.CountAsync(h => h.DocumentId == t.Id && h.Action.StartsWith("Cập nhật bước")));
        var view = Assert.IsType<ViewResult>(await ctl.Steps(null, null, null));
        var row = Assert.Single((List<StepResult>)view.Model!);
        Assert.Equal(StepState.Done, row.Rows.Single(x => x.Key == "c-hd").State);
        Assert.True(row.Rows.Single(x => x.Key == StepProcess.Approve).PlannedOverridden);
    }
}

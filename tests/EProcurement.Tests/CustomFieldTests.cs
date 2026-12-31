using System.Security.Claims;
using EProcurement.Web.Controllers;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Primitives;
using Xunit;

namespace EProcurement.Tests;

/// <summary>Trường tùy biến (low-code): định nghĩa, kiểm tra giá trị nhập, lưu theo chứng từ, gỡ cùng dữ liệu mẫu</summary>
public class CustomFieldTests
{
    private class NoTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private static T As<T>(T c, EProcDbContext db, int user, string role, Dictionary<string, StringValues>? form = null) where T : Controller
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, user.ToString()), new Claim(ClaimTypes.Role, role) }, "t")) };
        http.RequestServices = TestServices.Create(db);
        if (form != null) { http.Request.ContentType = "application/x-www-form-urlencoded"; http.Request.Form = new FormCollection(form); }
        c.ControllerContext = new ControllerContext { HttpContext = http }; c.TempData = new TempDataDictionary(http, new NoTempData());
        return c;
    }

    private static CustomField F(CustomFieldType type, bool required = false, string? options = null) => new() { Id = 1, Label = "Trường", Type = type, IsRequired = required, Options = options };

    [Fact]
    public void Values_are_normalized_and_validated_by_type()
    {
        Assert.Equal(("1234.5", (string?)null), CustomFieldStore.Normalize(F(CustomFieldType.Number), "1234.5"));
        Assert.Equal("1234.5", CustomFieldStore.Normalize(F(CustomFieldType.Number), "1.234,5").Value);       // kiểu Việt Nam
        Assert.NotNull(CustomFieldStore.Normalize(F(CustomFieldType.Number), "abc").Error);
        Assert.Equal("2026-05-31", CustomFieldStore.Normalize(F(CustomFieldType.Date), "31/05/2026").Value);
        Assert.NotNull(CustomFieldStore.Normalize(F(CustomFieldType.Date), "31/13/2026").Error);
        Assert.Equal("Vốn ngân sách", CustomFieldStore.Normalize(F(CustomFieldType.Select, options: "Vốn ngân sách\nVốn tự có"), "vốn NGÂN sách").Value);   // lấy đúng chữ của lựa chọn
        Assert.NotNull(CustomFieldStore.Normalize(F(CustomFieldType.Select, options: "A\nB"), "C").Error);
        Assert.Equal(((string?)null, (string?)null), CustomFieldStore.Normalize(F(CustomFieldType.Text), "  "));
        Assert.NotNull(CustomFieldStore.Normalize(F(CustomFieldType.Text, required: true), "  ").Error);
        Assert.NotNull(CustomFieldStore.Normalize(F(CustomFieldType.Text), new string('x', 301)).Error);
        Assert.Equal("true", CustomFieldStore.Normalize(F(CustomFieldType.Checkbox), "true").Value);
        Assert.Null(CustomFieldStore.Normalize(F(CustomFieldType.Checkbox), null).Value);                      // không đánh dấu = không lưu
        Assert.NotNull(CustomFieldStore.Normalize(F(CustomFieldType.Checkbox, required: true), null).Error);
        Assert.Equal("31/05/2026", CustomFieldStore.Display(F(CustomFieldType.Date), "2026-05-31"));
    }

    [Fact]
    public async Task Form_values_are_read_only_when_the_form_carries_the_fields_and_saved_per_record()
    {
        var db = TestDb.Create(); var (u, _, _, _, _, _) = TestDb.Seed(db);
        var code = new CustomField { Target = CustomFieldTarget.Package, Label = "Mã dự án", Type = CustomFieldType.Text, IsRequired = true, CreatedById = u.Id };
        var amount = new CustomField { Target = CustomFieldTarget.Package, Label = "Vốn đối ứng", Type = CustomFieldType.Number, CreatedById = u.Id };
        var old = new CustomField { Target = CustomFieldTarget.Package, Label = "Cũ", Type = CustomFieldType.Text, IsActive = false, CreatedById = u.Id };
        var other = new CustomField { Target = CustomFieldTarget.Contract, Label = "Số HĐ gốc", Type = CustomFieldType.Text, IsRequired = true, CreatedById = u.Id };
        db.CustomFields.AddRange(code, amount, old, other); await db.SaveChangesAsync();
        HttpRequest Req(Dictionary<string, StringValues> f) { var h = new DefaultHttpContext(); h.Request.ContentType = "application/x-www-form-urlencoded"; h.Request.Form = new FormCollection(f); return h.Request; }

        // form không có partial trường tùy biến → bỏ qua, không bắt buộc
        var ms = new ModelStateDictionary();
        Assert.Null(await CustomFieldStore.ReadAsync(db, CustomFieldTarget.Package, Req(new() { ["Title"] = "x" }), ms));
        Assert.True(ms.IsValid);
        // thiếu trường bắt buộc, số sai
        ms = new ModelStateDictionary();
        await CustomFieldStore.ReadAsync(db, CustomFieldTarget.Package, Req(new() { [CustomFieldStore.Marker] = "1", ["cf." + amount.Id] = "nhiều" }), ms);
        Assert.False(ms.IsValid); Assert.Equal(2, ms.ErrorCount);
        // hợp lệ → lưu; trường ngừng dùng / của loại chứng từ khác không bị đụng
        ms = new ModelStateDictionary();
        var input = await CustomFieldStore.ReadAsync(db, CustomFieldTarget.Package, Req(new() { [CustomFieldStore.Marker] = "1", ["cf." + code.Id] = " DA-01 ", ["cf." + amount.Id] = "1500000" }), ms);
        Assert.True(ms.IsValid);
        await input!.SaveAsync(db, 77, u.Id);
        Assert.Equal(new Dictionary<int, string> { [code.Id] = "DA-01", [amount.Id] = "1500000" }, await CustomFieldStore.ValuesAsync(db, CustomFieldTarget.Package, 77));
        Assert.Empty(await CustomFieldStore.ValuesAsync(db, CustomFieldTarget.Package, 78));
        // xóa giá trị không bắt buộc, sửa giá trị còn lại
        input = await CustomFieldStore.ReadAsync(db, CustomFieldTarget.Package, Req(new() { [CustomFieldStore.Marker] = "1", ["cf." + code.Id] = "DA-02", ["cf." + amount.Id] = "" }), new ModelStateDictionary());
        await input!.SaveAsync(db, 77, u.Id);
        Assert.Equal(new Dictionary<int, string> { [code.Id] = "DA-02" }, await CustomFieldStore.ValuesAsync(db, CustomFieldTarget.Package, 77));
    }

    [Fact]
    public async Task Admin_cannot_change_the_type_of_a_field_with_data_and_deleting_it_only_deactivates()
    {
        var db = TestDb.Create(); var (u, _, _, _, _, _) = TestDb.Seed(db);
        var ctl = As(new CustomFieldsController(db, TestDb.Settings()), db, u.Id, AppRoles.Admin);
        Assert.IsType<ViewResult>(await ctl.Save(new CustomField { Target = CustomFieldTarget.Vendor, Label = "Hạng NCC", Type = CustomFieldType.Select, Options = "A" }));   // ít hơn 2 lựa chọn
        ctl.ModelState.Clear();
        Assert.IsType<RedirectToActionResult>(await ctl.Save(new CustomField { Target = CustomFieldTarget.Vendor, Label = "Hạng NCC", Type = CustomFieldType.Select, Options = "A\nB\nB\n C " }));
        var f = await db.CustomFields.SingleAsync();
        Assert.Equal("A\nB\nC", f.Options);
        ctl.ModelState.Clear();
        Assert.IsType<ViewResult>(await ctl.Save(new CustomField { Target = CustomFieldTarget.Vendor, Label = "hạng ncc", Type = CustomFieldType.Text }));   // trùng tên (không phân biệt hoa thường)
        db.CustomFieldValues.Add(new CustomFieldValue { FieldId = f.Id, Target = CustomFieldTarget.Vendor, RecordId = 5, Value = "B" }); await db.SaveChangesAsync();
        ctl.ModelState.Clear();
        Assert.IsType<ViewResult>(await ctl.Save(new CustomField { Id = f.Id, Target = CustomFieldTarget.Vendor, Label = "Hạng NCC", Type = CustomFieldType.Text }));
        ctl.ModelState.Clear();
        Assert.IsType<ViewResult>(await ctl.Save(new CustomField { Id = f.Id, Target = CustomFieldTarget.Vendor, Label = "Hạng NCC", Type = CustomFieldType.Select, Options = "A\nC" }));   // bỏ lựa chọn B đang dùng
        ctl.ModelState.Clear();
        Assert.IsType<RedirectToActionResult>(await ctl.Save(new CustomField { Id = f.Id, Target = CustomFieldTarget.Vendor, Label = "Hạng NCC", Type = CustomFieldType.Select, Options = "A\nB\nD", IsRequired = true, IsActive = true }));
        await ctl.Delete(f.Id);
        var after = await db.CustomFields.SingleAsync();
        Assert.False(after.IsActive);
        Assert.True(await db.CustomFieldValues.AnyAsync());
    }

    [Fact]
    public async Task Vendor_form_requires_and_saves_custom_fields_then_details_show_them()
    {
        var db = TestDb.Create(); var (u, v, it, _, _, _) = TestDb.Seed(db);
        var grade = new CustomField { Target = CustomFieldTarget.Vendor, Label = "Hạng NCC", Type = CustomFieldType.Select, Options = "A\nB", IsRequired = true, CreatedById = u.Id };
        db.CustomFields.Add(grade); await db.SaveChangesAsync();
        Vendor Model() => new() { Id = v.Id, Code = v.Code, Name = v.Name, TaxCode = v.TaxCode, Status = v.Status, PaymentTerms = v.PaymentTerms };
        var missing = As(new VendorsController(db, TestDb.Settings()), db, u.Id, AppRoles.Buyer, new() { [CustomFieldStore.Marker] = "1" });
        Assert.IsType<ViewResult>(await missing.Save(Model(), new List<int> { it.Id }));
        Assert.False(missing.ModelState.IsValid);
        var ok = As(new VendorsController(db, TestDb.Settings()), db, u.Id, AppRoles.Buyer, new() { [CustomFieldStore.Marker] = "1", ["cf." + grade.Id] = "b" });
        Assert.IsType<RedirectToActionResult>(await ok.Save(Model(), new List<int> { it.Id }));
        Assert.Equal("B", (await CustomFieldStore.ValuesAsync(db, CustomFieldTarget.Vendor, v.Id))[grade.Id]);
        // form khác (không có trường tùy biến) gửi lên: giữ nguyên giá trị
        var plain = As(new VendorsController(db, TestDb.Settings()), db, u.Id, AppRoles.Buyer, new() { ["Name"] = v.Name });
        Assert.IsType<RedirectToActionResult>(await plain.Save(Model(), new List<int> { it.Id }));
        Assert.Equal("B", (await CustomFieldStore.ValuesAsync(db, CustomFieldTarget.Vendor, v.Id))[grade.Id]);
    }
}

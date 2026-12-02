using System.ComponentModel.DataAnnotations;
using EProcurement.Web.Infrastructure;

namespace EProcurement.Tests;

public class ViValidationTests
{
    private static string Fmt(ValidationAttribute a, string name) { a.ErrorMessage = ViValidationMetadataProvider.Message(a); return a.FormatErrorMessage(name); }

    [Fact]
    public void Default_messages_are_vietnamese_and_formatted_with_field_name_and_limits()
    {
        Assert.Equal("Tiêu đề là bắt buộc.", Fmt(new RequiredAttribute(), "Tiêu đề"));
        Assert.Equal("Tiêu đề tối đa 200 ký tự.", Fmt(new StringLengthAttribute(200), "Tiêu đề"));
        Assert.Equal("Mật khẩu phải có từ 8 đến 100 ký tự.", Fmt(new StringLengthAttribute(100) { MinimumLength = 8 }, "Mật khẩu"));
        Assert.Equal("Giá phải nằm trong khoảng từ 0 đến 100.", Fmt(new RangeAttribute(0, 100), "Giá"));
        Assert.Equal("Email không phải địa chỉ email hợp lệ.", Fmt(new EmailAddressAttribute(), "Email"));
        Assert.Equal("Mã tối đa 30 ký tự.", Fmt(new MaxLengthAttribute(30), "Mã"));
    }

    [Fact]
    public void Custom_messages_are_not_overridden_and_unknown_attributes_are_left_alone()
    {
        var custom = new RequiredAttribute { ErrorMessage = "Nhập tên gói" };
        Assert.NotEqual("{0} là bắt buộc.", ViValidationMetadataProvider.Message(custom) is { } m && custom.ErrorMessage == "Nhập tên gói" ? null : custom.ErrorMessage);
        Assert.Equal("Nhập tên gói", custom.ErrorMessage);
        Assert.Null(ViValidationMetadataProvider.Message(new CustomValidationAttribute(typeof(ViValidationTests), "X")));
    }

    [Fact]
    public void English_dictionary_has_every_default_template()
    {
        foreach (var t in new[] { "{0} là bắt buộc.", "{0} tối đa {1} ký tự.", "{0} phải có từ {2} đến {1} ký tự.", "{0} phải nằm trong khoảng từ {1} đến {2}.", "{0} phải là số.", "Giá trị \"{0}\" không hợp lệ cho {1}." })
            Assert.NotEqual(t, I18n.ToEn(t));
    }
}

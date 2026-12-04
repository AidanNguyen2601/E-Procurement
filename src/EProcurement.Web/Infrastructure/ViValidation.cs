using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace EProcurement.Web.Infrastructure;

/// <summary>
/// Thông báo kiểm tra dữ liệu mặc định bằng tiếng Việt (có bản Anh trong từ điển). Mặc định của .NET là tiếng Anh nên mọi trường chỉ khai báo
/// [Required] / [StringLength] / [Range]… mà không có ErrorMessage sẽ hiện câu tiếng Anh trên giao diện tiếng Việt.
/// Thông báo tự đặt trên từng trường (ErrorMessage = "…") được giữ nguyên.
/// </summary>
public class ViValidationMetadataProvider : IValidationMetadataProvider
{
    public void CreateValidationMetadata(ValidationMetadataProviderContext context)
    {
        foreach (var meta in context.ValidationMetadata.ValidatorMetadata)
        {
            if (meta is not ValidationAttribute a || !string.IsNullOrEmpty(a.ErrorMessage) || !string.IsNullOrEmpty(a.ErrorMessageResourceName)) continue;
            a.ErrorMessage = Message(a);
        }
    }

    /// <summary>Mẫu thông báo: {0} = tên trường; các tham số sau theo từng loại kiểm tra của .NET</summary>
    public static string? Message(ValidationAttribute a) => a switch
    {
        RequiredAttribute => "{0} là bắt buộc.",
        StringLengthAttribute s => s.MinimumLength > 0 ? "{0} phải có từ {2} đến {1} ký tự." : "{0} tối đa {1} ký tự.",
        MaxLengthAttribute => "{0} tối đa {1} ký tự.",
        MinLengthAttribute => "{0} tối thiểu {1} ký tự.",
        RangeAttribute => "{0} phải nằm trong khoảng từ {1} đến {2}.",
        RegularExpressionAttribute => "{0} không đúng định dạng.",
        EmailAddressAttribute => "{0} không phải địa chỉ email hợp lệ.",
        PhoneAttribute => "{0} không phải số điện thoại hợp lệ.",
        UrlAttribute => "{0} không phải đường dẫn hợp lệ.",
        CompareAttribute => "{0} và {1} không khớp.",
        _ => null
    };

    /// <summary>Thông báo khi dữ liệu gửi lên không đọc được (VD: chữ vào ô số, ngày sai)</summary>
    public static void ConfigureBinding(DefaultModelBindingMessageProvider p)
    {
        p.SetValueMustBeANumberAccessor(n => I18n.T("{0} phải là số.", n));
        p.SetAttemptedValueIsInvalidAccessor((v, n) => I18n.T("Giá trị \"{0}\" không hợp lệ cho {1}.", v, n));
        p.SetValueIsInvalidAccessor(v => I18n.T("Giá trị \"{0}\" không hợp lệ.", v));
        p.SetMissingBindRequiredValueAccessor(n => I18n.T("Thiếu giá trị bắt buộc cho {0}.", n));
        p.SetMissingKeyOrValueAccessor(() => I18n.T("Cần có giá trị."));
        p.SetNonPropertyAttemptedValueIsInvalidAccessor(v => I18n.T("Giá trị \"{0}\" không hợp lệ.", v));
        p.SetNonPropertyUnknownValueIsInvalidAccessor(() => I18n.T("Giá trị không hợp lệ."));
        p.SetNonPropertyValueMustBeANumberAccessor(() => I18n.T("Giá trị phải là số."));
        p.SetUnknownValueIsInvalidAccessor(n => I18n.T("Giá trị không hợp lệ cho {0}.", n));
        p.SetValueMustNotBeNullAccessor(n => I18n.T("{0} là bắt buộc.", n));
    }
}

/// <summary>
/// Thuộc tính bắt buộc ngầm định (kiểu số / ngày không nullable) được MVC tạo lúc dựng HTML, không đi qua metadata →
/// gán thông báo tiếng Việt tại đây để thông báo phía trình duyệt cũng không còn tiếng Anh.
/// </summary>
public class ViValidationAdapterProvider : Microsoft.AspNetCore.Mvc.DataAnnotations.IValidationAttributeAdapterProvider
{
    private readonly Microsoft.AspNetCore.Mvc.DataAnnotations.ValidationAttributeAdapterProvider _inner = new();

    public Microsoft.AspNetCore.Mvc.DataAnnotations.IAttributeAdapter? GetAttributeAdapter(ValidationAttribute attribute, Microsoft.Extensions.Localization.IStringLocalizer? stringLocalizer)
    {
        if (string.IsNullOrEmpty(attribute.ErrorMessage) && string.IsNullOrEmpty(attribute.ErrorMessageResourceName)) attribute.ErrorMessage = ViValidationMetadataProvider.Message(attribute);
        return _inner.GetAttributeAdapter(attribute, stringLocalizer);
    }
}

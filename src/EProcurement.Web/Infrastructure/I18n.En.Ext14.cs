namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch: nhập bảo lãnh, điều khoản phạt, công thức và kỳ điều chỉnh giá</summary>
    private static Dictionary<string, string> Ext14() => new(StringComparer.Ordinal)
    {
        ["Bảo lãnh hợp đồng"] = "Contract guarantees",
        ["Điều khoản hợp đồng (gồm điều khoản phạt)"] = "Contract clauses (incl. penalty clauses)",
        ["Công thức điều chỉnh giá"] = "Price adjustment formula",
        ["Kỳ điều chỉnh giá"] = "Price adjustment periods",
        ["Hợp đồng đã có bảo lãnh này – bỏ qua"] = "The contract already has this guarantee – skipped",
        ["Hợp đồng đã có điều khoản cùng tiêu đề – bỏ qua"] = "The contract already has a clause with this title – skipped",
        ["Hợp đồng đã có thành phần này – bỏ qua"] = "The contract already has this component – skipped",
        ["Hợp đồng đã có kỳ điều chỉnh này – bỏ qua"] = "The contract already has this adjustment period – skipped",
        ["đã hết hạn {0:dd/MM/yyyy}"] = "expired {0:dd/MM/yyyy}",
        ["hiệu lực đến {0:dd/MM/yyyy}"] = "valid until {0:dd/MM/yyyy}",
        ["đã giải tỏa"] = "released",
        ["phần cố định còn {0:0.####}"] = "fixed share left {0:0.####}",
        ["hệ số {0}"] = "factor {0}",
        ["đã duyệt"] = "approved",
        ["chờ duyệt"] = "pending approval",
    };
}

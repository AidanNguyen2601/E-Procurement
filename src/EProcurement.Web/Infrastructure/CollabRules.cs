using System.Text.RegularExpressions;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Web.Infrastructure;

/// <summary>Quy tắc thuần của bình luận, @mention và bộ lọc lưu sẵn</summary>
public static partial class CollabRules
{
    public const int MaxFiltersPerArea = 15;

    [GeneratedRegex(@"(?<![\w@])@([A-Za-z0-9][A-Za-z0-9._-]{0,48})", RegexOptions.CultureInvariant)]
    private static partial Regex MentionRx();

    /// <summary>Tên đăng nhập được nhắc trong nội dung (không phân biệt hoa thường, không trùng, chỉ lấy người dùng đang hoạt động)</summary>
    public static List<AppUser> Mentions(string? body, IEnumerable<AppUser> users)
    {
        if (string.IsNullOrWhiteSpace(body)) return new();
        var names = MentionRx().Matches(body).Select(m => m.Groups[1].Value.TrimEnd('.', '-', '_')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return users.Where(u => u.IsActive && names.Contains(u.Username)).DistinctBy(u => u.Id).ToList();
    }

    public static string? ValidateComment(string? body) =>
        string.IsNullOrWhiteSpace(body) ? "Nhập nội dung bình luận." : body.Trim().Length > 1000 ? "Bình luận tối đa 1000 ký tự." : null;

    /// <summary>Chỉ nhận đường dẫn truy vấn (không chứa địa chỉ ngoài) để tránh chuyển hướng ra ngoài</summary>
    public static string? ValidateFilter(string? name, string? query, int existingInArea)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Nhập tên bộ lọc.";
        if (string.IsNullOrWhiteSpace(query) || query.Trim() == "?") return "Chưa có điều kiện lọc nào để lưu.";
        if (!query.StartsWith('?') || query.Length > 1000 || query.Contains("://") || query.Contains('\n') || query.Contains('\r')) return "Bộ lọc không hợp lệ.";
        if (existingInArea >= MaxFiltersPerArea) return "Mỗi màn hình lưu tối đa 15 bộ lọc – xóa bớt bộ lọc cũ.";
        return null;
    }

    /// <summary>Loại chứng từ cho phép bình luận / theo dõi</summary>
    public static readonly DocType[] Commentable =
    {
        DocType.PR, DocType.PO, DocType.RFQ, DocType.Tender, DocType.Contract, DocType.Invoice, DocType.Payment, DocType.Package, DocType.DirectAward,
        DocType.VendorReturn, DocType.CreditNote, DocType.Inspection, DocType.Complaint, DocType.BudgetTransfer, DocType.ServiceEntry
    };
}

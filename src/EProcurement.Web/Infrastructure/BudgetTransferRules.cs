using EProcurement.Web.Models.Entities;

namespace EProcurement.Web.Infrastructure;

/// <summary>Quy tắc chuyển ngân sách và cam kết thanh toán tương lai</summary>
public static class BudgetTransferRules
{
    /// <summary>Lỗi khi đề nghị / duyệt chuyển (null = hợp lệ). fromAvailable = ngân sách còn lại của dòng nguồn sau khi trừ sử dụng.</summary>
    public static string? Validate(Budget from, Budget to, decimal amount, decimal fromAvailable, string? reason)
    {
        if (from.Id == to.Id) return "Dòng nguồn và dòng nhận phải khác nhau.";
        if (from.Year != to.Year) return "Chỉ chuyển ngân sách giữa các dòng cùng năm.";
        if (amount <= 0) return "Số tiền chuyển phải lớn hơn 0.";
        if (string.IsNullOrWhiteSpace(reason)) return "Nhập lý do chuyển ngân sách.";
        if (amount > fromAvailable) return "Số tiền chuyển vượt phần ngân sách còn lại của dòng nguồn.";
        return null;
    }

    /// <summary>Người đề nghị không tự duyệt (Quản trị được ngoại lệ)</summary>
    public static bool CanDecide(int requestedById, int deciderId, bool isAdmin) => requestedById != deciderId || isAdmin;

    /// <summary>Nghĩa vụ thanh toán chưa chi của một đợt (trước VAT); đợt đã có đề nghị thanh toán không bị từ chối thì không còn là cam kết</summary>
    public static decimal OpenCommitment(decimal milestoneAmountWithVat, decimal vatPercent, bool hasActivePayment) =>
        hasActivePayment ? 0 : Math.Round(milestoneAmountWithVat / (1 + vatPercent / 100m), 0);

    /// <summary>Ngân sách còn lại dự kiến sau cam kết hợp đồng: cam kết thay cho phần giữ chỗ khi lớn hơn (tránh tính trùng PR đã giữ chỗ cho cùng hợp đồng)</summary>
    public static decimal AvailableAfterCommitments(decimal budget, decimal ordered, decimal reserved, decimal committed) =>
        budget - Math.Max(ordered + reserved, ordered + committed);
}

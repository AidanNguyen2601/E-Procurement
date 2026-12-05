using EProcurement.Web.Models.Entities;

namespace EProcurement.Web.Infrastructure;

public record ServiceLineInput(string? Description, decimal Quantity, decimal UnitPrice);

/// <summary>Quy tắc thuần của nghiệm thu dịch vụ</summary>
public static class ServiceEntryRules
{
    public static string? Validate(string? title, DateTime from, DateTime to, IEnumerable<ServiceLineInput> lines)
    {
        if (string.IsNullOrWhiteSpace(title)) return "Nhập tiêu đề biên bản.";
        if (from.Date > to.Date) return "Kỳ nghiệm thu: từ ngày phải không sau đến ngày.";
        if (to.Date > DateTime.Today) return "Kỳ nghiệm thu không được ở tương lai.";
        var ls = lines.Where(l => !string.IsNullOrWhiteSpace(l.Description)).ToList();
        if (ls.Count == 0) return "Nhập ít nhất một hạng mục dịch vụ.";
        if (ls.Any(l => l.Quantity <= 0)) return "Số lượng mỗi hạng mục phải lớn hơn 0.";
        if (ls.Any(l => l.UnitPrice < 0)) return "Đơn giá không được âm.";
        return null;
    }

    public static decimal AcceptedTotal(IEnumerable<ServiceEntryLine> lines) => lines.Where(l => l.Accepted).Sum(l => l.Amount);

    /// <summary>Người lập không tự nghiệm thu (Quản trị được ngoại lệ)</summary>
    public static bool CanDecide(int? creatorId, int userId, bool isAdmin) => creatorId != userId || isAdmin;

    /// <summary>Tổng giá trị đã nghiệm thu của hợp đồng (kể cả biên bản này) không vượt giá trị hợp đồng</summary>
    public static string? ValidateCeiling(decimal contractValue, decimal alreadyAccepted, decimal thisAccepted) =>
        alreadyAccepted + thisAccepted > contractValue ? "Tổng giá trị nghiệm thu dịch vụ vượt giá trị hợp đồng." : null;

    /// <summary>Đợt thanh toán chỉ được đề nghị khi bắt buộc nghiệm thu dịch vụ và đã có biên bản được nghiệm thu cho đợt đó (tạm ứng không cần)</summary>
    public static bool MilestoneBlocked(bool required, PaymentType type, bool hasConfirmedEntry) => required && type != PaymentType.Advance && !hasConfirmedEntry;
}

/// <summary>Thiết lập quy trình sửa được trên giao diện (Thiết lập → Quy trình duyệt & nghiệm thu); chưa lưu thì lấy mặc định từ appsettings.json</summary>
public class WorkflowSettings
{
    public bool RequireServiceEntryForMilestones { get; set; }
    public int ApprovalSlaHours { get; set; } = 48;
    public decimal CostOfFundsPercent { get; set; } = 10;

    public static WorkflowSettings From(ProcurementSettings p) => new() { RequireServiceEntryForMilestones = p.RequireServiceEntryForMilestones, ApprovalSlaHours = p.ApprovalSlaHours, CostOfFundsPercent = p.CostOfFundsPercent };
    public int SlaHours => Math.Clamp(ApprovalSlaHours, 1, 720);
    public decimal CostOfFunds => Math.Clamp(CostOfFundsPercent, 0, 100);
}

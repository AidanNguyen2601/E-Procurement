using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Tests;

public class BudgetTransferRulesTests
{
    private static Budget B(int id, int year = 2026) => new() { Id = id, Year = year, Department = "P" + id, Amount = 100 };

    [Fact]
    public void Validate_RejectsInvalidTransfers()
    {
        Assert.Null(BudgetTransferRules.Validate(B(1), B(2), 50, 60, "Bổ sung nhu cầu"));
        Assert.NotNull(BudgetTransferRules.Validate(B(1), B(1), 50, 60, "x"));            // cùng dòng
        Assert.NotNull(BudgetTransferRules.Validate(B(1), B(2, 2027), 50, 60, "x"));      // khác năm
        Assert.NotNull(BudgetTransferRules.Validate(B(1), B(2), 0, 60, "x"));             // số tiền
        Assert.NotNull(BudgetTransferRules.Validate(B(1), B(2), 50, 60, " "));            // thiếu lý do
        Assert.NotNull(BudgetTransferRules.Validate(B(1), B(2), 61, 60, "x"));            // vượt phần còn lại
        Assert.Null(BudgetTransferRules.Validate(B(1), B(2), 60, 60, "x"));
    }

    [Fact]
    public void Requester_CannotSelfApprove_ExceptAdmin()
    {
        Assert.False(BudgetTransferRules.CanDecide(5, 5, false));
        Assert.True(BudgetTransferRules.CanDecide(5, 5, true));
        Assert.True(BudgetTransferRules.CanDecide(5, 6, false));
    }

    [Fact]
    public void OpenCommitment_ExcludesVatAndPaidMilestones()
    {
        Assert.Equal(100_000, BudgetTransferRules.OpenCommitment(110_000, 10, false));
        Assert.Equal(0, BudgetTransferRules.OpenCommitment(110_000, 10, true));
    }

    [Fact]
    public void AvailableAfterCommitments_AvoidsDoubleCountingReservation()
    {
        Assert.Equal(400, BudgetTransferRules.AvailableAfterCommitments(1000, 200, 400, 300));   // giữ chỗ đã bao cam kết
        Assert.Equal(300, BudgetTransferRules.AvailableAfterCommitments(1000, 200, 100, 500));   // cam kết lớn hơn giữ chỗ
        Assert.Equal(800, BudgetTransferRules.AvailableAfterCommitments(1000, 200, 0, 0));
    }
}

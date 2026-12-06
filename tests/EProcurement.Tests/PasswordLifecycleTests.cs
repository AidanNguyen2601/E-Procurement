using EProcurement.Web.Infrastructure;
using Xunit;

namespace EProcurement.Tests;

public class PasswordLifecycleTests
{
    private static readonly DateTime Now = new(2026, 12, 6, 15, 0, 0);

    [Fact]
    public void Expiry_is_off_by_default_and_forced_flag_always_applies()
    {
        var s = new SecuritySettings();
        Assert.False(s.MustChange(false, null, new DateTime(2000, 1, 1), Now));
        Assert.True(s.MustChange(true, Now, Now, Now));
        Assert.True(s.ForceChangeOnReset);
    }

    [Theory]
    [InlineData(90, 90, false)]      // đúng ngày hạn: chưa quá
    [InlineData(90, 91, true)]
    [InlineData(90, 10, false)]
    [InlineData(30, 31, true)]
    public void Expires_the_day_after_max_age(int maxAge, int ageDays, bool expected) =>
        Assert.Equal(expected, new SecuritySettings { PasswordMaxAgeDays = maxAge }.MustChange(false, Now.AddDays(-ageDays), Now.AddYears(-5), Now));

    [Fact]
    public void Without_a_recorded_change_the_age_counts_from_account_creation()
    {
        var s = new SecuritySettings { PasswordMaxAgeDays = 60 };
        Assert.True(s.MustChange(false, null, Now.AddDays(-100), Now));
        Assert.False(s.MustChange(false, null, Now.AddDays(-10), Now));
    }

    [Fact]
    public void Max_age_is_clamped()
    {
        Assert.Equal(730, new SecuritySettings { PasswordMaxAgeDays = 5000 }.MaxAge);
        Assert.Equal(0, new SecuritySettings { PasswordMaxAgeDays = -5 }.MaxAge);
    }
}

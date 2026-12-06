using EProcurement.Web.Infrastructure;
using Xunit;

namespace EProcurement.Tests;

public class PasswordPolicyTests
{
    [Theory]
    [InlineData("Xk9#mPq2vL")]
    [InlineData("correct-Horse-battery9")]
    [InlineData("Mua$ham2027Tot")]
    public void Strong_passwords_pass(string p) => Assert.Empty(PasswordPolicy.Check(p, "buyer", "buyer@cty.vn"));

    [Theory]
    [InlineData("Ab1!xyz")]            // quá ngắn
    [InlineData("alllowercaseletters")] // 1 nhóm
    [InlineData("ALLUPPER123456")]     // 2 nhóm
    [InlineData("Abc@123")]            // phổ biến + ngắn
    [InlineData("Password2025")]       // phổ biến kèm đuôi số
    [InlineData("Admin@123456")]       // phổ biến kèm đuôi
    [InlineData("aaaaaaaaaaaA1")]      // lặp ký tự
    public void Weak_passwords_fail(string p) => Assert.NotEmpty(PasswordPolicy.Check(p, "someone"));

    [Fact]
    public void Must_not_contain_username_or_email_local_part()
    {
        Assert.Contains(PasswordPolicy.Check("Nguyenvan#2027x", "nguyenvan"), e => e.Contains("tên đăng nhập"));
        Assert.Contains(PasswordPolicy.Check("Kd9$trader.Z", "u", "trader.z@cty.vn"), e => e.Contains("tên đăng nhập"));
        Assert.Empty(PasswordPolicy.Check("Xk9#mPq2vL", "ab"));   // tên quá ngắn không dùng để so
    }

    [Fact]
    public void Must_differ_from_the_current_password() => Assert.Contains(PasswordPolicy.Check("Xk9#mPq2vL", "u", null, sameAsCurrent: true), e => e.Contains("khác mật khẩu hiện tại"));

    [Fact]
    public void Too_long_is_rejected() => Assert.NotEmpty(PasswordPolicy.Check(new string('a', 60) + "B1#" + new string('c', 60)));
}

public class PasswordGeneratorTests
{
    [Fact]
    public void Generated_passwords_always_satisfy_the_policy_and_are_not_repeated()
    {
        var seen = new HashSet<string>();
        for (var i = 0; i < 300; i++)
        {
            var p = PasswordPolicy.Generate();
            Assert.Equal(12, p.Length);
            Assert.Empty(PasswordPolicy.Check(p, "someone", "someone@cty.vn"));
            Assert.DoesNotContain(p, c => "0O1lI".Contains(c));
            seen.Add(p);
        }
        Assert.True(seen.Count > 295);
    }

    [Theory] [InlineData(3, 10)] [InlineData(20, 20)] [InlineData(500, 100)]
    public void Length_is_clamped(int asked, int expected) => Assert.Equal(expected, PasswordPolicy.Generate(asked).Length);
}

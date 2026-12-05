using System.Security.Claims;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Tests;

public class SsoTests
{
    private static List<Claim> C(string email, params (string, string)[] extra) =>
        new[] { new Claim("email", email) }.Concat(extra.Select(x => new Claim(x.Item1, x.Item2))).ToList();

    private static readonly List<AppUser> Users = new()
    {
        new() { Id = 1, Username = "an", Email = "an@congty.vn", Role = AppRoles.Buyer, IsActive = true },
        new() { Id = 2, Username = "binh", Email = "binh@congty.vn", Role = AppRoles.Director, IsActive = false },
        new() { Id = 3, Username = "x1", Email = "dup@congty.vn", IsActive = true }, new() { Id = 4, Username = "x2", Email = "DUP@congty.vn", IsActive = true },
    };

    [Fact]
    public void Matches_existing_active_user_by_email_case_insensitively()
    {
        var r = SsoMapper.Resolve(C("An@CongTy.vn"), new SsoOptions(), Users);
        Assert.Equal(1, r.User!.Id); Assert.Null(r.Error); Assert.False(r.Provisioned);
    }

    [Fact]
    public void Rejects_unknown_inactive_duplicate_unverified_and_foreign_domain()
    {
        var o = new SsoOptions();
        Assert.Null(SsoMapper.Resolve(C("la@congty.vn"), o, Users).User);                                   // chưa cấp tài khoản
        Assert.Null(SsoMapper.Resolve(C("binh@congty.vn"), o, Users).User);                                 // bị vô hiệu hóa
        Assert.Null(SsoMapper.Resolve(C("dup@congty.vn"), o, Users).User);                                  // trùng email
        Assert.NotNull(SsoMapper.Resolve(C("an@congty.vn", ("email_verified", "false")), o, Users).Error);  // email chưa xác minh
        o.AllowedDomains.Add("congty.vn");
        Assert.NotNull(SsoMapper.Resolve(C("an@gmail.com"), o, Users).Error);                               // ngoài tên miền cho phép
        Assert.Equal(1, SsoMapper.Resolve(C("an@congty.vn"), o, Users).User!.Id);
        Assert.NotNull(SsoMapper.Resolve(new[] { new Claim("name", "Ai đó") }, o, Users).Error);            // không có email
    }

    [Theory]
    [InlineData("false")] [InlineData("False")] [InlineData("0")] [InlineData("")] [InlineData("no")]
    public void Rejects_any_email_verified_value_other_than_true(string value) =>
        Assert.NotNull(SsoMapper.Resolve(C("an@congty.vn", ("email_verified", value)), new SsoOptions(), Users).Error);

    [Fact]
    public void Missing_email_verified_claim_is_rejected_only_when_required()
    {
        Assert.Equal(1, SsoMapper.Resolve(C("an@congty.vn"), new SsoOptions(), Users).User!.Id);                                   // Azure AD: không có claim
        Assert.NotNull(SsoMapper.Resolve(C("an@congty.vn"), new SsoOptions { RequireVerifiedEmail = true }, Users).Error);
        Assert.Equal(1, SsoMapper.Resolve(C("an@congty.vn", ("email_verified", "TRUE")), new SsoOptions { RequireVerifiedEmail = true }, Users).User!.Id);
    }

    [Fact]
    public void Falls_back_to_preferred_username_and_custom_claim()
    {
        Assert.Equal("an@congty.vn", SsoMapper.EmailOf(new[] { new Claim("preferred_username", "an@congty.vn") }, new SsoOptions()));
        Assert.Equal("an@congty.vn", SsoMapper.EmailOf(new[] { new Claim("mail", "an@congty.vn") }, new SsoOptions { EmailClaim = "mail" }));
        Assert.Null(SsoMapper.EmailOf(new[] { new Claim("preferred_username", "khong-phai-email") }, new SsoOptions()));
    }

    [Fact]
    public void AutoProvision_creates_low_privilege_account_only_when_enabled_and_safe()
    {
        var claims = C("moi@congty.vn", ("name", "Người Mới"));
        Assert.Null(SsoMapper.Resolve(claims, new SsoOptions(), Users).User);                                // mặc định tắt
        var r = SsoMapper.Resolve(claims, new SsoOptions { AutoProvision = true, DefaultDepartment = "Phòng A" }, Users);
        Assert.True(r.Provisioned); Assert.Equal(AppRoles.Requester, r.User!.Role); Assert.Equal("Người Mới", r.User.FullName); Assert.Equal("!sso-only", r.User.PasswordHash);
        Assert.NotNull(SsoMapper.Resolve(claims, new SsoOptions { AutoProvision = true, DefaultRole = AppRoles.Admin }, Users).Error);      // không bao giờ tự cấp quản trị
        Assert.NotNull(SsoMapper.Resolve(claims, new SsoOptions { AutoProvision = true, DefaultRole = AppRoles.Director }, Users).Error);
        Assert.NotNull(SsoMapper.Resolve(claims, new SsoOptions { AutoProvision = true, DefaultRole = "Lạ" }, Users).Error);
    }
}

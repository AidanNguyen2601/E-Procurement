using System.Text;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.DataProtection;

namespace EProcurement.Tests;

public class TwoFactorTests
{
    // Khóa thử nghiệm của RFC 6238 (ASCII "12345678901234567890") dạng Base32
    private const string Rfc = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";

    [Theory]                       // vectơ RFC 6238 (SHA-1): 8 chữ số → lấy 6 chữ số cuối
    [InlineData(59L, "287082")]
    [InlineData(1111111109L, "081804")]
    [InlineData(1111111111L, "050471")]
    [InlineData(1234567890L, "005924")]
    [InlineData(2000000000L, "279037")]
    [InlineData(20000000000L, "353130")]
    public void Code_matches_rfc6238_vectors(long unixSeconds, string expected) =>
        Assert.Equal(expected, Totp.Code(Rfc, unixSeconds / Totp.Step));

    [Fact]
    public void Base32_roundtrip_and_rfc_secret()
    {
        Assert.Equal(Rfc, Totp.Base32(Encoding.ASCII.GetBytes("12345678901234567890")));
        var s = Totp.NewSecret();
        Assert.Equal(32, s.Length); Assert.Equal(20, Totp.FromBase32(s).Length);
        Assert.Equal(s, Totp.Base32(Totp.FromBase32(s.ToLower())));
        Assert.Throws<FormatException>(() => Totp.FromBase32("abc!1"));
    }

    [Fact]
    public void Verify_accepts_window_rejects_outside_and_replay()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
        var cur = Totp.StepOf(now);
        Assert.True(Totp.Verify(Rfc, Totp.Code(Rfc, cur), now, null, out var m1)); Assert.Equal(cur, m1);
        Assert.True(Totp.Verify(Rfc, Totp.Code(Rfc, cur - 1), now, null, out _));          // lệch 1 bước (đồng hồ chậm 30 giây)
        Assert.False(Totp.Verify(Rfc, Totp.Code(Rfc, cur + 3), now, null, out _));         // quá cửa sổ
        Assert.False(Totp.Verify(Rfc, Totp.Code(Rfc, cur), now, cur, out _));              // dùng lại cùng mã
        Assert.True(Totp.Verify(Rfc, Totp.Code(Rfc, cur + 1), now, cur, out var m2)); Assert.Equal(cur + 1, m2);
        Assert.False(Totp.Verify(Rfc, "12345", now, null, out _)); Assert.False(Totp.Verify(Rfc, null, now, null, out _)); Assert.False(Totp.Verify(Rfc, "abcdef", now, null, out _));
        Assert.True(Totp.Verify(Rfc, Totp.Code(Rfc, cur).Insert(3, " "), now, null, out _)); // chấp nhận khoảng trắng khi nhập
    }

    [Fact]
    public void Recovery_codes_are_single_use_and_hashed()
    {
        var codes = TwoFactorService.NewRecoveryCodes();
        Assert.Equal(10, codes.Distinct().Count()); Assert.All(codes, c => Assert.Matches("^[A-Z2-9]{5}-[A-Z2-9]{5}$", c));
        var u = new AppUser { TwoFactorRecovery = TwoFactorService.SerializeHashes(codes) };
        Assert.DoesNotContain(codes[0], u.TwoFactorRecovery!);
        Assert.Equal(10, TwoFactorService.RecoveryLeft(u));
        Assert.True(TwoFactorService.ConsumeRecovery(u, codes[0].ToLower().Replace("-", " ")));  // không phân biệt hoa thường / dấu gạch
        Assert.False(TwoFactorService.ConsumeRecovery(u, codes[0]));                              // đã dùng
        Assert.False(TwoFactorService.ConsumeRecovery(u, "AAAAA-AAAAA")); Assert.False(TwoFactorService.ConsumeRecovery(u, "123456"));
        Assert.Equal(9, TwoFactorService.RecoveryLeft(u));
    }

    [Fact]
    public void Secret_is_encrypted_and_pending_cookie_is_tamper_proof()
    {
        var svc = new TwoFactorService(new EphemeralDataProtectionProvider());
        var p = svc.ProtectSecret(Rfc);
        Assert.DoesNotContain(Rfc, p); Assert.Equal(Rfc, svc.UnprotectSecret(p)); Assert.Null(svc.UnprotectSecret(p + "x")); Assert.Null(svc.UnprotectSecret(null));
        var cookie = svc.ProtectPending(new TwoFactorService.Pending(5, true, "/Contracts"));
        var back = svc.ReadPending(cookie)!; Assert.Equal(5, back.UserId); Assert.True(back.Remember); Assert.Equal("/Contracts", back.ReturnUrl);
        Assert.Null(svc.ReadPending(cookie[..^3] + "abc")); Assert.Null(svc.ReadPending("rác")); Assert.Null(svc.ReadPending(null));
        Assert.Null(new TwoFactorService(new EphemeralDataProtectionProvider()).ReadPending(cookie)); // khóa khác không giải mã được
    }

    [Fact]
    public void Policy_and_reset()
    {
        var s = new SecuritySettings { RequireTwoFactorRoles = { AppRoles.Admin, AppRoles.Accountant } };
        Assert.True(s.Requires("admin")); Assert.True(s.Requires(AppRoles.Accountant)); Assert.False(s.Requires(AppRoles.Buyer));
        var u = new AppUser { TwoFactorEnabled = true, TwoFactorSecret = "x", TwoFactorRecovery = "[]", TwoFactorLastStep = 5, TwoFactorEnabledAt = DateTime.Now };
        TwoFactorService.Reset(u);
        Assert.False(u.TwoFactorEnabled); Assert.Null(u.TwoFactorSecret); Assert.Null(u.TwoFactorRecovery); Assert.Null(u.TwoFactorLastStep); Assert.Null(u.TwoFactorEnabledAt);
    }

    [Fact]
    public void Otpauth_uri_is_well_formed() =>
        Assert.Equal("otpauth://totp/E-Procurement:admin?secret=ABC&issuer=E-Procurement&algorithm=SHA1&digits=6&period=30", Totp.OtpAuthUri("E-Procurement", "admin", "ABC"));
}

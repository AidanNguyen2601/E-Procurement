using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Xunit;

namespace EProcurement.Tests;

public class PrivacyRulesTests
{
    [Fact]
    public void DeadlinesAre72Hours()
    {
        var t = new DateTime(2026, 12, 1, 8, 0, 0);
        Assert.Equal(t.AddHours(72), PrivacyRules.RequestDue(t));
        Assert.Equal(t.AddHours(72), PrivacyRules.BreachDue(t));
        Assert.False(PrivacyRules.RequestOverdue(DsrStatus.Received, t.AddHours(72), t.AddHours(72)));
        Assert.True(PrivacyRules.RequestOverdue(DsrStatus.Processing, t.AddHours(72), t.AddHours(73)));
        Assert.False(PrivacyRules.RequestOverdue(DsrStatus.Completed, t.AddHours(72), t.AddHours(100)));
        Assert.True(PrivacyRules.BreachOverdue(BreachStatus.Open, t.AddHours(72), t.AddHours(80)));
        Assert.False(PrivacyRules.BreachOverdue(BreachStatus.Notified, t.AddHours(72), t.AddHours(80)));
        Assert.Equal(-8, PrivacyRules.HoursLeft(t.AddHours(72), t.AddHours(80)));
    }

    [Fact]
    public void RequestValidationAndTransitions()
    {
        Assert.NotNull(PrivacyRules.ValidateRequest(DsrKind.Correct, " "));
        Assert.Null(PrivacyRules.ValidateRequest(DsrKind.Access, null));
        Assert.NotNull(PrivacyRules.ValidateComplete(DsrStatus.Rejected, ""));
        Assert.Null(PrivacyRules.ValidateComplete(DsrStatus.Processing, null));
        Assert.True(PrivacyRules.CanTransition(DsrStatus.Received, DsrStatus.Processing));
        Assert.True(PrivacyRules.CanTransition(DsrStatus.Processing, DsrStatus.Completed));
        Assert.False(PrivacyRules.CanTransition(DsrStatus.Completed, DsrStatus.Processing));
        Assert.False(PrivacyRules.CanTransition(DsrStatus.Processing, DsrStatus.Received));
    }

    [Fact]
    public void BreachValidation()
    {
        var d = new DateTime(2026, 12, 1, 8, 0, 0);
        Assert.NotNull(PrivacyRules.ValidateBreach("", 1, false, null, d));
        Assert.NotNull(PrivacyRules.ValidateBreach("x", -1, false, null, d));
        Assert.NotNull(PrivacyRules.ValidateBreach("x", 1, true, null, d));
        Assert.NotNull(PrivacyRules.ValidateBreach("x", 1, true, d.AddHours(-1), d));
        Assert.Null(PrivacyRules.ValidateBreach("x", 5, true, d.AddHours(20), d));
    }

    [Fact]
    public void LatestConsentWins()
    {
        var t = new DateTime(2026, 1, 1);
        var recs = new[]
        {
            new ConsentRecord { Id = 1, Purpose = "Cổng NCC", Granted = true, RecordedAt = t },
            new ConsentRecord { Id = 2, Purpose = "cổng ncc", Granted = false, RecordedAt = t.AddDays(1) },
            new ConsentRecord { Id = 3, Purpose = "Khảo sát", Granted = true, RecordedAt = t },
        };
        var c = PrivacyRules.CurrentConsent(recs);
        Assert.False(c["Cổng NCC"]); Assert.True(c["Khảo sát"]); Assert.Equal(2, c.Count);
    }

    [Fact]
    public void AnonymizedMarkers()
    {
        Assert.True(PrivacyRules.IsAnonymized(PrivacyRules.AnonEmail(PrivacySubject.User, 7)));
        Assert.False(PrivacyRules.IsAnonymized("a@b.vn")); Assert.False(PrivacyRules.IsAnonymized(null));
        Assert.NotEqual(PrivacyRules.AnonName(PrivacySubject.User, 7), PrivacyRules.AnonName(PrivacySubject.VendorUser, 7));
        Assert.All(PrivacyRules.DefaultActivities(), a => Assert.False(string.IsNullOrWhiteSpace(a.Purpose)));
    }
}

public class CaRulesTests
{
    private static (X509Certificate2 ca, X509Certificate2 leaf, X509Certificate2 other) Pki()
    {
        using var caKey = RSA.Create(2048);
        var caReq = new CertificateRequest("CN=CA Thử nghiệm, O=Test", caKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        caReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        caReq.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        var ca = caReq.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow.AddYears(5));

        var leafKey = RSA.Create(2048);
        var leafReq = new CertificateRequest("CN=Nguyễn Văn Ký, O=Công ty Thử nghiệm", leafKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        leafReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        leafReq.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, true));
        var leaf = leafReq.Create(ca, DateTimeOffset.UtcNow.AddDays(-10), DateTimeOffset.UtcNow.AddYears(1), Guid.NewGuid().ToByteArray()).CopyWithPrivateKey(leafKey);

        using var oKey = RSA.Create(2048);
        var oReq = new CertificateRequest("CN=Tự ký lạ", oKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var other = oReq.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        return (X509CertificateLoader.LoadCertificate(ca.Export(X509ContentType.Cert)), leaf, X509CertificateLoader.LoadPkcs12(other.Export(X509ContentType.Pfx), null));
    }

    private static readonly byte[] Content = Encoding.UTF8.GetBytes("{\"Number\":\"HD-001\",\"Value\":1000000}");

    [Fact]
    public void ValidTrustedSignature()
    {
        var (ca, leaf, _) = Pki();
        var cms = CaRules.Sign(Content, leaf);
        var r = CaRules.Verify(Content, cms, new[] { ca }, DateTime.Now);
        Assert.True(r.SignatureValid); Assert.True(r.Trusted); Assert.Empty(r.Problems);
        Assert.Contains("Nguyễn Văn Ký", r.Subject); Assert.NotNull(r.ClaimedTime);
        Assert.Equal("Nguyễn Văn Ký", CaRules.CommonName(r.Subject));
    }

    [Fact]
    public void ChangedContentIsInvalid()
    {
        var (ca, leaf, _) = Pki();
        var cms = CaRules.Sign(Content, leaf);
        var r = CaRules.Verify(Encoding.UTF8.GetBytes("{\"Number\":\"HD-001\",\"Value\":9999999}"), cms, new[] { ca }, DateTime.Now);
        Assert.False(r.SignatureValid); Assert.False(r.Trusted); Assert.NotEmpty(r.Problems);
    }

    [Fact]
    public void UnknownCaIsValidButUntrusted()
    {
        var (ca, _, other) = Pki();
        var cms = CaRules.Sign(Content, other);
        var r = CaRules.Verify(Content, cms, new[] { ca }, DateTime.Now);
        Assert.True(r.SignatureValid); Assert.False(r.Trusted); Assert.Contains(r.Problems, p => p.Contains("CA tin cậy"));
        Assert.False(CaRules.Verify(Content, cms, Array.Empty<X509Certificate2>(), DateTime.Now).Trusted);
    }

    [Fact]
    public void ExpiredCertificateNotTrusted()
    {
        var (ca, leaf, _) = Pki();
        var cms = CaRules.Sign(Content, leaf);
        var r = CaRules.Verify(Content, cms, new[] { ca }, DateTime.Now.AddYears(3));
        Assert.True(r.SignatureValid); Assert.False(r.Trusted); Assert.Contains(r.Problems, p => p.Contains("hiệu lực"));
    }

    [Fact]
    public void GarbageIsRejected()
    {
        var r = CaRules.Verify(Content, new byte[] { 1, 2, 3, 4 }, Array.Empty<X509Certificate2>(), DateTime.Now);
        Assert.False(r.SignatureValid); Assert.Single(r.Problems);
        Assert.NotNull(CaRules.ValidateUpload(null)); Assert.NotNull(CaRules.ValidateUpload(new byte[1_000_001])); Assert.Null(CaRules.ValidateUpload(new byte[10]));
        Assert.Null(CaRules.ParseCertificate(new byte[] { 1, 2 }));
    }

    [Fact]
    public void StatusReflectsContentChange()
    {
        var hash = CaRules.Hash(Content);
        var s = new CaSignature { SignatureValid = true, Trusted = true, ContentHash = hash };
        Assert.Equal(CaStatus.Valid, CaRules.Status(s, hash.ToUpperInvariant()));
        Assert.Equal(CaStatus.ContentChanged, CaRules.Status(s, "00"));
        s.Trusted = false; Assert.Equal(CaStatus.Untrusted, CaRules.Status(s, hash));
        s.SignatureValid = false; Assert.Equal(CaStatus.Invalid, CaRules.Status(s, hash));
    }
}

public class EgpExportTests
{
    private static EgpExport.Package Pkg(string tax = "0123456789", decimal? award = 90) => new("GT-001", "Mua máy chủ", "Công ty A", tax, "Đã có kết quả", 100, "Một túi hồ sơ", "Trọn gói", 60, false, false,
        null, new DateTime(2026, 12, 1), null, award, "NCC B", "0312345678", null, null, null,
        new() { new("NCC B", "0312345678", 90, 0, true, true, true, true), new("NCC C", "", 95, 0, true, true, true, false) });

    [Fact]
    public void ChecksFindMissingData()
    {
        var p = EgpExport.Check(Pkg(tax: "", award: 120));
        Assert.Contains(p, x => x.Contains("Bên mời thầu")); Assert.Contains(p, x => x.Contains("nhà thầu chưa có mã số thuế")); Assert.Contains(p, x => x.Contains("vượt giá gói thầu"));
        Assert.Contains(EgpExport.Check(Pkg(award: null)), x => x.Contains("thiếu giá trúng thầu"));
    }

    [Fact]
    public void JsonAndXmlCarryKeyFields()
    {
        var j = EgpExport.ToJson(Pkg()); var x = EgpExport.ToXml(Pkg());
        Assert.Contains("\"maGoiThau\": \"GT-001\"", j); Assert.Contains("\"official\": false", j); Assert.Contains("0312345678", j);
        Assert.Contains("<MaGoiThau>GT-001</MaGoiThau>", x); Assert.Contains("official=\"false\"", x); Assert.Contains("<KetQua>", x);
        Assert.DoesNotContain("<HopDong>", x);
    }
}

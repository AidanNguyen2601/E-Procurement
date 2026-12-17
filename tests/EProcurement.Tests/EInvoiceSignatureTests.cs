using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;
using EProcurement.Web.Infrastructure;

namespace EProcurement.Tests;

/// <summary>Kiểm tra chữ ký số người bán trong hóa đơn điện tử XML (chứng thư tự tạo trong test)</summary>
public class EInvoiceSignatureTests
{
    private const string Tax = "0101234567";
    private static readonly DateTime Now = DateTime.Now;

    private static X509Certificate2 Ca(string name)
    {
        using var key = RSA.Create(2048);
        var req = new CertificateRequest("CN=" + name, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        return req.CreateSelfSigned(DateTimeOffset.Now.AddYears(-2), DateTimeOffset.Now.AddYears(5));
    }

    private static X509Certificate2 Cert(X509Certificate2 ca, string subject, int fromDays = -300, int toDays = 300)
    {
        using var key = RSA.Create(2048);
        var req = new CertificateRequest(subject, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var pub = req.Create(ca, DateTimeOffset.Now.AddDays(fromDays), DateTimeOffset.Now.AddDays(toDays), RandomNumberGenerator.GetBytes(8));
        return pub.CopyWithPrivateKey(key);
    }

    private const string Body = "<HDon><DLHDon Id=\"data\"><TTChung><KHHDon>C26TAA</KHHDon><SHDon>15</SHDon><NLap>2026-12-01</NLap></TTChung><NDHDon><NBan><Ten>Cty Bán</Ten><MST>" + Tax + "</MST></NBan>" +
        "<DSHHDVu><HHDVu><TChat>1</TChat><THHDVu>Ghế</THHDVu><SLuong>2</SLuong><DGia>100</DGia><ThTien>200</ThTien></HHDVu></DSHHDVu><TToan><TgTCThue>200</TgTCThue><TgTThue>20</TgTThue><TgTTTBSo>220</TgTTTBSo></TToan></NDHDon></DLHDon><DSCKS><NBan></NBan></DSCKS></HDon>";

    private static string Sign(X509Certificate2 cert, string uri = "#data", Transform? extra = null)
    {
        var doc = new XmlDocument { PreserveWhitespace = true }; doc.LoadXml(Body);
        var s = new SignedXml(doc) { SigningKey = cert.GetRSAPrivateKey() };
        var r = new Reference(uri) { DigestMethod = SignedXml.XmlDsigSHA256Url };
        r.AddTransform(new XmlDsigEnvelopedSignatureTransform()); if (extra != null) r.AddTransform(extra);
        s.AddReference(r); s.KeyInfo.AddClause(new KeyInfoX509Data(cert));
        s.SignedInfo!.SignatureMethod = SignedXml.XmlDsigRSASHA256Url;
        s.ComputeSignature();
        doc.SelectSingleNode("//DSCKS/NBan")!.AppendChild(doc.ImportNode(s.GetXml(), true));
        return doc.OuterXml;
    }

    private static EInvSignResult Verify(string xml, params X509Certificate2[] cas) => EInvoiceSignature.Verify(Encoding.UTF8.GetBytes(xml), Tax, cas, Now);

    [Fact]
    public void A_genuine_signature_from_a_configured_ca_is_trusted()
    {
        using var ca = Ca("CA Thử"); using var cert = Cert(ca, "CN=Cty Bán, OID.0.9.2342.19200300.100.1.1=MST:" + Tax);
        var r = Verify(Sign(cert), ca);
        Assert.True(r.Status == EInvSignStatus.Trusted, string.Join(" ", r.Notes));
        Assert.Equal("CA Thử", r.Issuer);
    }

    [Fact]
    public void Changing_any_figure_after_signing_is_detected()
    {
        using var ca = Ca("CA"); using var cert = Cert(ca, "CN=MST:" + Tax);
        var xml = Sign(cert);
        Assert.Equal(EInvSignStatus.Invalid, Verify(xml.Replace("<DGia>100</DGia>", "<DGia>900</DGia>"), ca).Status);
        Assert.Equal(EInvSignStatus.Invalid, Verify(xml.Replace("2026-12-01", "2026-12-02"), ca).Status);
    }

    [Fact]
    public void Unsigned_files_and_signatures_that_do_not_cover_the_invoice_are_told_apart()
    {
        using var ca = Ca("CA"); using var cert = Cert(ca, "CN=MST:" + Tax);
        Assert.Equal(EInvSignStatus.Missing, Verify(Body, ca).Status);
        // đánh tráo: phần đã ký bị đẩy ra chỗ khác, DLHDon giả không được ký
        var xml = Sign(cert);
        var start = xml.IndexOf("<DLHDon", StringComparison.Ordinal); var end = xml.IndexOf("</DLHDon>", StringComparison.Ordinal) + "</DLHDon>".Length;
        var original = xml[start..end];
        var fake = original.Replace("Id=\"data\"", "").Replace("<DGia>100</DGia>", "<DGia>900</DGia>");
        Assert.Equal(EInvSignStatus.Invalid, Verify(xml.Replace(original, fake + "<TTKhac>" + original + "</TTKhac>"), ca).Status);
        Assert.NotEqual(EInvSignStatus.Trusted, Verify(xml.Replace(original, fake.Replace("<DLHDon ", "<DLHDon Id=\"data\" ") + original), ca).Status);
    }

    [Fact]
    public void Figures_injected_outside_the_signed_part_are_never_read()
    {
        var evil = Body.Replace("<HDon>", "<HDon><TTChung><SHDon>999</SHDon></TTChung><TToan><TgTTTBSo>999999</TgTTTBSo></TToan><NBan><MST>0000000000</MST></NBan>");
        var d = EInvoiceXml.Parse(new MemoryStream(Encoding.UTF8.GetBytes(evil)));
        Assert.Equal(("15", 220m, Tax), (d.No, d.Total, d.SellerTax));
    }

    [Fact]
    public void Doubts_about_the_certificate_leave_the_invoice_unconfirmed_not_rejected()
    {
        using var ca = Ca("CA"); using var other = Ca("CA lạ"); using var cert = Cert(ca, "CN=MST:" + Tax);
        Assert.Contains("CA tin cậy", Verify(Sign(cert)).Notes.Single());                // chưa cấu hình CA
        Assert.Equal(EInvSignStatus.Unconfirmed, Verify(Sign(cert), other).Status);       // CA khác
        using var wrongTax = Cert(ca, "CN=MST:0309999999");
        Assert.Contains(Tax, Assert.Single(Verify(Sign(wrongTax), ca).Notes));
        using var expired = Cert(ca, "CN=MST:" + Tax, -400, -30);
        Assert.Equal(EInvSignStatus.Unconfirmed, Verify(Sign(expired), ca).Status);
    }

    [Fact]
    public void Transforms_that_could_hide_content_are_not_accepted()
    {
        using var ca = Ca("CA"); using var cert = Cert(ca, "CN=MST:" + Tax);
        var x = new XmlDocument(); x.LoadXml("<XPath xmlns=\"http://www.w3.org/2000/09/xmldsig#\">not(ancestor-or-self::DGia)</XPath>");
        var t = new XmlDsigXPathTransform(); t.LoadInnerXml(x.SelectNodes("/*")!);
        Assert.Equal(EInvSignStatus.Unsupported, Verify(Sign(cert, "#data", t), ca).Status);
    }

    [Fact]
    public void A_signature_over_the_whole_file_is_accepted()
    {
        using var ca = Ca("CA"); using var cert = Cert(ca, "CN=MST:" + Tax);
        Assert.Equal(EInvSignStatus.Trusted, Verify(Sign(cert, ""), ca).Status);
    }
}

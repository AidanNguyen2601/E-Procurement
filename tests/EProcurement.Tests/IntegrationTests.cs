using System.Net;
using System.Text;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Tests;

public class IntegrationTests
{
    [Theory]
    [InlineData("0101248141", true)] [InlineData("0100109106", true)] [InlineData("0300588569", true)] [InlineData("0100112437", true)]
    [InlineData("0101248142", false)] [InlineData("0101248141-001", true)] [InlineData("010124814", false)] [InlineData("", false)]
    public void Tax_code_checksum(string mst, bool ok) => Assert.Equal(ok, TaxCode.FormatOk(mst) && TaxCode.ChecksumOk(mst));

    private const string Xml = """
        <HDon><DLHDon><TTChung><KHMSHDon>1</KHMSHDon><KHHDon>C26TAA</KHHDon><SHDon>123</SHDon><NLap>2026-05-10</NLap><DVTTe>VND</DVTTe></TTChung>
        <NDHDon><NBan><Ten>Cong ty A</Ten><MST>0101248141</MST></NBan><NMua><MST>0100109106</MST></NMua>
        <DSHHDVu><HHDVu><TChat>1</TChat><THHDVu>Xi mang PC40</THHDVu><DVTinh>Tan</DVTinh><SLuong>10</SLuong><DGia>1500000</DGia><ThTien>15000000</ThTien><TSuat>10%</TSuat></HHDVu>
        <HHDVu><TChat>3</TChat><THHDVu>Chiet khau</THHDVu><ThTien>100000</ThTien></HHDVu></DSHHDVu>
        <TToan><TgTCThue>15000000</TgTCThue><TgTThue>1500000</TgTThue><TgTTTBSo>16500000</TgTTTBSo></TToan></NDHDon></DLHDon></HDon>
        """;

    [Fact]
    public void Xml_parse_reads_header_totals_and_skips_discount_lines()
    {
        var d = EInvoiceXml.Parse(new MemoryStream(Encoding.UTF8.GetBytes(Xml)));
        Assert.Equal("123", d.No); Assert.Equal("C26TAA", d.Series); Assert.Equal("0101248141", d.SellerTax);
        Assert.Equal(16_500_000, d.Total); Assert.Equal(1_500_000, d.Vat); Assert.Single(d.Lines); Assert.True(d.HasDiscountLines);
        Assert.Equal(10, d.Lines[0].VatRate); Assert.False(d.HasSignature);
    }

    [Fact]
    public void Xml_parse_rejects_non_invoice_and_dtd()
    {
        Assert.Throws<FormatException>(() => EInvoiceXml.Parse(new MemoryStream(Encoding.UTF8.GetBytes("<a/>"))));
        Assert.Throws<FormatException>(() => EInvoiceXml.Parse(new MemoryStream(Encoding.UTF8.GetBytes("<!DOCTYPE x [<!ENTITY e SYSTEM \"file:///etc/passwd\">]><HDon>&e;</HDon>"))));
    }

    [Fact]
    public void Bank_file_ascii_and_problem_split()
    {
        Assert.Equal("Cong ty TNHH Xay dung Hoa Binh D", BankFile.Ascii("Công ty TNHH Xây dựng Hòa Bình Đ"));
        Assert.Equal(140, BankFile.Ascii(new string('a', 300)).Length);
        var ok = new Vendor { Name = "Công ty A", BankAccount = "0011 0022 33", BankName = "Vietcombank" };
        var noAcc = new Vendor { Name = "B", BankAccount = "", BankName = "ACB" };
        var pays = new[]
        {
            new Payment { Id = 1, Number = "TT-1", Status = PaymentStatus.Approved, NetAmount = 5_000_000, Vendor = ok },
            new Payment { Id = 2, Number = "TT-2", Status = PaymentStatus.Approved, NetAmount = 1_000_000, Vendor = noAcc },
            new Payment { Id = 3, Number = "TT-3", Status = PaymentStatus.Requested, NetAmount = 1_000_000, Vendor = ok }
        };
        var (rows, problems) = BankFile.Build(pays);
        Assert.Single(rows); Assert.Equal("0011002233", rows[0].Account); Assert.Equal("CONG TY A", rows[0].BeneficiaryName);
        Assert.Equal(2, problems.Count);
        Assert.Contains("0011002233", BankFile.Csv(rows));
    }

    [Fact]
    public void Webhook_signature_is_stable_and_bound_to_timestamp_and_body()
    {
        var a = Webhooks.Sign("k", 100, "{}");
        Assert.Equal(a, Webhooks.Sign("k", 100, "{}"));
        Assert.NotEqual(a, Webhooks.Sign("k", 101, "{}")); Assert.NotEqual(a, Webhooks.Sign("k", 100, "{ }")); Assert.NotEqual(a, Webhooks.Sign("x", 100, "{}"));
        Assert.StartsWith("sha256=", a);
    }

    [Theory]
    [InlineData("https://erp.example.com/hook", false, true)] [InlineData("http://erp.example.com/hook", false, false)]
    [InlineData("https://127.0.0.1/x", false, false)] [InlineData("https://10.1.2.3/x", false, false)] [InlineData("https://192.168.1.5/x", false, false)]
    [InlineData("https://169.254.169.254/latest", false, false)] [InlineData("https://localhost/x", false, false)] [InlineData("https://u:p@a.com/x", false, false)]
    [InlineData("http://localhost:9000/x", true, true)] [InlineData("not a url", false, false)]
    public void Webhook_url_guard(string url, bool allowPrivate, bool ok) => Assert.Equal(ok, Webhooks.UrlError(url, allowPrivate) == null);

    [Fact]
    public void Webhook_event_filter_and_backoff()
    {
        Assert.True(Webhooks.Matches("*", "Contract")); Assert.True(Webhooks.Matches("", "Contract")); Assert.True(Webhooks.Matches("Payment, contract", "Contract"));
        Assert.False(Webhooks.Matches("Payment", "Contract"));
        Assert.True(Webhooks.Backoff(2) > Webhooks.Backoff(1) && Webhooks.Backoff(5) > Webhooks.Backoff(3));
        Assert.True(Webhooks.IsPrivate(IPAddress.Parse("::1"))); Assert.False(Webhooks.IsPrivate(IPAddress.Parse("8.8.8.8")));
    }
}

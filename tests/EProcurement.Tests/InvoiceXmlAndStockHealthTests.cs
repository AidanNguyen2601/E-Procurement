using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Xml;
using EProcurement.Web.Controllers;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Infrastructure.Reporting;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Tests;

/// <summary>Kiểm tệp XML khi lập hóa đơn, tra cứu thu hồi, tồn kho ABC / chậm luân chuyển</summary>
public class InvoiceXmlAndStockHealthTests
{
    private const string Tax = "0101234567";

    private static X509Certificate2 Ca()
    {
        using var key = RSA.Create(2048);
        var req = new CertificateRequest("CN=CA Thử", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        return req.CreateSelfSigned(DateTimeOffset.Now.AddYears(-2), DateTimeOffset.Now.AddYears(5));
    }

    private static X509Certificate2 Cert(X509Certificate2 ca, bool withCrl = false)
    {
        using var key = RSA.Create(2048);
        var req = new CertificateRequest("CN=Cty Bán, OID.0.9.2342.19200300.100.1.1=MST:" + Tax, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        if (withCrl) req.CertificateExtensions.Add(CertificateRevocationListBuilder.BuildCrlDistributionPointExtension(new[] { "http://127.0.0.1:1/khong-co.crl" }));
        using var pub = req.Create(ca, DateTimeOffset.Now.AddDays(-300), DateTimeOffset.Now.AddDays(300), RandomNumberGenerator.GetBytes(8));
        return pub.CopyWithPrivateKey(key);
    }

    private static string Xml(string no = "15", decimal price = 100) =>
        "<HDon><DLHDon Id=\"data\"><TTChung><KHHDon>C26TAA</KHHDon><SHDon>" + no + "</SHDon><NLap>2026-12-01</NLap></TTChung><NDHDon><NBan><Ten>Cty Bán</Ten><MST>" + Tax + "</MST></NBan>" +
        $"<DSHHDVu><HHDVu><TChat>1</TChat><THHDVu>Ghế xoay văn phòng</THHDVu><SLuong>2</SLuong><DGia>{price}</DGia><ThTien>{2 * price}</ThTien></HHDVu></DSHHDVu>" +
        $"<TToan><TgTCThue>{2 * price}</TgTCThue><TgTThue>{price / 5}</TgTThue><TgTTTBSo>{2 * price + price / 5}</TgTTTBSo></TToan></NDHDon></DLHDon><DSCKS><NBan></NBan></DSCKS></HDon>";

    private static byte[] Signed(X509Certificate2 cert, string xml)
    {
        var doc = new XmlDocument { PreserveWhitespace = true }; doc.LoadXml(xml);
        var s = new SignedXml(doc) { SigningKey = cert.GetRSAPrivateKey() };
        var r = new Reference("#data") { DigestMethod = SignedXml.XmlDsigSHA256Url }; r.AddTransform(new XmlDsigEnvelopedSignatureTransform());
        s.AddReference(r); s.KeyInfo.AddClause(new KeyInfoX509Data(cert)); s.SignedInfo!.SignatureMethod = SignedXml.XmlDsigRSASHA256Url;
        s.ComputeSignature();
        doc.SelectSingleNode("//DSCKS/NBan")!.AppendChild(doc.ImportNode(s.GetXml(), true));
        return System.Text.Encoding.UTF8.GetBytes(doc.OuterXml);
    }

    private static PurchaseOrder Po() => new() { Id = 1, Lines = { new PurchaseOrderLine { Id = 11, Description = "Ghế xoay văn phòng", Quantity = 2, ReceivedQuantity = 2, UnitPrice = 100 } } };

    [Fact]
    public void Empty_invoice_number_is_filled_from_a_genuine_xml()
    {
        using var ca = Ca(); using var cert = Cert(ca);
        var f = new InvoiceForm();
        var r = InvoiceXmlCheck.Check(Signed(cert, Xml()), f, Po(), Tax, new[] { ca }, DateTime.Now, false, false);
        Assert.Null(r.Error);
        Assert.Equal(EInvSignStatus.Trusted, r.Signature!.Status);
        Assert.Equal(("15", "C26TAA", new DateTime(2026, 12, 1), 20m), (f.InvoiceNo, f.Series, f.InvoiceDate, f.VatAmount!.Value));
        Assert.Equal((11, 2m, 100m), (f.Lines.Single().PurchaseOrderLineId, f.Lines.Single().Quantity, f.Lines.Single().UnitPrice));
    }

    [Fact]
    public void Typed_figures_must_match_the_file_and_a_tampered_file_is_refused()
    {
        using var ca = Ca(); using var cert = Cert(ca);
        var xml = Signed(cert, Xml());
        var typed = new InvoiceForm { InvoiceNo = "15", Series = "C26TAA", InvoiceDate = new DateTime(2026, 12, 1), Lines = { new() { PurchaseOrderLineId = 11, Quantity = 2, UnitPrice = 150 } } };
        Assert.Contains("tiền hàng", InvoiceXmlCheck.Check(xml, typed, Po(), Tax, new[] { ca }, DateTime.Now, false, false).Error);
        typed.Lines[0].UnitPrice = 100; typed.InvoiceNo = "16";
        Assert.Contains("số hóa đơn", InvoiceXmlCheck.Check(xml, typed, Po(), Tax, new[] { ca }, DateTime.Now, false, false).Error);
        typed.InvoiceNo = "15";
        Assert.Null(InvoiceXmlCheck.Check(xml, typed, Po(), Tax, new[] { ca }, DateTime.Now, false, false).Error);
        Assert.Equal(20m, typed.VatAmount);   // không nhập thuế: lấy theo tệp

        var tampered = System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(xml).Replace("<DGia>100</DGia>", "<DGia>90</DGia>"));
        Assert.Contains("Chữ ký số không hợp lệ", InvoiceXmlCheck.Check(tampered, new InvoiceForm(), Po(), Tax, new[] { ca }, DateTime.Now, false, false).Error);
        Assert.Contains("MST", InvoiceXmlCheck.Check(xml, new InvoiceForm(), Po(), "0309999999", new[] { ca }, DateTime.Now, false, false).Error);
        var unsigned = InvoiceXmlCheck.Check(System.Text.Encoding.UTF8.GetBytes(Xml()), new InvoiceForm(), Po(), Tax, new[] { ca }, DateTime.Now, false, false);
        Assert.Equal((null, EInvSignStatus.Missing), (unsigned.Error, unsigned.Signature!.Status));   // không có chữ ký: nhận, ghi lại tình trạng
    }

    [Fact]
    public async Task The_signature_result_is_stored_on_the_invoice_created_from_the_portal()
    {
        var db = TestDb.Create();
        var (user, vendor, _, _, _, _) = TestDb.Seed(db);
        vendor.TaxCode = Tax;
        var po = new PurchaseOrder { Number = "PO-X", VendorId = vendor.Id, CompanyId = 1, Status = PoStatus.Received, DeliveryDate = DateTime.Today, PaymentTerms = "30 ngày" };
        po.Lines.Add(new PurchaseOrderLine { Description = "Ghế xoay văn phòng", Unit = "c", Quantity = 2, ReceivedQuantity = 2, UnitPrice = 100 });
        db.Add(po); db.SaveChanges();
        using var ca = Ca(); using var cert = Cert(ca);
        var bytes = Signed(cert, Xml());
        var file = new Microsoft.AspNetCore.Http.FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", "hd.xml") { Headers = new Microsoft.AspNetCore.Http.HeaderDictionary(), ContentType = "text/xml" };
        var fin = new FinanceService(db, TestDb.Settings());
        var (inv, match, err) = await InvoiceFactory.CreateAsync(db, fin, po, new InvoiceForm { PurchaseOrderId = po.Id }, file, 2_000_000, null, 9);
        Assert.Null(err);
        Assert.Equal(("15", nameof(EInvSignStatus.Unconfirmed)), (inv!.InvoiceNo, inv.SignatureStatus));   // CA chưa nằm trong danh sách tin cậy
        Assert.Contains("CA tin cậy", inv.SignatureNote);
        Assert.Equal(bytes, inv.Attachment!.FileData);
    }

    [Fact]
    public void With_revocation_checking_on_an_unreachable_list_is_reported_not_ignored()
    {
        using var ca = Ca(); using var cert = Cert(ca, withCrl: true);
        var xml = Signed(cert, Xml());
        Assert.Equal(EInvSignStatus.Trusted, EInvoiceSignature.Verify(xml, Tax, new[] { ca }, DateTime.Now).Status);
        var on = EInvoiceSignature.Verify(xml, Tax, new[] { ca }, DateTime.Now, checkRevocation: true);
        Assert.Equal(EInvSignStatus.Unconfirmed, on.Status);
        Assert.Contains(on.Notes, n => n.Contains("thu hồi"));
    }

    [Fact]
    public void Abc_follows_cumulative_usage_and_idle_days_are_bucketed()
    {
        var rows = new[] { new InventoryHealth.Usage(1, 700, 0, 0, null, 0), new InventoryHealth.Usage(2, 200, 0, 0, null, 0), new InventoryHealth.Usage(3, 60, 0, 0, null, 0),
            new InventoryHealth.Usage(4, 40, 0, 0, null, 0), new InventoryHealth.Usage(5, 0, 50, 1, null, 0) };
        var abc = InventoryHealth.Abc(rows);
        Assert.Equal("AABCC", string.Concat(new[] { 1, 2, 3, 4, 5 }.Select(i => abc[i])));   // 0 → A, 70% → A, 90% → B, 96% → C
        var d = new DateTime(2026, 12, 31);
        Assert.Equal(("Trong 90 ngày", "91–180 ngày", "Trên 365 ngày", "Chưa từng xuất", "Mới theo dõi"),
            (InventoryHealth.Bucket(InventoryHealth.IdleDays(d.AddDays(-30), d), 400), InventoryHealth.Bucket(100, 400), InventoryHealth.Bucket(400, 400), InventoryHealth.Bucket(null, 400), InventoryHealth.Bucket(null, 30)));
    }

    [Fact]
    public async Task Inventory_health_report_lists_dead_stock_and_dashboard_offers_stock_tiles()
    {
        var db = TestDb.Create();
        var (user, _, _, _, laptop, paper) = TestDb.Seed(db);
        var from = DateTime.Today.AddDays(-400);
        db.AddRange(new ItemStockPolicy { CompanyId = 1, ItemId = laptop.Id, Opening = 2, OpeningUnitCost = 1000, TrackFrom = from, IsActive = true },
            new ItemStockPolicy { CompanyId = 1, ItemId = paper.Id, Opening = 10, OpeningUnitCost = 10, TrackFrom = from, IsActive = true },
            new StockMovement { CompanyId = 1, ItemId = paper.Id, Type = StockMovementType.Issue, Quantity = 5, Date = DateTime.Today.AddDays(-5), UserId = user.Id });
        db.SaveChanges();
        var r = await new StandardReports(db, Options.Create(new ProcurementSettings())).BuildAsync("inventory-health", new ReportFilter { From = DateTime.Today.AddDays(-90), To = DateTime.Today });
        var slow = r.Tables[2].Rows.Single();
        Assert.Equal(("LAP", 2000m, null), ((string)slow[0]!, (decimal)slow[6]!, slow[7]));   // laptop chưa từng xuất, giấy vừa xuất
        Assert.Equal("A", (string)r.Tables[3].Rows.Single()[0]! == "A4" ? "A" : "?");
        Assert.Contains(Dashboards.Catalog, w => w.Key == "kpi-stock-value" && w.VisibleToRole(AppRoles.Accountant) && !w.VisibleToRole(AppRoles.Requester));
    }
}

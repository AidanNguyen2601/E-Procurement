using System.Security.Claims;
using System.Text;
using EProcurement.Web.Controllers;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Infrastructure.Reporting;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Tests;

/// <summary>Chi phí mua hàng, sổ tài sản, hóa đơn thay thế / điều chỉnh, đọc hóa đơn PDF, báo cáo tồn kho theo kho</summary>
public class CostAssetReaderTests
{
    private class NoTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private class FakeReader : IInvoiceDocumentReader
    {
        public EInvoiceData? Data { get; set; }
        public bool Enabled => true;
        public Task<InvoiceReadOutcome> ReadAsync(byte[] data, string fileName, CancellationToken ct = default) => Task.FromResult(new InvoiceReadOutcome(Data, Data == null ? "lỗi" : null));
    }

    private static T As<T>(T c, EProcDbContext db, int user, string role = AppRoles.Accountant, IInvoiceDocumentReader? reader = null) where T : Controller
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, user.ToString()), new Claim(ClaimTypes.Role, role) }, "t")) };
        http.RequestServices = TestServices.Create(db, reader: reader);
        c.ControllerContext = new ControllerContext { HttpContext = http }; c.TempData = new TempDataDictionary(http, new NoTempData());
        return c;
    }

    private const string Tax = "0100000001";

    /// <summary>PO đã nhận đủ: 2 laptop × 20 tr và 10 ram giấy × 80 nghìn, theo dõi tồn từ 400 ngày trước, phiếu nhận ngày hôm qua</summary>
    private static (EProcDbContext Db, AppUser User, PurchaseOrder Po, GoodsReceipt Gr, Item Laptop, Item Paper) Seed()
    {
        var db = TestDb.Create();
        var (user, vendor, _, _, laptop, paper) = TestDb.Seed(db);
        var po = new PurchaseOrder { Number = "PO-T1", VendorId = vendor.Id, CompanyId = 1, Status = PoStatus.Received, DeliveryDate = DateTime.Today, PaymentTerms = "30 ngày", VatPercent = 10 };
        po.Lines.Add(new PurchaseOrderLine { Description = "Laptop văn phòng", Unit = "Cái", Quantity = 2, ReceivedQuantity = 2, UnitPrice = 20_000_000, ItemId = laptop.Id, SortOrder = 1 });
        po.Lines.Add(new PurchaseOrderLine { Description = "Giấy A4", Unit = "Ram", Quantity = 10, ReceivedQuantity = 10, UnitPrice = 80_000, ItemId = paper.Id, SortOrder = 2 });
        db.Add(po);
        db.AddRange(new ItemStockPolicy { CompanyId = 1, ItemId = laptop.Id, TrackFrom = DateTime.Today.AddDays(-400), IsActive = true },
            new ItemStockPolicy { CompanyId = 1, ItemId = paper.Id, TrackFrom = DateTime.Today.AddDays(-400), IsActive = true });
        db.SaveChanges();
        var gr = new GoodsReceipt { Number = "GR-T1", PurchaseOrderId = po.Id, CompanyId = 1, ReceiptDate = DateTime.Today.AddDays(-1), ReceivedById = user.Id };
        foreach (var l in po.Lines) gr.Lines.Add(new GoodsReceiptLine { PurchaseOrderLineId = l.Id, QuantityAccepted = l.Quantity, UnitCost = l.UnitPrice, SerialNumbers = l.ItemId == laptop.Id ? "SN-A\nSN-B" : null });
        db.Add(gr); db.SaveChanges();
        return (db, user, po, gr, laptop, paper);
    }

    // ------------------------------------------------------------------ chi phí mua hàng
    [Fact]
    public void Allocation_follows_value_or_quantity_and_sums_exactly()
    {
        var lines = new[] { new LandedCostRules.Basis(1, 2, 40_000_000), new LandedCostRules.Basis(2, 10, 800_000), new LandedCostRules.Basis(3, 0, 0) };
        var byValue = LandedCostRules.Allocate(1_000_001, lines, AllocationMethod.ByValue);
        Assert.Equal(1_000_001, byValue.Sum(x => x.Amount));
        Assert.Equal((1, 980_393m), byValue[0]);   // 40/40.8 làm tròn + phần lẻ dồn vào dòng lớn nhất
        var byQty = LandedCostRules.Allocate(1_200, lines, AllocationMethod.ByQuantity);
        Assert.Equal(new[] { (1, 200m), (2, 1_000m) }, byQty);
        Assert.Equal(new[] { (1, 50m), (2, 50m) }, LandedCostRules.Allocate(100, new[] { new LandedCostRules.Basis(1, 1, 0), new LandedCostRules.Basis(2, 1, 0) }, AllocationMethod.ByValue));
        Assert.Equal("Ngày chứng từ chi phí không được trước ngày nhận hàng.", LandedCostRules.Validate(10, 1, DateTime.Today.AddDays(-3), DateTime.Today.AddDays(-1)));
    }

    [Fact]
    public void Landed_cost_raises_average_cost_only_while_stock_remains()
    {
        var d = DateTime.Today;
        var r = StockValuation.Compute(new[]
        {
            new ValFlow(1, 1, d.AddDays(-5), ValKind.Receipt, 10, 100),
            new ValFlow(1, 1, d.AddDays(-5), ValKind.Cost, 0, 200),      // cùng ngày: tính sau phiếu nhận
            new ValFlow(1, 1, d.AddDays(-4), ValKind.Issue, 5, 0, 1),
            new ValFlow(1, 2, d.AddDays(-5), ValKind.Cost, 0, 999),      // chưa có hàng: không vào tồn
            new ValFlow(1, 2, d.AddDays(-4), ValKind.Receipt, 1, 10),
        });
        Assert.Equal(600m, r.MovementCost[1]);
        Assert.Equal(new ItemValue(5, 600, 120), r.Items[(1, 1)]);
        Assert.Equal(10m, r.Items[(1, 2)].Value);
    }

    [Fact]
    public async Task Landed_cost_document_allocates_feeds_valuation_and_accounting_and_can_be_cancelled()
    {
        var (db, user, po, gr, laptop, paper) = Seed();
        var before = await StockValuation.LoadAsync(db);
        var c = As(new LandedCostsController(db, TestDb.Settings()), db, user.Id);
        var res = await c.Create(new LandedCostForm { GoodsReceiptId = gr.Id, Amount = 408_000, VatAmount = 32_640, ProviderName = "Vận tải ABC", Date = DateTime.Today });
        Assert.IsType<RedirectToActionResult>(res);
        var lc = await db.LandedCosts.Include(x => x.Lines).SingleAsync();
        Assert.Equal(new[] { 400_000m, 8_000m }, lc.Lines.OrderBy(l => l.GoodsReceiptLineId).Select(l => l.Amount));
        var after = await StockValuation.LoadAsync(db);
        Assert.Equal(before.Items[(1, laptop.Id)].Value + 400_000, after.Items[(1, laptop.Id)].Value);
        Assert.Equal(20_200_000m, after.Items[(1, laptop.Id)].AvgCost);

        var s = new AccountingSettings { CategoryAccounts = "IT=1531" };
        var j = AccountingRules.ForLandedCost(lc, new Vendor { Code = "", Name = "Vận tải ABC" }, new List<(string?, decimal)> { ("IT", 400_000), ("VPP", 8_000) }, s);
        Assert.True(j.Ok);
        Assert.Equal(new[] { ("1531", "331", 400_000m), ("156", "331", 8_000m), ("1331", "331", 32_640m) }, j.Lines.Select(l => (l.Debit, l.Credit, l.Amount)));
        Assert.False(AccountingRules.ForLandedCost(lc, new Vendor(), new List<(string?, decimal)> { ("IT", 1) }, s).Ok);

        Assert.Contains(await ReceiptCancellation.ProblemsAsync(db, gr, po), p => p.Contains("chi phí mua hàng"));
        await c.Cancel(lc.Id, "nhập nhầm");
        Assert.Equal(before.Items[(1, laptop.Id)].Value, (await StockValuation.LoadAsync(db)).Items[(1, laptop.Id)].Value);
        Assert.Empty(await ReceiptCancellation.ProblemsAsync(db, gr, po));
    }

    // ------------------------------------------------------------------ sổ tài sản
    [Fact]
    public void Straight_line_depreciation_by_month_stops_at_disposal()
    {
        var a = new FixedAsset { Cost = 1_000, UsefulLifeMonths = 3, DepreciationStart = new DateTime(2026, 1, 20), Status = AssetStatus.InUse };
        Assert.Equal(333m, AssetDepreciation.Monthly(a));
        Assert.Equal((0, 0m), (AssetDepreciation.Months(a, new DateTime(2025, 12, 31)), AssetDepreciation.Accumulated(a, new DateTime(2025, 12, 31))));
        Assert.Equal(666m, AssetDepreciation.Accumulated(a, new DateTime(2026, 2, 1)));
        Assert.Equal(1_000m, AssetDepreciation.Accumulated(a, new DateTime(2026, 3, 1)));   // tháng cuối lấy phần còn lại
        Assert.Equal(1_000m, AssetDepreciation.Accumulated(a, new DateTime(2027, 1, 1)));
        Assert.Equal(334m, AssetDepreciation.ForPeriod(a, new DateTime(2026, 3, 1), new DateTime(2026, 3, 31)));
        a.Status = AssetStatus.Disposed; a.DisposedDate = new DateTime(2026, 2, 10);
        Assert.Equal(333m, AssetDepreciation.Accumulated(a, new DateTime(2026, 12, 31)));   // không tính tháng thanh lý
        Assert.Equal("Tài sản đang hỏng – ghi nhận sửa xong trước khi bàn giao.", AssetMoves.Check(AssetStatus.Broken, AssetEventKind.Handover, 1, null));
        Assert.Null(AssetMoves.Check(AssetStatus.InStorage, AssetEventKind.Handover, null, "Phòng CNTT"));
        Assert.NotNull(AssetMoves.Check(AssetStatus.InStorage, AssetEventKind.Return, null, null));
    }

    [Fact]
    public async Task Assets_are_recorded_from_a_receipt_line_with_landed_cost_and_moved_through_their_life()
    {
        var (db, user, po, gr, laptop, _) = Seed();
        var c0 = As(new LandedCostsController(db, TestDb.Settings()), db, user.Id);
        await c0.Create(new LandedCostForm { GoodsReceiptId = gr.Id, Amount = 408_000, ProviderName = "Vận tải ABC", Date = DateTime.Today });
        var lineId = gr.Lines.Single(l => l.PurchaseOrderLine!.ItemId == laptop.Id).Id;
        var c = As(new FixedAssetsController(db, TestDb.Settings()), db, user.Id);
        var form = (FixedAssetForm)((ViewResult)await c.Create(lineId)).Model!;
        Assert.Equal((20_200_000m, 2, AssetKind.Tool, 12, "SN-A\nSN-B"), (form.Cost, form.Count, form.Kind, form.UsefulLifeMonths, form.Serials));   // dưới 30 triệu: công cụ dụng cụ
        form.Department = "Phòng CNTT";
        Assert.IsType<RedirectToActionResult>(await c.Create(form));
        var assets = await db.FixedAssets.OrderBy(a => a.Code).ToListAsync();
        Assert.Equal(new[] { "SN-A", "SN-B" }, assets.Select(a => a.SerialNo));
        Assert.All(assets, a => Assert.Equal((AssetStatus.InStorage, 20_200_000m, lineId), (a.Status, a.Cost, a.GoodsReceiptLineId!.Value)));
        form.Count = 1;
        await c.Create(form);
        Assert.Equal(2, await db.FixedAssets.CountAsync());   // dòng đã ghi tăng đủ

        var id = assets[0].Id;
        await c.Move(id, AssetEventKind.Handover, null, user.Id, "Phòng CNTT", "Tầng 3", null, "BB-01");
        Assert.Equal((AssetStatus.InUse, (int?)user.Id), (assets[0].Status, assets[0].HolderId));
        await c.Move(id, AssetEventKind.Broken, null, null, null, null, null, null);
        await c.Move(id, AssetEventKind.Handover, null, user.Id, null, null, null, null);
        Assert.Equal(AssetStatus.Broken, assets[0].Status);   // đang hỏng không bàn giao được
        await c.Move(id, AssetEventKind.Repaired, null, null, null, null, null, null);
        await c.Move(id, AssetEventKind.Dispose, null, null, null, null, 1_000_000, "Thanh lý");
        Assert.Equal((AssetStatus.Disposed, (decimal?)1_000_000m, (int?)null), (assets[0].Status, assets[0].DisposalValue, assets[0].HolderId));
        Assert.Equal(5, await db.FixedAssetEvents.CountAsync(e => e.FixedAssetId == id));   // ghi tăng, bàn giao, hỏng, sửa xong, thanh lý (bàn giao khi hỏng bị chặn)
        Assert.Contains(await ReceiptCancellation.ProblemsAsync(db, gr, po), p => p.Contains("tài sản"));

        var rep = await new StandardReports(db, Options.Create(new ProcurementSettings())).BuildAsync("fixed-assets", new ReportFilter { From = DateTime.Today.AddDays(-30), To = DateTime.Today });
        Assert.Equal("2", rep.Kpis[0].Value);
        Assert.Equal(2, rep.Tables[2].Rows.Count);
    }

    // ------------------------------------------------------------------ hóa đơn thay thế / điều chỉnh
    private static string Xml(string no, string? relKind = null, string relNo = "0000015", decimal qty = 2, decimal price = 20_000_000, string name = "Laptop văn phòng") =>
        "<HDon><DLHDon Id=\"data\"><TTChung><KHHDon>C26TAA</KHHDon><SHDon>" + no + "</SHDon><NLap>" + DateTime.Today.ToString("yyyy-MM-dd") + "</NLap>" +
        (relKind == null ? "" : "<TTHDLQuan><TCHDon>" + relKind + "</TCHDon><LHDCLQuan>1</LHDCLQuan><KHHDCLQuan>1C26TAA</KHHDCLQuan><SHDCLQuan>" + relNo + "</SHDCLQuan><NLHDCLQuan>2026-12-01</NLHDCLQuan></TTHDLQuan>") +
        "</TTChung><NDHDon><NBan><Ten>NCC</Ten><MST>" + Tax + "</MST></NBan>" +
        $"<DSHHDVu><HHDVu><TChat>1</TChat><THHDVu>{name}</THHDVu><SLuong>{qty}</SLuong><DGia>{price}</DGia><ThTien>{qty * price}</ThTien></HHDVu></DSHHDVu>" +
        $"<TToan><TgTCThue>{qty * price}</TgTCThue><TgTThue>{qty * price / 10}</TgTThue><TgTTTBSo>{qty * price * 1.1m}</TgTTTBSo></TToan></NDHDon></DLHDon></HDon>";

    private static IFormFile File(string xml)
    {
        var b = Encoding.UTF8.GetBytes(xml);
        return new FormFile(new MemoryStream(b), 0, b.Length, "file", "hd.xml") { Headers = new HeaderDictionary(), ContentType = "application/xml" };
    }

    [Fact]
    public void Related_invoice_information_is_read_and_drives_the_xml_check()
    {
        var d = EInvoiceXml.Parse(new MemoryStream(Encoding.UTF8.GetBytes(Xml("16", "2", qty: 1, price: -500_000))));
        Assert.Equal((2, "1C26TAA", "0000015", new DateTime(2026, 12, 1), true), (d.RelatedKind!.Value, d.RelatedSeries, d.RelatedNo, d.RelatedDate!.Value, d.IsDecrease));
        var po = new PurchaseOrder { Lines = { new PurchaseOrderLine { Id = 1, Description = "Laptop văn phòng", Quantity = 2, UnitPrice = 20_000_000 } } };
        var dec = InvoiceXmlCheck.Check(Encoding.UTF8.GetBytes(Xml("16", "2", qty: 1, price: -500_000)), new InvoiceForm(), po, Tax, Array.Empty<System.Security.Cryptography.X509Certificates.X509Certificate2>(), DateTime.Now, false, false);
        Assert.Contains("điều chỉnh giảm", dec.Error);
        var f = new InvoiceForm();
        var inc = InvoiceXmlCheck.Check(Encoding.UTF8.GetBytes(Xml("17", "2", qty: 1, price: 300_000)), f, po, Tax, Array.Empty<System.Security.Cryptography.X509Certificates.X509Certificate2>(), DateTime.Now, false, false);
        Assert.Null(inc.Error);
        Assert.Equal((true, (decimal?)300_000m, "17", 0), (f.PriceAdjustment, f.AdjustAmount, f.InvoiceNo, f.Lines.Count));
        var plain = new InvoiceForm { PriceAdjustment = true, AdjustAmount = 1, InvoiceNo = "18" };
        Assert.Contains("không phải hóa đơn điều chỉnh", InvoiceXmlCheck.Check(Encoding.UTF8.GetBytes(Xml("18")), plain, po, Tax, Array.Empty<System.Security.Cryptography.X509Certificates.X509Certificate2>(), DateTime.Now, false, false).Error);
    }

    [Fact]
    public async Task A_replacement_invoice_rejects_the_original_and_takes_its_place()
    {
        var (db, user, po, _, _, _) = Seed();
        var fin = new FinanceService(db, TestDb.Settings());
        var (orig, _, e0) = await InvoiceFactory.CreateAsync(db, fin, po, new InvoiceForm { PurchaseOrderId = po.Id }, File(Xml("15")), 2_000_000, user.Id, null);
        Assert.Null(e0); await db.SaveChangesAsync();
        Assert.Equal(InvoiceStatus.Matched, orig!.Status);
        // điều chỉnh tham chiếu hóa đơn không có trong hệ thống: từ chối
        var (_, _, eMissing) = await InvoiceFactory.CreateAsync(db, fin, po, new InvoiceForm { PurchaseOrderId = po.Id }, File(Xml("19", "2", relNo: "99", qty: 1, price: 100)), 2_000_000, user.Id, null);
        Assert.Contains("Không tìm thấy hóa đơn gốc", eMissing);
        var (rep, _, e1) = await InvoiceFactory.CreateAsync(db, fin, po, new InvoiceForm { PurchaseOrderId = po.Id }, File(Xml("16", "1")), 2_000_000, user.Id, null);
        Assert.Null(e1); await db.SaveChangesAsync();
        Assert.Equal((InvoiceStatus.Matched, InvoiceStatus.Rejected), (rep!.Status, orig.Status));   // không tính hóa đơn cũ vào số đã xuất
        Assert.Contains("Thay thế hóa đơn", rep.MatchNote);
        Assert.Contains("Bị thay thế", orig.DecisionNote);
        orig.Status = InvoiceStatus.Matched; rep.Status = InvoiceStatus.PaymentRequested; await db.SaveChangesAsync();
        var (_, _, e2) = await InvoiceFactory.CreateAsync(db, fin, po, new InvoiceForm { PurchaseOrderId = po.Id }, File(Xml("20", "1", relNo: "16")), 2_000_000, user.Id, null);
        Assert.Contains("đã đề nghị thanh toán", e2);
    }

    // ------------------------------------------------------------------ đọc hóa đơn PDF / ảnh
    [Fact]
    public void Reader_output_is_parsed_and_prefills_the_invoice_form()
    {
        var json = "{\"is_invoice\":true,\"series\":\"1c26taa\",\"number\":\"88\",\"date\":\"2026-12-02\",\"seller_name\":\"NCC\",\"seller_tax\":\"0309999999\",\"buyer_tax\":null,\"currency\":\"VND\"," +
                   "\"subtotal\":40800000,\"vat\":4080000,\"total\":44880000,\"lines\":[{\"name\":\"Laptop văn phòng\",\"unit\":\"Cái\",\"quantity\":2,\"unit_price\":20000000,\"amount\":40000000,\"vat_rate\":10}," +
                   "{\"name\":\"Giấy A4 Double A\",\"unit\":\"Ram\",\"quantity\":10,\"unit_price\":null,\"amount\":800000,\"vat_rate\":10},{\"name\":\"Ghi chú\",\"unit\":null,\"quantity\":null,\"unit_price\":null,\"amount\":null,\"vat_rate\":null}]}";
        var r = InvoiceReadParser.Parse(json);
        Assert.Null(r.Error);
        Assert.Equal(("1C26TAA", "88", 2, 80_000m), (r.Data!.Series, r.Data.No, r.Data.Lines.Count, r.Data.Lines[1].UnitPrice));
        Assert.Equal("Tệp không phải hóa đơn.", InvoiceReadParser.Parse("{\"is_invoice\":false}").Error);
        Assert.NotNull(InvoiceReadParser.Parse("không phải json").Error);

        var po = new PurchaseOrder { Id = 3, Vendor = new Vendor { TaxCode = Tax }, Lines =
        {
            new PurchaseOrderLine { Id = 11, Description = "Laptop văn phòng", Quantity = 2, UnitPrice = 20_000_000, SortOrder = 1 },
            new PurchaseOrderLine { Id = 12, Description = "Giấy A4", Quantity = 10, UnitPrice = 80_000, SortOrder = 2 },
            new PurchaseOrderLine { Id = 13, Description = "Chuột không dây", Quantity = 5, UnitPrice = 150_000, SortOrder = 3 }
        } };
        var (f, notes) = InvoiceDocs.Prefill(r.Data, po);
        Assert.Equal(new[] { 2m, 10m, 0m }, f.Lines.Select(l => l.Quantity));
        Assert.Equal(("88", (decimal?)4_080_000m), (f.InvoiceNo, f.VatAmount));
        Assert.Contains(notes, n => n.Contains("MST người bán"));
    }

    [Fact]
    public async Task A_read_document_opens_a_prefilled_form_and_is_attached_when_saved()
    {
        var (db, user, po, _, _, _) = Seed();
        db.Vendors.Single().TaxCode = Tax; db.SaveChanges();
        var reader = new FakeReader { Data = new EInvoiceData { No = "88", Series = "1C26TAA", Date = DateTime.Today, Vat = 4_000_000, SellerTax = Tax, Lines = { new EInvLine("Laptop văn phòng", "Cái", 2, 20_000_000, 40_000_000, 10) } } };
        var c = As(new InvoicesController(db, TestDb.Settings(), new FinanceService(db, TestDb.Settings())), db, user.Id, reader: reader);
        var pdf = Encoding.ASCII.GetBytes("%PDF-1.4 hoa don");
        var view = (ViewResult)await c.ReadDocument(po.Id, new FormFile(new MemoryStream(pdf), 0, pdf.Length, "file", "hd.pdf") { Headers = new HeaderDictionary(), ContentType = "application/pdf" });
        var f = (InvoiceForm)view.Model!;
        Assert.Equal(("Create", "88", 2m), (view.ViewName, f.InvoiceNo, f.Lines[0].Quantity));
        Assert.Equal("hd.pdf", c.ViewBag.DocName);
        var res = await c.Create(f, null, (string)c.ViewBag.DocData, "hd.pdf");
        Assert.IsType<RedirectToActionResult>(res);
        var inv = await db.Invoices.Include(i => i.Attachment).SingleAsync();
        Assert.Equal(("hd.pdf", "application/pdf"), (inv.FileName, inv.ContentType));
        Assert.Equal(pdf, inv.Attachment!.FileData);
        Assert.False(new ClaudeInvoiceReader(TestDb.Settings(), Microsoft.Extensions.Logging.Abstractions.NullLogger<ClaudeInvoiceReader>.Instance).Enabled);   // tắt mặc định
    }

    // ------------------------------------------------------------------ tồn kho theo kho
    [Fact]
    public async Task Inventory_health_can_be_narrowed_to_one_warehouse_and_count_other_outflows()
    {
        var (db, user, po, gr, laptop, paper) = Seed();
        var a = new Warehouse { CompanyId = 1, Code = "A", Name = "Kho A", IsDefault = true };
        var b = new Warehouse { CompanyId = 1, Code = "B", Name = "Kho B" };
        db.AddRange(a, b); db.SaveChanges();
        // phiếu nhận ở kho mặc định (A); chuyển 1 laptop sang B rồi xuất ở B; kiểm kê thiếu 1 ram giấy ở A
        db.AddRange(new StockMovement { CompanyId = 1, ItemId = laptop.Id, Type = StockMovementType.Adjust, Quantity = -1, WarehouseId = a.Id, Date = DateTime.Today, UserId = user.Id },
            new StockMovement { CompanyId = 1, ItemId = laptop.Id, Type = StockMovementType.Adjust, Quantity = 1, WarehouseId = b.Id, Date = DateTime.Today, UserId = user.Id },
            new StockMovement { CompanyId = 1, ItemId = laptop.Id, Type = StockMovementType.Issue, Quantity = 1, WarehouseId = b.Id, Date = DateTime.Today, UserId = user.Id, Department = "Phòng CNTT" },
            new StockMovement { CompanyId = 1, ItemId = paper.Id, Type = StockMovementType.Adjust, Quantity = -1, WarehouseId = a.Id, Date = DateTime.Today, UserId = user.Id });
        db.SaveChanges();
        var rep = new StandardReports(db, Options.Create(new ProcurementSettings()));
        var f = new ReportFilter { From = DateTime.Today.AddDays(-90), To = DateTime.Today, WarehouseId = b.Id };
        var onB = await rep.BuildAsync("inventory-health", f);
        Assert.Equal(("Kho", "Kho B"), (onB.Kpis[0].Label, onB.Kpis[0].Value));
        Assert.Empty(onB.Tables[2].Rows);   // ở B không còn hàng tồn
        f.WarehouseId = a.Id;
        var onA = await rep.BuildAsync("inventory-health", f);
        Assert.Equal(new[] { "LAP", "A4" }, onA.Tables[2].Rows.Select(r => (string)r[0]!));   // ở A chưa xuất gì
        f.IncludeOutflows = true;
        var withOut = await rep.BuildAsync("inventory-health", f);
        Assert.Empty(withOut.Tables[2].Rows);   // kiểm kê thiếu tính là xuất
    }
}

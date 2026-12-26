using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Tests;

public class QualityRulesTests
{
    [Fact]
    public void Evaluate_ClassifiesByDefects()
    {
        Assert.Equal(InspectionStatus.Pending, QualityRules.Evaluate(new[] { (0m, 0m) }));
        Assert.Equal(InspectionStatus.Passed, QualityRules.Evaluate(new[] { (10m, 0m), (5m, 0m) }));
        Assert.Equal(InspectionStatus.Conditional, QualityRules.Evaluate(new[] { (10m, 1m), (5m, 0m) }));
        Assert.Equal(InspectionStatus.Failed, QualityRules.Evaluate(new[] { (10m, 10m), (5m, 5m) }));
    }

    [Fact]
    public void Validate_RejectsBadNumbers_AndRequiresReasonForDefects()
    {
        Assert.Empty(QualityRules.Validate(new[] { ("A", 10m, 10m, 2m, (string?)"trầy xước") }));
        Assert.Contains("vượt số đã nhận", Assert.Single(QualityRules.Validate(new[] { ("A", 10m, 12m, 0m, (string?)null) })));
        Assert.Contains("vượt số đã kiểm", Assert.Single(QualityRules.Validate(new[] { ("A", 10m, 5m, 6m, (string?)"x") })));
        Assert.Contains("lý do", Assert.Single(QualityRules.Validate(new[] { ("A", 10m, 10m, 1m, (string?)" ") })));
        Assert.Contains("ít nhất một dòng", Assert.Single(QualityRules.Validate(new[] { ("A", 10m, 0m, 0m, (string?)null) })));
        Assert.Contains("âm", Assert.Single(QualityRules.Validate(new[] { ("A", 10m, -1m, 0m, (string?)null), ("B", 1m, 1m, 0m, (string?)null) })));
    }

    [Fact]
    public void RiskPoints_IgnoreSmallSamples_AndScaleWithDefectRate()
    {
        Assert.Equal(0, QualityRules.RiskPoints(5, 5));        // quá ít mẫu
        Assert.Equal(0, QualityRules.RiskPoints(100, 4));
        Assert.Equal(6, QualityRules.RiskPoints(100, 5));
        Assert.Equal(12, QualityRules.RiskPoints(100, 10));
        Assert.Equal(0.05m, QualityRules.DefectRate(200, 10));
    }

    [Fact]
    public void Serials_DetectDuplicatesAndOverCount()
    {
        Assert.Null(QualityRules.SerialError(null, 3));
        Assert.Null(QualityRules.SerialError("A1\nA2, A3", 3));
        Assert.Contains("trùng", QualityRules.SerialError("A1\na1", 5)!);
        Assert.Contains("chỉ nhận đạt 2", QualityRules.SerialError("A1\nA2\nA3", 2)!);
        Assert.Equal(new[] { "A1", "A2", "A3" }, QualityRules.ParseSerials("A1\r\nA2;A3"));
    }

    [Fact]
    public void Expiry_AndWarranty()
    {
        var d = new DateTime(2026, 5, 10);
        Assert.NotNull(QualityRules.ExpiryError(d, d));
        Assert.Null(QualityRules.ExpiryError(d.AddDays(1), d));
        Assert.Null(QualityRules.ExpiryError(null, d));
        Assert.Equal(new DateTime(2027, 5, 10), QualityRules.WarrantyEnd(d, 12));
        Assert.Null(QualityRules.WarrantyEnd(d, 0));
        Assert.Null(QualityRules.WarrantyEnd(d, null));
    }

    [Fact]
    public void VendorRisk_AddsIqcFactorOnlyWhenDefectRateIsHigh()
    {
        var ok = VendorRisk.Score(new RiskInput { Status = VendorStatus.Approved, Inspected = 100, Defect = 1 }, DateTime.Today);
        var bad = VendorRisk.Score(new RiskInput { Status = VendorStatus.Approved, Inspected = 100, Defect = 12 }, DateTime.Today);
        Assert.DoesNotContain(ok.Factors, f => f.Key == "iqc");
        Assert.Equal(12, bad.Factors.Single(f => f.Key == "iqc").Points);
        Assert.Equal(ok.Score + 12, bad.Score);
    }

    [Fact]
    public void Sod_FlagsReceiverWhoAlsoInspects()
    {
        var d = new SodData
        {
            Users = new() { [1] = "Kho", [2] = "QC" },
            Receipts = { new(5, "GRN-1", 10, 1, DateTime.Today), new(6, "GRN-2", 11, 1, DateTime.Today) },
            Inspections = { new(1, "KT-1", 5, 1, DateTime.Today), new(2, "KT-2", 6, 2, DateTime.Today) }
        };
        var v = Sod.Evaluate(d, new SodSettings()).Where(x => x.Rule == Sod.ReceiveInspect).ToList();
        Assert.Single(v); Assert.Equal("KT-1", v[0].DocNumber);
        Assert.DoesNotContain(Sod.Evaluate(d, new SodSettings { Rules = { new SodRuleSetting { Key = Sod.ReceiveInspect, Mode = SodMode.Off } } }), x => x.Rule == Sod.ReceiveInspect);
    }

    [Fact]
    public async Task Stock_ConfirmedReturnReducesOnHand_ButDraftDoesNot()
    {
        var db = TestDb.Create();
        var (u, v, _, _, laptop, _) = TestDb.Seed(db);
        var po = new PurchaseOrder { Number = "PO-S", VendorId = v.Id, BuyerId = u.Id, Status = PoStatus.Received, VatPercent = 10 };
        var line = new PurchaseOrderLine { ItemId = laptop.Id, Description = "Laptop", Quantity = 10, UnitPrice = 1_000_000, ReceivedQuantity = 10 };
        po.Lines.Add(line); po.Recalculate(); db.PurchaseOrders.Add(po); db.SaveChanges();
        var grn = new GoodsReceipt { Number = "GRN-S", PurchaseOrderId = po.Id, ReceiptDate = DateTime.Today.AddDays(-5), ReceivedById = u.Id };
        grn.Lines.Add(new GoodsReceiptLine { PurchaseOrderLineId = line.Id, QuantityAccepted = 10 });
        db.GoodsReceipts.Add(grn);
        db.ItemStockPolicies.Add(new ItemStockPolicy { ItemId = laptop.Id, TrackFrom = DateTime.Today.AddDays(-30), Opening = 2 });
        db.SaveChanges();
        Assert.Equal(12, (await Stock.LoadAsync(db, DateTime.Today, laptop.Id)).Single().OnHand);

        var draft = new VendorReturn { Number = "TH-1", PurchaseOrderId = po.Id, VendorId = v.Id, Status = ReturnStatus.Sent, CreatedById = u.Id };
        draft.Lines.Add(new VendorReturnLine { PurchaseOrderLineId = line.Id, Quantity = 3, UnitPrice = 1_000_000 });
        db.VendorReturns.Add(draft); db.SaveChanges();
        Assert.Equal(12, (await Stock.LoadAsync(db, DateTime.Today, laptop.Id)).Single().OnHand);   // chưa NCC xác nhận

        draft.Status = ReturnStatus.Confirmed; draft.ConfirmedAt = DateTime.Now; db.SaveChanges();
        Assert.Equal(9, (await Stock.LoadAsync(db, DateTime.Today, laptop.Id)).Single().OnHand);    // đã xác nhận: trừ 3
    }

    [Fact]
    public void CreditNote_CanApplyToPendingPayment_Rules()
    {
        var c = new VendorCreditNote { VendorId = 1, Total = 500_000, Status = CreditNoteStatus.Confirmed };
        Payment P(PaymentStatus s = PaymentStatus.Requested, int vendor = 1, decimal net = 2_000_000, PaymentType t = PaymentType.Invoice) => new() { VendorId = vendor, Status = s, NetAmount = net, Type = t };
        Assert.Null(CreditNoteApply.CanApplyToPending(c, P()));
        Assert.NotNull(CreditNoteApply.CanApplyToPending(c, P(PaymentStatus.Approved)));
        Assert.NotNull(CreditNoteApply.CanApplyToPending(c, P(vendor: 2)));
        Assert.NotNull(CreditNoteApply.CanApplyToPending(c, P(net: 400_000)));
        Assert.NotNull(CreditNoteApply.CanApplyToPending(c, P(t: PaymentType.Advance)));
        c.Status = CreditNoteStatus.Applied;
        Assert.NotNull(CreditNoteApply.CanApplyToPending(c, P()));
    }
}

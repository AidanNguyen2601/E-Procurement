using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.Extensions.Options;

namespace EProcurement.Tests;

public class ReturnRulesTests
{
    [Fact]
    public void Returnable_SubtractsPendingReturns_AndNeverNegative()
    {
        Assert.Equal(7, ReturnRules.Returnable(10, 3));
        Assert.Equal(0, ReturnRules.Returnable(5, 8));
    }

    [Fact]
    public void Validate_RequiresAtLeastOneLine_AndRejectsOverReturn()
    {
        Assert.Single(ReturnRules.Validate(new[] { ("A", 0m, 5m) }));                       // chưa nhập số lượng
        Assert.Empty(ReturnRules.Validate(new[] { ("A", 2m, 5m), ("B", 0m, 1m) }));
        Assert.Contains("vượt", Assert.Single(ReturnRules.Validate(new[] { ("A", 6m, 5m) })));
        Assert.Contains("âm", Assert.Single(ReturnRules.Validate(new[] { ("A", -1m, 5m), ("B", 1m, 5m) })));
    }

    [Fact]
    public void ApplyConfirmed_ReducesReceived_AndReopensFullyReceivedPo()
    {
        var po = new PurchaseOrder { Status = PoStatus.Received };
        var l1 = new PurchaseOrderLine { Id = 1, Quantity = 10, ReceivedQuantity = 10 }; var l2 = new PurchaseOrderLine { Id = 2, Quantity = 4, ReceivedQuantity = 4 };
        po.Lines.Add(l1); po.Lines.Add(l2);
        ReturnRules.ApplyConfirmed(po, new[] { new VendorReturnLine { PurchaseOrderLineId = 1, Quantity = 3 } });
        Assert.Equal(7, l1.ReceivedQuantity); Assert.Equal(4, l2.ReceivedQuantity);
        Assert.Equal(PoStatus.PartiallyReceived, po.Status);                                   // mở lại để NCC giao bù
    }

    [Fact]
    public void ApplyConfirmed_NeverGoesBelowZero()
    {
        var po = new PurchaseOrder { Status = PoStatus.PartiallyReceived };
        var l = new PurchaseOrderLine { Id = 1, Quantity = 10, ReceivedQuantity = 2 }; po.Lines.Add(l);
        ReturnRules.ApplyConfirmed(po, new[] { new VendorReturnLine { PurchaseOrderLineId = 1, Quantity = 5 } });
        Assert.Equal(0, l.ReceivedQuantity);
    }
}

public class CreditNoteRulesTests
{
    [Fact]
    public void Allocate_TakesWholeNotesInOrder_NeverExceedingAvailable()
    {
        var notes = new List<(int, decimal)> { (1, 3_000_000m), (2, 9_000_000m), (3, 1_000_000m) };
        var r = CreditNoteRules.Allocate(notes, 5_000_000);
        Assert.Equal(new[] { 1, 3 }, r.Ids);                  // bỏ qua chứng từ 2 vì vượt, vẫn lấy chứng từ 3 vừa
        Assert.Equal(4_000_000, r.Sum);
        Assert.Empty(CreditNoteRules.Allocate(notes, 0).Ids);
        Assert.Empty(CreditNoteRules.Allocate(new List<(int, decimal)> { (1, 0m), (2, -5m) }, 1_000).Ids);
    }

    [Fact]
    public void Validate_ChecksAmountsAndCeiling()
    {
        Assert.Null(CreditNoteRules.Validate(1_000_000, 100_000, 1_100_000, 5_000_000, 0));
        Assert.NotNull(CreditNoteRules.Validate(0, 0, 0, 5_000_000, 0));                    // tiền hàng phải > 0
        Assert.NotNull(CreditNoteRules.Validate(1_000_000, -1, 999_999, 5_000_000, 0));     // thuế âm
        Assert.NotNull(CreditNoteRules.Validate(1_000_000, 100_000, 1_000_000, 5_000_000, 0)); // tổng sai
        Assert.NotNull(CreditNoteRules.Validate(1_000_000, 100_000, 1_100_000, 5_000_000, 4_500_000)); // vượt trần cộng dồn
    }
}

public class FinanceToleranceAndCreditTests
{
    private static (Web.Data.EProcDbContext Db, PurchaseOrder Po, PurchaseOrderLine Line) PoReceived(decimal ordered, decimal received, decimal price)
    {
        var db = TestDb.Create();
        var (u, v, _, _, laptop, _) = TestDb.Seed(db);
        var po = new PurchaseOrder { Number = "PO-1", VendorId = v.Id, BuyerId = u.Id, Status = PoStatus.PartiallyReceived, VatPercent = 10 };
        var line = new PurchaseOrderLine { ItemId = laptop.Id, Description = "Laptop", Quantity = ordered, UnitPrice = price, ReceivedQuantity = received };
        po.Lines.Add(line); po.Recalculate();
        db.PurchaseOrders.Add(po); db.SaveChanges();
        return (db, po, line);
    }

    private static Invoice Inv(PurchaseOrder po, PurchaseOrderLine l, decimal qty, decimal price)
    {
        var i = new Invoice { Number = "HDV-1", VendorId = po.VendorId!.Value, PurchaseOrderId = po.Id, InvoiceNo = "1" };
        i.Lines.Add(new InvoiceLine { PurchaseOrderLineId = l.Id, Quantity = qty, UnitPrice = price, Amount = qty * price });
        i.SubTotal = qty * price; i.VatAmount = Math.Round(i.SubTotal * 0.1m, 0); i.Total = i.SubTotal + i.VatAmount;
        return i;
    }

    private static IOptions<ProcurementSettings> Tol(decimal qty, decimal price) =>
        Options.Create(new ProcurementSettings { MatchQtyTolerancePercent = qty, MatchPriceTolerancePercent = price });

    [Fact]
    public async Task Tolerance_AllowsSmallOverrun_ButNotBeyond()
    {
        var (db, po, l) = PoReceived(100, 100, 1_000_000);
        Assert.False((await new FinanceService(db).MatchAsync(Inv(po, l, 102, 1_000_000), po)).Ok);                 // không dung sai: lệch
        Assert.True((await new FinanceService(db, Tol(3, 0)).MatchAsync(Inv(po, l, 102, 1_000_000), po)).Ok);      // +2% ≤ 3%
        Assert.False((await new FinanceService(db, Tol(3, 0)).MatchAsync(Inv(po, l, 104, 1_000_000), po)).Ok);     // +4% > 3%
        Assert.True((await new FinanceService(db, Tol(0, 2)).MatchAsync(Inv(po, l, 100, 1_015_000), po)).Ok);      // giá +1,5% ≤ 2%
        Assert.False((await new FinanceService(db, Tol(0, 2)).MatchAsync(Inv(po, l, 100, 1_030_000), po)).Ok);     // giá +3% > 2%
    }

    [Fact]
    public async Task Proposal_DeductsConfirmedCreditNotesOfSameVendor_OnlyWhenTheyFit()
    {
        var (db, po, l) = PoReceived(10, 10, 1_000_000);
        var vid = po.VendorId!.Value;
        db.VendorCreditNotes.AddRange(
            new VendorCreditNote { Number = "GC-1", VendorId = vid, PurchaseOrderId = po.Id, CreditNoteNo = "A1", Total = 2_200_000, SubTotal = 2_000_000, VatAmount = 200_000, Status = CreditNoteStatus.Confirmed, CreatedById = po.BuyerId },
            new VendorCreditNote { Number = "GC-2", VendorId = vid, PurchaseOrderId = po.Id, CreditNoteNo = "A2", Total = 99_000_000, SubTotal = 90_000_000, VatAmount = 9_000_000, Status = CreditNoteStatus.Confirmed, CreatedById = po.BuyerId }, // quá lớn: không trừ
            new VendorCreditNote { Number = "GC-3", VendorId = vid, PurchaseOrderId = po.Id, CreditNoteNo = "A3", Total = 500_000, SubTotal = 500_000, Status = CreditNoteStatus.Received, CreatedById = po.BuyerId },  // chưa xác nhận
            new VendorCreditNote { Number = "GC-4", VendorId = vid, PurchaseOrderId = po.Id, CreditNoteNo = "A4", Total = 700_000, SubTotal = 700_000, Status = CreditNoteStatus.Applied, CreatedById = po.BuyerId });  // đã trừ
        db.SaveChanges();
        var p = await new FinanceService(db).ProposeAsync(Inv(po, l, 10, 1_000_000), po);
        Assert.Equal(2_200_000, p.CreditDeduction);
        Assert.Single(p.CreditNoteIds!);
        Assert.Equal(11_000_000 - 2_200_000, p.Net);
    }
}

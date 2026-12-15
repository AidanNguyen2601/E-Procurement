using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Tests;

/// <summary>Đổi giá đơn hàng sau khi đã có hóa đơn: tính chênh lệch, hóa đơn điều chỉnh tăng, đối chiếu lại</summary>
public class PriceSettlementTests
{
    private static readonly DateTime T0 = new(2026, 12, 1), T1 = T0.AddDays(1), T2 = T0.AddDays(2), T3 = T0.AddDays(3);
    private static BilledLine Bill(decimal price, decimal qty = 10, DateTime? at = null) => new(1, 1, qty, price, at ?? T0);
    private static PriceStep Step(decimal was, decimal now, DateTime at) => new(1, was, now, at);

    [Fact]
    public void Difference_compares_price_at_invoice_time_with_current_price()
    {
        Assert.Equal(200, PriceSettlement.LineDifference(Bill(100), new[] { Step(100, 120, T1) }));
        Assert.Equal(-100, PriceSettlement.LineDifference(Bill(100), new[] { Step(100, 90, T1) }));
        Assert.Equal(0, PriceSettlement.LineDifference(Bill(100, at: T2), new[] { Step(80, 100, T1) }));              // hóa đơn lập sau khi đổi giá
        Assert.Equal(0, PriceSettlement.LineDifference(Bill(120), new[] { Step(100, 120, T1) }));                      // NCC đã xuất theo giá mới từ trước
        Assert.Equal(50, PriceSettlement.LineDifference(Bill(100), new[] { Step(100, 120, T1), Step(120, 105, T2) })); // nhiều lần: lấy kết quả cuối
        Assert.Equal(0, PriceSettlement.LineDifference(Bill(100), new[] { Step(100, 120, T1), Step(120, 100, T2) }));
    }

    [Fact]
    public void Net_is_reduced_by_documents_already_recorded()
    {
        var steps = new[] { Step(100, 90, T1) };
        Assert.Equal(-100, PriceSettlement.Compute(steps, new[] { Bill(100) }, 0, 0).Net);
        Assert.Equal(0, PriceSettlement.Compute(steps, new[] { Bill(100) }, 100, 0).Net);
        // giảm giá, đã ghi có 100, rồi trả giá về như cũ: phải trả lại 100
        Assert.Equal(100, PriceSettlement.Compute(new[] { Step(100, 90, T1), Step(90, 100, T2) }, new[] { Bill(100) }, 100, 0).Net);
        Assert.Equal(0, PriceSettlement.Compute(Array.Empty<PriceStep>(), new[] { Bill(100) }, 50, 0).Net); // đơn chưa từng đổi giá
    }

    [Fact]
    public void Allocation_is_proportional_and_keeps_the_total()
    {
        var gap = new PriceGap(300, 0, 0, new Dictionary<int, decimal> { [1] = 100, [2] = 200, [3] = -5 }, Array.Empty<int>());
        var a = PriceSettlement.Allocate(gap, 100);
        Assert.Equal(new[] { (1, 33m), (2, 67m) }, a);
    }

    private static async Task<(EProcDbContext Db, PurchaseOrder Po)> Setup(InvoiceStatus status, decimal newPrice, string? accepted = null)
    {
        var db = new EProcDbContext(new DbContextOptionsBuilder<EProcDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.PurchaseOrders.Add(new PurchaseOrder { Id = 1, CompanyId = 1, Number = "PO", VendorId = 1, VatPercent = 10, Status = PoStatus.Received, Lines = { new() { Id = 1, Description = "a", Quantity = 10, ReceivedQuantity = 10, UnitPrice = 1000 } } });
        db.Invoices.Add(new Invoice { Id = 1, CompanyId = 1, Number = "HD1", InvoiceNo = "1", VendorId = 1, PurchaseOrderId = 1, SubTotal = 10000, VatAmount = 1000, Total = 11000, Status = status, DecisionNote = accepted, CreatedAt = T0, Lines = { new() { PurchaseOrderLineId = 1, Quantity = 10, UnitPrice = 1000, Amount = 10000 } } });
        await db.SaveChangesAsync();
        var po = await db.PurchaseOrders.Include(p => p.Lines).FirstAsync();
        var ch = PoChangeRules.Build(po, new[] { new PoLineInput(1, 10, newPrice) }, po.DeliveryDate, null, "x", 1, 1, T1);
        db.PurchaseOrderChanges.Add(ch);
        PoChangeRules.Apply(po, ch, T1);
        await db.SaveChangesAsync();
        return (db, po);
    }

    [Fact]
    public async Task Price_cut_flags_open_invoices_and_asks_for_credit()
    {
        var (db, po) = await Setup(InvoiceStatus.Matched, 900);
        var changed = await new FinanceService(db).RematchAsync(po, priceCut: true);
        Assert.Equal(InvoiceStatus.Exception, Assert.Single(changed).Invoice.Status);
        Assert.Equal(-1000, (await PriceSettlement.LoadAsync(db, 1)).Net);
        db.VendorCreditNotes.Add(new VendorCreditNote { CompanyId = 1, Number = "GC", CreditNoteNo = "c", VendorId = 1, PurchaseOrderId = 1, Kind = CreditNoteKind.PriceAdjustment, SubTotal = 1000, CreatedAt = T2 });
        await db.SaveChangesAsync();
        Assert.Equal(0, (await PriceSettlement.LoadAsync(db, 1)).Net);
    }

    [Fact]
    public async Task Price_rise_keeps_invoices_matched_and_allows_one_supplementary_invoice_up_to_the_gap()
    {
        var (db, po) = await Setup(InvoiceStatus.Paid, 1100);
        Assert.Empty(await new FinanceService(db).RematchAsync(po, priceCut: false));
        Assert.Equal(1000, (await PriceSettlement.LoadAsync(db, 1)).Net);
        var fin = new FinanceService(db);
        Invoice Adj(decimal amount) => new() { CompanyId = 1, Number = "HD2", InvoiceNo = "2", VendorId = 1, PurchaseOrderId = 1, IsPriceAdjustment = true, SubTotal = amount, VatAmount = amount / 10, Total = amount * 1.1m, CreatedAt = T3, Lines = { new() { PurchaseOrderLineId = 1, Amount = amount } } };
        Assert.True((await fin.MatchAsync(Adj(1000), po)).Ok);
        Assert.False((await fin.MatchAsync(Adj(1001), po)).Ok);
        db.Invoices.Add(Adj(1000)); await db.SaveChangesAsync();
        Assert.Equal(0, (await PriceSettlement.LoadAsync(db, 1)).Net);
        Assert.False((await fin.MatchAsync(Adj(1000), po)).Ok); // không nhận hai lần
        // hóa đơn điều chỉnh không làm tăng số lượng đã có hóa đơn
        Assert.Equal(10, await db.InvoiceLines.SumAsync(l => l.Quantity));
    }

    [Fact]
    public async Task Invoice_accepted_by_the_director_is_not_reopened_when_price_rises()
    {
        var (db, po) = await Setup(InvoiceStatus.Matched, 1100, accepted: "chấp nhận");
        (await db.InvoiceLines.SingleAsync()).UnitPrice = 1500; await db.SaveChangesAsync();
        Assert.Empty(await new FinanceService(db).RematchAsync(po, priceCut: false));
        Assert.Single(await new FinanceService(db).RematchAsync(po, priceCut: true));
    }

    // ------------------------------------------------------------------ thêm mặt hàng
    private static PurchaseOrder Po(PoStatus st = PoStatus.Issued)
    {
        var po = new PurchaseOrder { Id = 1, OrderDate = T0, DeliveryDate = T3, VatPercent = 10, Status = st, VendorConfirmedAt = T0, Lines = { new() { Id = 1, ItemId = 5, Description = "a", Quantity = 10, UnitPrice = 100, SortOrder = 1, ReceivedQuantity = st == PoStatus.Received ? 10 : 0 } } };
        po.Recalculate(); return po;
    }
    private static PurchaseOrderChange With(PurchaseOrder po, params PoNewLine[] added) => PoChangeRules.Build(po, new[] { new PoLineInput(1, 10, 100) }, po.DeliveryDate, null, "x", 1, 1, T1, added);

    [Fact]
    public void New_item_always_needs_the_director_and_is_added_on_apply()
    {
        var po = Po(); var ch = With(po, new PoNewLine(6, "b", "Cái", 2, 50));
        Assert.Empty(PoChangeRules.Validate(po, ch));
        Assert.Contains("b", Assert.Single(PoChangeRules.ApprovalReasons(po, ch, 1_000_000, null, null, T1)));
        Assert.Equal(1210, ch.NewTotal);
        PoChangeRules.Apply(po, ch, T1);
        Assert.Equal(2, po.Lines.Count); Assert.Equal(1210, po.Total);
        Assert.Equal((6, 2), (po.Lines.Last().ItemId!.Value, po.Lines.Last().SortOrder));
        Assert.Same(po.Lines.Last(), ch.Lines.Last().PurchaseOrderLine);
        Assert.Contains("thêm b", PoChangeRules.Summary(ch));
    }

    [Fact]
    public void New_item_needs_quantity_price_and_must_not_duplicate()
    {
        var po = Po();
        Assert.NotEmpty(PoChangeRules.Validate(po, With(po, new PoNewLine(6, "b", null, 0, 50))));
        Assert.NotEmpty(PoChangeRules.Validate(po, With(po, new PoNewLine(6, "b", null, 1, 0))));
        Assert.NotEmpty(PoChangeRules.Validate(po, With(po, new PoNewLine(5, "a", null, 1, 50))));
    }

    [Fact]
    public void Fully_received_order_allows_price_only_and_keeps_status()
    {
        var po = Po(PoStatus.Received);
        Assert.NotEmpty(PoChangeRules.Validate(po, With(po, new PoNewLine(6, "b", null, 1, 50))));
        Assert.NotEmpty(PoChangeRules.Validate(po, PoChangeRules.Build(po, new[] { new PoLineInput(1, 11, 100) }, po.DeliveryDate, null, "x", 1, 1, T1)));
        var ch = PoChangeRules.Build(po, new[] { new PoLineInput(1, 10, 90) }, po.DeliveryDate, null, "x", 1, 1, T1);
        Assert.Empty(PoChangeRules.Validate(po, ch));
        Assert.Single(PoChangeRules.ApprovalReasons(po, ch, 1_000_000, null, null, T1)); // giảm giá hàng đã nhận vẫn phải duyệt
        PoChangeRules.Apply(po, ch, T1);
        Assert.Equal(PoStatus.Received, po.Status); Assert.NotNull(po.VendorConfirmedAt); Assert.Equal(990, po.Total);
    }
}

using System.Text;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.Extensions.Caching.Memory;
using Xunit;

namespace EProcurement.Tests;

public class AccountingExportTests
{
    private static readonly AccountingSettings S = new();
    private static readonly Vendor V = new() { Code = "NCC001", Name = "Công ty A", TaxCode = "0100000001" };

    private static Invoice Inv(decimal sub, decimal vat) => new() { Number = "HD-1", InvoiceNo = "0001", Series = "AB/26E", InvoiceDate = new DateTime(2026, 3, 5), SubTotal = sub, VatAmount = vat, Total = sub + vat };

    [Fact]
    public void Invoice_posts_expense_and_input_vat_against_payable_and_balances()
    {
        var r = AccountingRules.ForInvoice(Inv(1_000_000, 100_000), V, new[] { ((string?)"VPP", 1_000_000m) }, S);
        Assert.True(r.Ok);
        Assert.Equal(2, r.Lines.Count);
        Assert.Contains(r.Lines, l => l.Debit == "156" && l.Credit == "331" && l.Amount == 1_000_000);
        Assert.Contains(r.Lines, l => l.Debit == "1331" && l.Credit == "331" && l.Amount == 100_000);
        Assert.Equal(1_100_000, r.Debit);
    }

    [Fact]
    public void Invoice_splits_expense_by_category_account_and_absorbs_rounding()
    {
        var s = new AccountingSettings { CategoryAccounts = "VPP=6422\nIT = 2113\nbad line" };
        var r = AccountingRules.ForInvoice(Inv(1_000_000, 0), V, new[] { ((string?)"VPP", 300_000m), ("IT", 699_999m), (null, 0m) }, s);
        Assert.True(r.Ok);
        Assert.Equal(1_000_000, r.Lines.Sum(l => l.Amount));                       // chênh 1 đồng dồn vào nhóm lớn nhất
        Assert.Equal(300_000, r.Lines.Single(l => l.Debit == "6422").Amount);
        Assert.Equal(700_000, r.Lines.Single(l => l.Debit == "2113").Amount);
    }

    [Fact]
    public void Invoice_with_inconsistent_totals_or_lines_is_rejected_not_exported()
    {
        var bad = Inv(1_000_000, 100_000); bad.Total = 1_000_000;
        Assert.False(AccountingRules.ForInvoice(bad, V, new[] { ((string?)null, 1_000_000m) }, S).Ok);
        Assert.False(AccountingRules.ForInvoice(Inv(1_000_000, 0), V, new[] { ((string?)null, 400_000m) }, S).Ok);   // dòng lệch quá nhiều
        Assert.False(AccountingRules.ForInvoice(Inv(-5, 0), V, Array.Empty<(string?, decimal)>(), S).Ok);
        var noLines = AccountingRules.ForInvoice(Inv(500_000, 50_000), V, Array.Empty<(string?, decimal)>(), S);
        Assert.True(noLines.Ok); Assert.Equal(550_000, noLines.Debit);            // không có dòng: dồn vào TK mặc định
    }

    [Fact]
    public void Payment_debits_payable_by_cash_plus_every_other_settlement_component()
    {
        var p = new Payment { Number = "TT-1", PaidAt = new DateTime(2026, 4, 1), PaymentRef = "UNC9", Amount = 10_000_000, NetAmount = 8_000_000, PenaltyAmount = 500_000, EarlyDiscountAmount = 200_000, FctVatAmount = 600_000, FctCitAmount = 400_000, PitAmount = 300_000,
            AdvanceDeduction = 0 };
        var r = AccountingRules.ForPayment(p, V, S);
        Assert.True(r.Ok);
        Assert.All(r.Lines, l => Assert.Equal("331", l.Debit));
        Assert.Equal(8_000_000, r.Lines.Single(l => l.Credit == "112").Amount);
        Assert.Equal(500_000, r.Lines.Single(l => l.Credit == "711").Amount);
        Assert.Equal(200_000, r.Lines.Single(l => l.Credit == "515").Amount);
        Assert.Equal(600_000, r.Lines.Single(l => l.Credit == "3331").Amount);
        Assert.Equal(400_000, r.Lines.Single(l => l.Credit == "3334").Amount);
        Assert.Equal(300_000, r.Lines.Single(l => l.Credit == "3335").Amount);
        Assert.Equal(10_000_000, r.Debit);          // = tiền chi + phạt + chiết khấu + thuế; trừ tạm ứng / ghi có / giữ lại không có bút toán riêng
        Assert.Equal(new DateTime(2026, 4, 1), r.Lines[0].Date);
    }

    [Fact]
    public void Payment_with_only_cash_makes_a_single_line_and_rejects_negatives_or_zero()
    {
        Assert.Single(AccountingRules.ForPayment(new Payment { Number = "TT-2", NetAmount = 5, PaidAt = DateTime.Today }, V, S).Lines);
        Assert.False(AccountingRules.ForPayment(new Payment { Number = "TT-3", NetAmount = -1 }, V, S).Ok);
        Assert.False(AccountingRules.ForPayment(new Payment { Number = "TT-4" }, V, S).Ok);
    }

    [Fact]
    public void Credit_note_reverses_expense_and_input_vat()
    {
        var c = new VendorCreditNote { Number = "GC-1", CreditNoteNo = "AD01", NoteDate = new DateTime(2026, 3, 9), SubTotal = 200_000, VatAmount = 20_000, Total = 220_000 };
        var r = AccountingRules.ForCreditNote(c, V, S);
        Assert.True(r.Ok); Assert.All(r.Lines, l => Assert.Equal("331", l.Debit));
        Assert.Contains(r.Lines, l => l.Credit == "156" && l.Amount == 200_000);
        Assert.Contains(r.Lines, l => l.Credit == "1331" && l.Amount == 20_000);
    }

    [Fact]
    public void Settings_validation_and_category_map()
    {
        Assert.Empty(new AccountingSettings().Validate());
        Assert.NotEmpty(new AccountingSettings { Payable = "33a" }.Validate());
        Assert.NotEmpty(new AccountingSettings { Bank = "" }.Validate());
        Assert.NotEmpty(new AccountingSettings { CategoryAccounts = "VPP=abc" }.Validate());
        Assert.Equal("6422", new AccountingSettings { CategoryAccounts = "vpp=6422" }.ExpenseFor("VPP"));
        Assert.Equal("156", new AccountingSettings().ExpenseFor("ZZZ"));
    }

    [Fact]
    public void Csv_has_bom_quotes_commas_and_plain_numbers()
    {
        var l = new JournalLine(new DateTime(2026, 1, 2), "Hóa đơn", "HD-1", "Mua \"A\", loại 1", "156", "331", 1234567, "NCC001", "Cty, A", "0100000001", null);
        var b = AccountingRules.Csv(new[] { l });
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, b.Take(3).ToArray());
        var text = Encoding.UTF8.GetString(b, 3, b.Length - 3);
        Assert.Contains("02/01/2026,Hóa đơn,HD-1,\"Mua \"\"A\"\", loại 1\",156,331,1234567,NCC001,\"Cty, A\",0100000001,", text);
        Assert.Equal(2, text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.NotEmpty(AccountingRules.Xlsx(new[] { l }, "t"));
    }

    [Fact]
    public async Task Service_exports_each_document_once_and_batch_can_be_rebuilt()
    {
        using var db = TestDb.Create(); var (u, v, _, vpp, _, paper) = TestDb.Seed(db);
        var po = new PurchaseOrder { Number = "PO-1", VendorId = v.Id, BuyerId = u.Id }; po.Lines.Add(new PurchaseOrderLine { ItemId = paper.Id, Description = "Giấy", Quantity = 10, UnitPrice = 80_000 }); db.PurchaseOrders.Add(po); db.SaveChanges();
        var inv = new Invoice { Number = "HD-1", VendorId = v.Id, PurchaseOrderId = po.Id, InvoiceNo = "1", InvoiceDate = new DateTime(2026, 3, 5), SubTotal = 800_000, VatAmount = 80_000, Total = 880_000, Status = InvoiceStatus.Matched };
        inv.Lines.Add(new InvoiceLine { PurchaseOrderLineId = po.Lines.First().Id, Quantity = 10, UnitPrice = 80_000, Amount = 800_000 });
        var draft = new Invoice { Number = "HD-2", VendorId = v.Id, PurchaseOrderId = po.Id, InvoiceNo = "2", InvoiceDate = new DateTime(2026, 3, 6), SubTotal = 1, VatAmount = 0, Total = 1, Status = InvoiceStatus.Received };
        var pay = new Payment { Number = "TT-1", VendorId = v.Id, Status = PaymentStatus.Paid, PaidAt = new DateTime(2026, 3, 20), NetAmount = 880_000, Amount = 880_000, RequestedById = u.Id };
        db.AddRange(inv, draft, pay); db.SaveChanges();
        var cache = new MemoryCache(new MemoryCacheOptions());
        var store = new SettingsStore(db, cache);
        await store.SaveAsync(AccountingExportService.SettingsKey, new AccountingSettings { CategoryAccounts = "VPP=6422" });
        var svc = new AccountingExportService(db, store);

        var p = await svc.BuildAsync(new DateTime(2026, 3, 1), new DateTime(2026, 3, 31));
        Assert.Single(p.InvoiceIds); Assert.Single(p.PaymentIds);        // hóa đơn "Đã nhận" chưa được xuất
        Assert.Contains(p.Lines, l => l.Debit == "6422" && l.Amount == 800_000);          // ánh xạ nhóm hàng VPP
        Assert.Equal(880_000 + 880_000, p.Total);

        var b = await svc.CommitAsync(p, new DateTime(2026, 3, 1), new DateTime(2026, 3, 31), u.Id, "đợt thử");
        Assert.StartsWith("KT", b.Number); Assert.Equal(p.Lines.Count, b.LineCount);
        Assert.Equal(0, (await svc.BuildAsync(new DateTime(2026, 3, 1), new DateTime(2026, 3, 31))).Documents);   // không xuất trùng
        var again = await svc.BuildAsync(b.FromDate, b.ToDate, b.Id);
        Assert.Equal(p.Lines.Count, again.Lines.Count); Assert.Equal(p.Total, again.Total);
        Assert.Equal(0, (await svc.BuildAsync(new DateTime(2026, 4, 1), new DateTime(2026, 4, 30))).Documents);  // ngoài kỳ
        Assert.False(db.Invoices.Single(i => i.Number == "HD-2").AccountingBatchId.HasValue);
    }
}

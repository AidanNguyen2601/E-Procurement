using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>Cổng NCC – công nợ và thanh toán: hóa đơn đã gửi, hạn thanh toán, khoản đã chi / đang xử lý, hóa đơn ghi có (chỉ dữ liệu của chính NCC)</summary>
public class PortalPaymentsController : PortalControllerBase
{
    public PortalPaymentsController(EProcDbContext db) : base(db) { }

    public class Page
    {
        public List<Invoice> Invoices { get; set; } = new();
        public Dictionary<int, Payment> PaymentByInvoice { get; set; } = new();
        public List<Payment> Payments { get; set; } = new();
        public List<VendorCreditNote> CreditNotes { get; set; } = new();
        public decimal Outstanding { get; set; }
        public decimal Overdue { get; set; }
        public decimal PaidThisYear { get; set; }
        public int Year { get; set; }
    }

    public async Task<IActionResult> Index(int? year)
    {
        var y = year is >= 2000 and <= 2100 ? year.Value : DateTime.Today.Year;
        var vid = MyVendor.Id;
        var invoices = await Db.Invoices.AsNoTracking().Include(i => i.PurchaseOrder).Where(i => i.VendorId == vid && i.Status != InvoiceStatus.Rejected)
            .OrderByDescending(i => i.InvoiceDate).Take(300).ToListAsync();
        var ids = invoices.Select(i => i.Id).ToList();
        var pays = await Db.Payments.AsNoTracking().Where(p => p.VendorId == vid && p.Status != PaymentStatus.Rejected).OrderByDescending(p => p.RequestedAt).Take(300).ToListAsync();
        var page = new Page
        {
            Year = y, Invoices = invoices, Payments = pays,
            PaymentByInvoice = pays.Where(p => p.InvoiceId != null && ids.Contains(p.InvoiceId.Value)).GroupBy(p => p.InvoiceId!.Value).ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.Status == PaymentStatus.Paid).ThenByDescending(p => p.RequestedAt).First()),
            CreditNotes = await Db.VendorCreditNotes.AsNoTracking().Where(c => c.VendorId == vid && (c.Status == CreditNoteStatus.Confirmed || c.Status == CreditNoteStatus.Applied)).OrderByDescending(c => c.NoteDate).Take(100).ToListAsync()
        };
        var open = invoices.Where(i => i.Status != InvoiceStatus.Paid).ToList();
        page.Outstanding = open.Sum(i => i.Total);
        page.Overdue = open.Where(i => i.DueDate < DateTime.Today).Sum(i => i.Total);
        page.PaidThisYear = pays.Where(p => p.Status == PaymentStatus.Paid && p.PaidAt?.Year == y).Sum(p => p.NetAmount);
        ViewData["Title"] = "Công nợ & thanh toán";
        return View(page);
    }
}

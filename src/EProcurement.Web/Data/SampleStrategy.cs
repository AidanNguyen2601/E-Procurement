using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Data;

/// <summary>Dữ liệu mẫu chiết khấu thanh toán sớm, điều chỉnh Kraljic và mẫu RFx. Mọi bản ghi mang dấu "[Mẫu] ".</summary>
public static class SampleStrategy
{
    public const string Marker = "[Mẫu] ";

    public static async Task<List<string>> LoadAsync(EProcDbContext db)
    {
        var done = new List<string>();
        using var _noAudit = AuditScope.Suppress();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Username == "buyer");
        if (user == null) return done;
        var today = DateTime.Today;

        // chiết khấu thanh toán sớm: điều khoản mặc định cho 3 NCC có hóa đơn nhiều nhất + điều khoản riêng cho vài hóa đơn chưa thanh toán
        var vendorIds = await db.Invoices.Where(i => i.PurchaseOrder!.Number.StartsWith(SampleDataSeeder.Prefix)).GroupBy(i => i.VendorId).OrderByDescending(g => g.Count()).Select(g => g.Key).Take(3).ToListAsync();
        var terms = new[] { (2.0m, 10), (1.5m, 15), (1.0m, 10) };
        for (var k = 0; k < vendorIds.Count; k++)
        {
            var v = await db.Vendors.FindAsync(vendorIds[k]);
            if (v != null && v.EarlyDiscountPercent == 0) { v.EarlyDiscountPercent = terms[k].Item1; v.EarlyDiscountDays = terms[k].Item2; }
        }
        var open = await db.Invoices.Where(i => i.PurchaseOrder!.Number.StartsWith(SampleDataSeeder.Prefix) && i.Status != InvoiceStatus.Paid && i.Status != InvoiceStatus.Rejected && i.EarlyDiscountPercent == null)
            .OrderByDescending(i => i.InvoiceDate).Take(4).ToListAsync();
        var n = 0;
        foreach (var i in open)
        {
            var net = (int)(i.DueDate.Date - i.InvoiceDate.Date).TotalDays; var since = (int)(today - i.InvoiceDate.Date).TotalDays;
            var days = Math.Min(net - 5, since + 5);
            if (days < 1) continue;
            i.EarlyDiscountPercent = n % 2 == 0 ? 2m : 1m; i.EarlyDiscountDays = days; n++;
        }
        await db.SaveChangesAsync();
        if (vendorIds.Count > 0) done.Add($"Điều khoản chiết khấu thanh toán sớm cho {vendorIds.Count} nhà cung cấp và {n} hóa đơn");

        // điều chỉnh Kraljic: nâng một nhóm hàng đòn bẩy lên chiến lược
        if (!await db.KraljicOverrides.AnyAsync(o => o.Note.StartsWith(Marker)))
        {
            var res = await new KraljicService(db).AnalyzeAsync(new DateTime(today.Year, 1, 1), today);
            var pick = res.FirstOrDefault(r => r.Final == KraljicQuadrant.Leverage && !r.Overridden);
            if (pick != null)
            {
                db.KraljicOverrides.Add(new KraljicOverride { CategoryName = pick.Category, Quadrant = KraljicQuadrant.Strategic, Note = Marker + "Nhóm này ảnh hưởng trực tiếp đến vận hành, chuyển sang quan hệ đối tác chiến lược", SetById = user.Id });
                await db.SaveChangesAsync(); done.Add("1 điều chỉnh phân loại Kraljic");
            }
        }

        // mẫu RFx có sẵn
        if (!await db.RfxTemplates.AnyAsync())
        {
            foreach (var t in RfxRules.Defaults()) { t.Description = Marker + t.Description; t.CreatedById = user.Id; db.RfxTemplates.Add(t); }
            await db.SaveChangesAsync(); done.Add("3 mẫu RFx (RFI / RFQ / RFP)");
        }
        return done;
    }

    public static async Task RemoveAsync(EProcDbContext db)
    {
        await db.KraljicOverrides.Where(o => o.Note.StartsWith(Marker)).ExecuteDeleteAsync();
        var ids = await db.RfxTemplates.Where(t => t.Description != null && t.Description.StartsWith(Marker)).Select(t => t.Id).ToListAsync();
        await db.RfxTemplateItems.Where(i => ids.Contains(i.TemplateId)).ExecuteDeleteAsync();
        await db.RfxTemplates.Where(t => ids.Contains(t.Id)).ExecuteDeleteAsync();
    }
}

using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Tests;

public class SampleBulkTests
{
    private static async Task<EProcDbContext> LoadedAsync()
    {
        var db = TestDb.Create(); TestDb.Seed(db);
        if (!await db.Users.AnyAsync(u => u.Role == AppRoles.Approver && u.Department == "Ká»¹ thuáº­t")) { db.Users.Add(new AppUser { Username = "tp.kythuat", FullName = "TP", Role = AppRoles.Approver, Department = "Ká»¹ thuáº­t", PasswordHash = "x" }); db.Users.Add(new AppUser { Username = "nv.kythuat", FullName = "NV", Role = AppRoles.Requester, Department = "Ká»¹ thuáº­t", PasswordHash = "x" }); await db.SaveChangesAsync(); }
        var done = await SampleBulk.LoadAsync(db, new PasswordHasher<AppUser>());
        Assert.NotEmpty(done);
        return db;
    }

    [Fact]
    public async Task Bulk_load_creates_volume_once_with_unique_numbers_and_valid_tax_codes()
    {
        var db = await LoadedAsync();
        Assert.True(await db.Vendors.CountAsync(v => v.Code.StartsWith(SampleBulk.VendorPrefix)) >= 40);
        Assert.True(await db.Items.CountAsync(i => i.Code.StartsWith(SampleBulk.ItemPrefix)) >= 70);
        Assert.True(await db.PurchaseOrders.CountAsync(p => p.Number.StartsWith("MAU-PO-B")) > 250);
        var nums = await db.PurchaseOrders.Select(p => p.Number).ToListAsync(); Assert.Equal(nums.Count, nums.Distinct().Count());
        var inv = await db.Invoices.Select(i => i.Number).ToListAsync(); Assert.Equal(inv.Count, inv.Distinct().Count());
        Assert.All(await db.Vendors.Where(v => v.Code.StartsWith(SampleBulk.VendorPrefix)).ToListAsync(), v => Assert.True(TaxCode.FormatOk(v.TaxCode) && TaxCode.ChecksumOk(v.TaxCode), v.TaxCode));
        Assert.Empty(await SampleBulk.LoadAsync(db, new PasswordHasher<AppUser>()));      // nạp lại: bỏ qua
    }

    [Fact]
    public async Task Bulk_documents_are_consistent_with_each_other()
    {
        var db = await LoadedAsync();
        var pos = await db.PurchaseOrders.Include(p => p.Lines).Where(p => p.Number.StartsWith("MAU-PO-B")).ToListAsync();
        Assert.All(pos.SelectMany(p => p.Lines), l => Assert.InRange(l.ReceivedQuantity, 0, l.Quantity));
        Assert.All(pos.Where(p => p.Status == PoStatus.Received), p => Assert.All(p.Lines, l => Assert.Equal(l.Quantity, l.ReceivedQuantity)));
        var invs = await db.Invoices.Include(i => i.Lines).Where(i => i.Number.StartsWith("MAU-HDV-B")).ToListAsync();
        Assert.NotEmpty(invs); Assert.All(invs, i => Assert.Equal(i.SubTotal + i.VatAmount, i.Total));
        var pays = await db.Payments.Where(p => p.Number.StartsWith("MAU-TT-B")).ToListAsync();
        Assert.NotEmpty(pays); Assert.Contains(pays, p => p.Status == PaymentStatus.Paid); Assert.All(pays.Where(p => p.Status == PaymentStatus.Paid), p => Assert.NotNull(p.PaymentRef));
        Assert.Contains(await db.Vendors.ToListAsync(), v => v.Status == VendorStatus.Suspended || v.Status == VendorStatus.Pending);
    }

    [Fact]
    public async Task Bulk_gives_enough_history_for_demand_forecast()
    {
        var db = await LoadedAsync();
        var rows = await Stock.LoadAsync(db, DateTime.Today);
        Assert.True(rows.Count >= 15);
        var id = rows[0].Item.Id; var moves = await db.StockMovements.Where(m => m.ItemId == id).ToListAsync();
        Assert.NotNull(DemandForecast.Run(DemandForecast.MonthlySeries(moves.Select(m => (m.Date, m.Quantity)), DateTime.Today).SkipWhile(v => v == 0).ToArray()));
    }
}

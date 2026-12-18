using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace EProcurement.Web.Infrastructure;

/// <summary>Ghi chứng từ kho vào kỳ đã khóa sổ</summary>
public class InventoryLockedException : InvalidOperationException
{
    public InventoryLockedException(DateTime lockedThrough, DateTime date)
        : base(I18n.T("Kho đã khóa sổ đến hết ngày {0} – không ghi được chứng từ ngày {1}. Kế toán / Giám đốc mở lại kỳ nếu cần sửa.", lockedThrough.ToString("dd/MM/yyyy"), date.ToString("dd/MM/yyyy"))) { }
}

/// <summary>
/// Khóa sổ kho theo tháng: sau khi khóa, mọi thay đổi làm đổi số lượng hoặc giá trị của kỳ đã khóa (xuất, nhập, chuyển, kiểm kê, hủy phiếu nhận,
/// sửa tồn đầu kỳ) bị chặn ngay khi lưu, nên số liệu và giá vốn các kỳ đã báo cáo không đổi nữa.
/// </summary>
public static class InventoryLock
{
    public static DateTime MonthEnd(DateTime d) => new DateTime(d.Year, d.Month, 1).AddMonths(1).AddDays(-1);

    /// <summary>Ngày khóa sổ đang có hiệu lực của từng pháp nhân</summary>
    public static Dictionary<int, DateTime> Active(IEnumerable<InventoryClose> closes) =>
        closes.Where(c => c.ReopenedAt == null).GroupBy(c => c.CompanyId).ToDictionary(g => g.Key, g => g.Max(c => c.PeriodEnd).Date);

    /// <summary>Lý do không khóa được kỳ (null = được)</summary>
    public static string? CloseProblem(DateTime periodEnd, DateTime today, DateTime? lockedThrough)
    {
        if (periodEnd.Date != MonthEnd(periodEnd).Date) return I18n.T("Chỉ khóa sổ theo tháng (ngày cuối tháng).");
        if (periodEnd.Date >= today.Date) return I18n.T("Chỉ khóa được tháng đã kết thúc.");
        if (lockedThrough is DateTime l && periodEnd.Date <= l) return I18n.T("Kỳ này đã nằm trong phần đã khóa sổ (đến {0}).", l.ToString("dd/MM/yyyy"));
        return null;
    }

    private record Touch(int CompanyId, DateTime Date);

    /// <summary>Gọi trong SaveChanges: ném <see cref="InventoryLockedException"/> nếu có thay đổi chạm vào kỳ đã khóa</summary>
    public static void Guard(EProcDbContext db)
    {
        var touches = new List<Touch>();
        static DateTime? Orig(EntityEntry e, string p) => e.State == EntityState.Added ? null : (DateTime?)e.OriginalValues[p];
        // đánh dấu đã xuất bút toán không làm đổi số lượng / giá trị
        static bool OnlyBookkeeping(EntityEntry e) => e.State == EntityState.Modified && e.Properties.Where(p => p.IsModified).All(p => p.Metadata.Name == nameof(StockMovement.AccountingBatchId));
        foreach (var e in db.ChangeTracker.Entries<StockMovement>().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted && !OnlyBookkeeping(e)))
        {
            touches.Add(new(e.Entity.CompanyId, e.Entity.Date));
            if (Orig(e, nameof(StockMovement.Date)) is DateTime o) touches.Add(new(e.Entity.CompanyId, o));
        }
        foreach (var e in db.ChangeTracker.Entries<GoodsReceipt>().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            touches.Add(new(e.Entity.CompanyId, e.Entity.ReceiptDate));
            if (Orig(e, nameof(GoodsReceipt.ReceiptDate)) is DateTime o) touches.Add(new(e.Entity.CompanyId, o));
        }
        foreach (var e in db.ChangeTracker.Entries<LandedCost>().Where(e => e.State is EntityState.Added or EntityState.Deleted
                     || e.State == EntityState.Modified && (e.Property(nameof(LandedCost.CancelledAt)).IsModified || e.Property(nameof(LandedCost.Date)).IsModified || e.Property(nameof(LandedCost.Amount)).IsModified)))
        {
            touches.Add(new(e.Entity.CompanyId, e.Entity.Date));
            if (Orig(e, nameof(LandedCost.Date)) is DateTime o) touches.Add(new(e.Entity.CompanyId, o));
        }
        foreach (var e in db.ChangeTracker.Entries<VendorReturn>().Where(e => e.State == EntityState.Modified && e.Property(nameof(VendorReturn.Status)).IsModified && e.Entity.Status == ReturnStatus.Confirmed))
            touches.Add(new(e.Entity.CompanyId, e.Entity.ConfirmedAt ?? e.Entity.ReturnDate));
        foreach (var e in db.ChangeTracker.Entries<ItemStockPolicy>().Where(e => e.State == EntityState.Modified
                     && (e.Property(nameof(ItemStockPolicy.Opening)).IsModified || e.Property(nameof(ItemStockPolicy.OpeningUnitCost)).IsModified || e.Property(nameof(ItemStockPolicy.TrackFrom)).IsModified)))
        {
            var from = (DateTime)e.OriginalValues[nameof(ItemStockPolicy.TrackFrom)]!;
            touches.Add(new(e.Entity.CompanyId, from < e.Entity.TrackFrom ? from : e.Entity.TrackFrom));
        }
        if (touches.Count == 0) return;
        var companies = touches.Select(t => t.CompanyId).Distinct().ToList();
        var locks = Active(db.InventoryCloses.IgnoreQueryFilters().AsNoTracking().Where(c => companies.Contains(c.CompanyId) && c.ReopenedAt == null).ToList());
        foreach (var t in touches)
            if (locks.TryGetValue(t.CompanyId, out var through) && t.Date.Date <= through) throw new InventoryLockedException(through, t.Date);
    }
}

/// <summary>Kỳ đã khóa → thông báo thân thiện (web) / 409 (API), giống xung đột ghi đồng thời</summary>
public class InventoryLockFilter : IExceptionFilter
{
    public void OnException(ExceptionContext ctx)
    {
        if (ctx.Exception is not InventoryLockedException ex) return;
        if (ctx.HttpContext.Request.Path.StartsWithSegments("/api"))
            ctx.Result = new ObjectResult(new { error = ex.Message }) { StatusCode = 409 };
        else
        {
            var tempData = ctx.HttpContext.RequestServices.GetRequiredService<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataDictionaryFactory>().GetTempData(ctx.HttpContext);
            tempData["Error"] = ex.Message;
            var back = ctx.HttpContext.Request.Headers.Referer.ToString();
            ctx.Result = new LocalRedirectResult(Uri.TryCreate(back, UriKind.Absolute, out var u) && u.Host == ctx.HttpContext.Request.Host.Host ? u.PathAndQuery : "/");
        }
        ctx.ExceptionHandled = true;
    }
}

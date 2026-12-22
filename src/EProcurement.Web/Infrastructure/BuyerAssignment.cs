using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Phân công người mua cho đề nghị đã duyệt</summary>
public static class BuyerAssignment
{
    /// <summary>Người mua mặc định của nhóm hàng (đi ngược lên nhóm cha đến khi gặp nhóm có người phụ trách)</summary>
    public static int? DefaultFor(int? categoryId, IReadOnlyDictionary<int, (int? Parent, int? Buyer)> cats)
    {
        var seen = new HashSet<int>();
        while (categoryId is int c && seen.Add(c) && cats.TryGetValue(c, out var x))
        {
            if (x.Buyer != null) return x.Buyer;
            categoryId = x.Parent;
        }
        return null;
    }

    /// <summary>Người mua cho đề nghị: theo nhóm hàng của dòng có dự toán lớn nhất có người phụ trách</summary>
    public static int? Pick(IEnumerable<(int? CategoryId, decimal Amount)> lines, IReadOnlyDictionary<int, (int? Parent, int? Buyer)> cats) =>
        lines.OrderByDescending(l => l.Amount).Select(l => DefaultFor(l.CategoryId, cats)).FirstOrDefault(b => b != null);

    /// <summary>
    /// Gọi trong SaveChanges: đề nghị vừa chuyển sang Đã duyệt → ghi ApprovedAt; chưa có người mua thì giao theo nhóm hàng và báo người đó.
    /// </summary>
    public static void OnApproved(EProcDbContext db)
    {
        ClaimOnSourcing(db);
        var approved = db.ChangeTracker.Entries<PurchaseRequest>()
            .Where(e => e.Entity.Status == PrStatus.Approved && (e.State == EntityState.Added || e.State == EntityState.Modified && e.Property(nameof(PurchaseRequest.Status)).IsModified))
            .ToList();
        if (approved.Count == 0) return;
        List<(int Id, int? Parent, int? Buyer)>? catRows = null;
        foreach (var entry in approved)
        {
            var pr = entry.Entity;
            pr.ApprovedAt ??= DateTime.Now;
            if (pr.AssignedBuyerId != null || pr.ContractId != null) continue;
            catRows ??= db.Categories.AsNoTracking().Select(c => new { c.Id, c.ParentId, c.DefaultBuyerId }).AsEnumerable().Select(c => (c.Id, c.ParentId, c.DefaultBuyerId)).ToList();
            if (!catRows.Any(c => c.Buyer != null)) return;
            var cats = catRows.ToDictionary(c => c.Id, c => (c.Parent, c.Buyer));
            var lines = entry.Collection(p => p.Lines).IsLoaded || pr.Id == 0 ? pr.Lines.Select(l => (l.ItemId, l.Amount)).ToList()
                : db.PurchaseRequestLines.AsNoTracking().Where(l => l.PurchaseRequestId == pr.Id).Select(l => new { l.ItemId, l.Amount }).AsEnumerable().Select(l => (l.ItemId, l.Amount)).ToList();
            var itemIds = lines.Where(l => l.ItemId != null).Select(l => l.ItemId!.Value).Distinct().ToList();
            var itemCat = db.Items.AsNoTracking().Where(i => itemIds.Contains(i.Id)).Select(i => new { i.Id, i.CategoryId }).ToDictionary(i => i.Id, i => i.CategoryId);
            var buyer = Pick(lines.Select(l => (l.ItemId is int i ? itemCat.GetValueOrDefault(i) : null, l.Amount)), cats);
            if (buyer == null) continue;
            pr.AssignedBuyerId = buyer; pr.AssignedAt = DateTime.Now;
            db.Notifications.Add(new Notification { UserId = buyer.Value, Kind = NotificationKind.Action, Title = $"Được giao xử lý đề nghị {pr.Number}", Message = pr.Title,
                Url = $"/PurchaseRequests/Details/{pr.Id}", DocumentType = DocType.PR, DocumentId = pr.Id == 0 ? null : pr.Id });
        }
    }

    /// <summary>Lập RFQ / đơn hàng từ đề nghị chưa có người phụ trách: người lập nhận phụ trách đề nghị đó</summary>
    private static void ClaimOnSourcing(EProcDbContext db)
    {
        var claims = db.ChangeTracker.Entries<Rfq>().Where(e => e.State == EntityState.Added && e.Entity.PurchaseRequestId != null).Select(e => (e.Entity.PurchaseRequestId!.Value, e.Entity.BuyerId))
            .Concat(db.ChangeTracker.Entries<PurchaseOrder>().Where(e => e.State == EntityState.Added && e.Entity.PurchaseRequestId != null).Select(e => (e.Entity.PurchaseRequestId!.Value, e.Entity.BuyerId)))
            .Where(c => c.BuyerId > 0).ToList();
        foreach (var (prId, buyer) in claims.DistinctBy(c => c.Item1))
            if (db.PurchaseRequests.Find(prId) is { AssignedBuyerId: null } pr) { pr.AssignedBuyerId = buyer; pr.AssignedAt = DateTime.Now; }
    }

    /// <summary>Đề nghị đang chờ người mua xử lý (đã duyệt / đang mua)</summary>
    public static IQueryable<PurchaseRequest> OpenRequests(EProcDbContext db) =>
        db.PurchaseRequests.Where(p => p.Status == PrStatus.Approved || p.Status == PrStatus.Processing);
}

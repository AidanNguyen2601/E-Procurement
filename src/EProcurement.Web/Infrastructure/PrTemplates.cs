using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Một dòng chép từ đề nghị cũ; Note ≠ null khi cần người dùng để ý (mặt hàng ngừng dùng, giá đã đổi)</summary>
public record CopiedLine(int? ItemId, string Description, string? Unit, decimal Quantity, decimal Price, string? Note);

/// <summary>Dùng lại đề nghị cũ: sao chép sang đề nghị mới và đề nghị định kỳ</summary>
public static class PrTemplates
{
    /// <summary>Đặt hàng theo hợp đồng khung phải đi qua catalog hợp đồng (kiểm khối lượng còn lại), không chép được</summary>
    public static bool CanReuse(PurchaseRequest pr) => pr.ContractId == null;

    /// <summary>Giá lấy theo giá tham khảo hiện tại của danh mục (nếu có); mặt hàng ngừng dùng chuyển thành dòng tự nhập</summary>
    public static List<CopiedLine> Lines(PurchaseRequest source, IReadOnlyDictionary<int, Item> items) =>
        source.Lines.OrderBy(l => l.SortOrder).Select(l =>
        {
            if (l.ItemId is not int id) return new CopiedLine(null, l.Description, l.Unit, l.Quantity, l.EstimatedPrice, null);
            if (!items.TryGetValue(id, out var it) || !it.IsActive)
                return new CopiedLine(null, l.Description, l.Unit, l.Quantity, l.EstimatedPrice, I18n.T("\"{0}\" đã ngừng dùng trong danh mục", l.Description));
            var price = it.ReferencePrice > 0 ? it.ReferencePrice : l.EstimatedPrice;
            return new CopiedLine(id, l.Description, l.Unit, l.Quantity, price,
                price != l.EstimatedPrice ? I18n.T("\"{0}\" đổi giá {1} → {2}", l.Description, l.EstimatedPrice.ToMoney(), price.ToMoney()) : null);
        }).ToList();

    public static async Task<List<CopiedLine>> LinesAsync(EProcDbContext db, PurchaseRequest source)
    {
        var ids = source.Lines.Where(l => l.ItemId.HasValue).Select(l => l.ItemId!.Value).Distinct().ToList();
        return Lines(source, await db.Items.AsNoTracking().Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id));
    }

    private static DateTime Step(DateTime start, PrFrequency f, int n) => f switch
    {
        PrFrequency.Weekly => start.AddDays(7 * n), PrFrequency.Quarterly => start.AddMonths(3 * n),
        PrFrequency.Yearly => start.AddYears(n), _ => start.AddMonths(n)
    };

    /// <summary>Kỳ đầu tiên sau ngày <paramref name="after"/>, tính từ ngày bắt đầu (31/1 → 28/2 → 31/3, không trôi ngày)</summary>
    public static DateTime NextRun(DateTime start, PrFrequency f, DateTime after)
    {
        var n = 0;
        while (Step(start.Date, f, n) <= after.Date) n++;
        return Step(start.Date, f, n);
    }
}

/// <summary>Tạo đề nghị nháp từ lịch định kỳ (chạy nền và nút «Tạo ngay»)</summary>
public class PrScheduleService
{
    private readonly EProcDbContext _db;
    private readonly ILogger<PrScheduleService> _log;
    public PrScheduleService(EProcDbContext db, ILogger<PrScheduleService> log) { _db = db; _log = log; }

    public async Task<int> RunDueAsync(DateTime today)
    {
        var ids = await _db.PrSchedules.AsNoTracking().Where(s => s.IsActive && s.NextRunDate <= today.Date).OrderBy(s => s.Id).Select(s => s.Id).ToListAsync();
        var n = 0;
        foreach (var id in ids)
        {
            try { if (await RunAsync(id, today) != null) n++; }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "Đề nghị định kỳ {Id} lỗi", id);
                _db.ChangeTracker.Clear();
                var s = await _db.PrSchedules.FirstOrDefaultAsync(x => x.Id == id);
                if (s == null) continue;
                s.LastError = "Không tạo được đề nghị, hệ thống sẽ thử lại.";
                await _db.SaveChangesAsync();
            }
        }
        return n;
    }

    /// <summary>
    /// Tạo một đề nghị nháp. Đề nghị và ngày chạy kế tiếp lưu cùng một lần nên không tạo trùng. Máy chủ tắt qua nhiều kỳ thì chỉ tạo một đề nghị.
    /// null = lịch đã dừng (người phụ trách nghỉ, hết hạn).
    /// </summary>
    public async Task<PurchaseRequest?> RunAsync(int id, DateTime today, bool manual = false)
    {
        var s = await _db.PrSchedules.Include(x => x.Owner).Include(x => x.SourceRequest).ThenInclude(p => p!.Lines).FirstAsync(x => x.Id == id);
        if (!manual && s.EndDate < today.Date) { s.IsActive = false; await _db.SaveChangesAsync(); return null; }
        if (s.Owner is not { IsActive: true })
        {
            s.IsActive = false; s.LastError = "Người phụ trách đã bị khóa tài khoản – lịch tự dừng.";
            await _db.SaveChangesAsync();
            return null;
        }
        var src = s.SourceRequest!;
        var lines = await PrTemplates.LinesAsync(_db, src);
        // chạy nền không có pháp nhân đang chọn: lấy tiền tố số chứng từ theo pháp nhân của lịch
        var co = await _db.LegalEntities.AsNoTracking().FirstOrDefaultAsync(e => e.Id == s.CompanyId);
        LegalEntities.NumberPrefix.Value = co is { UseCodeInNumber: true } ? co.Code + "-" : null;
        var pr = new PurchaseRequest
        {
            CompanyId = s.CompanyId, Number = await DocNumbers.NextAsync(_db.PurchaseRequests.Select(p => p.Number), "PR"), Title = src.Title, Purpose = src.Purpose, Priority = src.Priority,
            RequesterId = s.OwnerId, Department = s.Owner.Department, RequestDate = today.Date, NeededDate = today.Date.AddDays(s.LeadDays), CreatedAt = DateTime.Now, Status = PrStatus.Draft
        };
        var i = 1;
        foreach (var l in lines)
            pr.Lines.Add(new PurchaseRequestLine { ItemId = l.ItemId, Description = l.Description, Unit = l.Unit, Quantity = l.Quantity, EstimatedPrice = l.Price, SortOrder = i++ });
        pr.Recalculate();
        _db.PurchaseRequests.Add(pr);
        s.LastRequest = pr; s.LastRunAt = DateTime.Now; s.LastError = null;
        if (!manual)
        {
            s.NextRunDate = PrTemplates.NextRun(s.StartDate, s.Frequency, today);
            if (s.EndDate < s.NextRunDate) s.IsActive = false;
        }
        await _db.SaveChangesAsync();

        var notes = lines.Where(l => l.Note != null).Select(l => l.Note).ToList();
        var comment = $"Theo mẫu {src.Number}" + (notes.Count > 0 ? ". " + string.Join("; ", notes) : "");
        _db.ApprovalHistories.Add(new ApprovalHistory { DocumentType = DocType.PR, DocumentId = pr.Id, UserId = s.OwnerId, Action = "Tạo nháp từ lịch định kỳ", Comment = comment.Length > 1000 ? comment[..1000] : comment, CreatedAt = DateTime.Now });
        if (!manual)
            _db.Notifications.Add(new Notification
            {
                UserId = s.OwnerId, Kind = NotificationKind.Action, Title = $"Đề nghị định kỳ {pr.Number} đã tạo nháp – kiểm tra và gửi duyệt", Message = pr.Title, Key = $"rec:PR:{pr.Id}",
                Url = NotificationService.UrlOf(DocType.PR, pr.Id), DocumentType = DocType.PR, DocumentId = pr.Id, CreatedAt = DateTime.Now
            });
        await _db.SaveChangesAsync();
        return pr;
    }
}

using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

/// <summary>
/// Đổi tài khoản ngân hàng nhà cung cấp: đề nghị (NCC qua cổng hoặc nhân viên) → bộ phận mua hàng gọi lại xác minh →
/// Giám đốc / Kế toán phê duyệt (khác người đề nghị và người xác minh). Chỉ khi duyệt tài khoản mới được áp vào hồ sơ NCC.
/// </summary>
[Authorize(Roles = AppRoles.Purchasing + "," + AppRoles.Director + "," + AppRoles.Accountant)]
public class VendorBankChangesController : ProcControllerBase
{
    public VendorBankChangesController(EProcDbContext db, IOptions<ProcurementSettings> s) : base(db, s) { }

    private static readonly string[] AllowedExt = { ".pdf", ".jpg", ".jpeg", ".png", ".doc", ".docx" };
    private bool IsApproverRole => User.IsInRole(AppRoles.Director) || User.IsInRole(AppRoles.Accountant);

    public async Task<IActionResult> Index(BankChangeStatus? status)
    {
        var q = Db.VendorBankChanges.AsNoTracking().Include(c => c.Vendor).Include(c => c.RequestedBy).Include(c => c.RequestedByVendorUser).AsQueryable();
        if (status.HasValue) q = q.Where(c => c.Status == status);
        ViewBag.Status = status;
        ViewBag.Counts = await Db.VendorBankChanges.GroupBy(c => c.Status).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        ViewBag.HoldDays = Settings.BankChangeHoldDays;
        ViewData["Title"] = "Đổi tài khoản ngân hàng NCC";
        return View(await q.OrderBy(c => c.Status == BankChangeStatus.Requested ? 0 : c.Status == BankChangeStatus.Verified ? 1 : 2).ThenByDescending(c => c.RequestedAt).Take(300).ToListAsync());
    }

    public async Task<IActionResult> Details(int id)
    {
        var c = await Db.VendorBankChanges.AsNoTracking().Include(x => x.Vendor).Include(x => x.RequestedBy).Include(x => x.RequestedByVendorUser)
            .Include(x => x.VerifiedBy).Include(x => x.DecidedBy).FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        ViewBag.CanVerify = c.Status == BankChangeStatus.Requested && User.IsPurchasing() && c.RequestedById != Me;
        ViewBag.CanDecide = c.Status == BankChangeStatus.Verified && IsApproverRole && c.RequestedById != Me && c.VerifiedById != Me;
        ViewBag.HoldDays = Settings.BankChangeHoldDays;
        ViewBag.History = await HistoryAsync(DocType.BankChange, id);
        ViewData["Title"] = "Đổi tài khoản NCC " + c.Vendor?.Code;
        return View(c);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    public async Task<IActionResult> Create(int vendorId)
    {
        var v = await Db.Vendors.AsNoTracking().FirstOrDefaultAsync(x => x.Id == vendorId);
        if (v == null) return NotFound();
        ViewData["Title"] = "Đề nghị đổi tài khoản – " + v.Name;
        return View(v);
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    [RequestSizeLimit(20 * 1024 * 1024)]
    public async Task<IActionResult> Create(int vendorId, string? bankName, string? bankAccount, string? reason, IFormFile? file)
    {
        var v = await Db.Vendors.FirstOrDefaultAsync(x => x.Id == vendorId);
        if (v == null) return NotFound();
        var err = BankChangeRules.ValidateRequest(v.BankName, v.BankAccount, bankName, bankAccount, file != null && file.Length > 0);
        if (err == null && file != null && !AllowedExt.Contains(Path.GetExtension(file.FileName).ToLowerInvariant())) err = "Định dạng file không được hỗ trợ (pdf, jpg, png, doc, docx).";
        if (err == null && file != null && file.Length > Settings.MaxAttachmentMb * 1024L * 1024) err = $"File vượt quá {Settings.MaxAttachmentMb} MB.";
        if (err == null && await Db.VendorBankChanges.AnyAsync(c => c.VendorId == vendorId && (c.Status == BankChangeStatus.Requested || c.Status == BankChangeStatus.Verified)))
            err = "NCC này đang có một đề nghị đổi tài khoản chưa xử lý xong.";
        if (err != null) { TempData["Error"] = I18n.T(err); return RedirectToAction(nameof(Create), new { vendorId }); }

        using var ms = new MemoryStream();
        await file!.CopyToAsync(ms);
        var c = new VendorBankChange
        {
            VendorId = vendorId, OldBankName = v.BankName, OldBankAccount = v.BankAccount, NewBankName = bankName!.Trim()[..Math.Min(100, bankName.Trim().Length)],
            NewBankAccount = BankFile.AccountOk(bankAccount), Reason = Cut(reason, 500), RequestedById = Me, RequestedAt = DateTime.Now,
            FileName = Path.GetFileName(file.FileName), ContentType = (file.ContentType ?? "application/octet-stream")[..Math.Min(100, (file.ContentType ?? "application/octet-stream").Length)], Size = file.Length, Data = ms.ToArray()
        };
        await Flag(c);
        Db.VendorBankChanges.Add(c);
        await Db.SaveChangesAsync();
        Log(DocType.BankChange, c.Id, "Lập đề nghị đổi tài khoản", $"{c.NewBankAccount} – {c.NewBankName}");
        await NotifyAsync(await UsersInAsync(AppRoles.Buyer, AppRoles.Admin), $"Đề nghị đổi tài khoản NCC: {v.Name}", "Chờ gọi lại xác minh", c, Me);
        await Db.SaveChangesAsync();
        // Đường dẫn thông báo cần mã đề nghị: cập nhật sau khi có Id
        await FixUrlsAsync(c);
        TempData["Success"] = I18n.T("Đã tạo đề nghị đổi tài khoản. Người khác thuộc bộ phận mua hàng phải gọi lại xác minh.");
        return RedirectToAction(nameof(Details), new { id = c.Id });
    }

    [Authorize(Roles = AppRoles.Purchasing)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Verify(int id, string? note)
    {
        var c = await Db.VendorBankChanges.Include(x => x.Vendor).FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        var err = BankChangeRules.CanVerify(c, Me, User.IsPurchasing(), note);
        if (err != null) { TempData["Error"] = I18n.T(err); return RedirectToAction(nameof(Details), new { id }); }
        if (await ConflictRules.BlockAsync(Db, Me, c.VendorId) is string block) { TempData["Error"] = block; return RedirectToAction(nameof(Details), new { id }); }
        c.Status = BankChangeStatus.Verified; c.VerifiedById = Me; c.VerifiedAt = DateTime.Now; c.VerifyNote = Cut(note, 500);
        Log(DocType.BankChange, id, "Đã gọi lại xác minh", c.VerifyNote);
        await NotifyAsync(await UsersInAsync(AppRoles.Director, AppRoles.Accountant), $"Đổi tài khoản NCC chờ phê duyệt: {c.Vendor?.Name}", c.NewBankName + " · " + c.NewBankAccount, c, Me);
        await Db.SaveChangesAsync();
        await FixUrlsAsync(c);
        TempData["Success"] = I18n.T("Đã ghi nhận xác minh. Chờ Giám đốc / Kế toán phê duyệt.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [RequireSignature(DocType.BankChange)]
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Decide(int id, bool approve, string? note)
    {
        var c = await Db.VendorBankChanges.Include(x => x.Vendor).FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        var err = BankChangeRules.CanDecide(c, Me, IsApproverRole, approve, note);
        if (err != null) { TempData["Error"] = I18n.T(err); return RedirectToAction(nameof(Details), new { id }); }
        if (await ConflictRules.BlockAsync(Db, Me, c.VendorId) is string block) { TempData["Error"] = block; return RedirectToAction(nameof(Details), new { id }); }
        c.DecidedById = Me; c.DecidedAt = DateTime.Now; c.DecisionNote = Cut(note, 500);
        if (approve)
        {
            c.Status = BankChangeStatus.Approved;
            await BankChangeRules.ApplyAsync(Db, c, c.DecidedAt.Value);
        }
        else c.Status = BankChangeStatus.Rejected;
        Log(DocType.BankChange, id, approve ? "Duyệt và áp dụng tài khoản mới" : "Từ chối đổi tài khoản", note);
        var targets = new List<int>();
        if (c.RequestedById.HasValue) targets.Add(c.RequestedById.Value);
        if (c.VerifiedById.HasValue) targets.Add(c.VerifiedById.Value);
        await NotifyAsync(targets, (approve ? "Đã duyệt đổi tài khoản NCC: " : "Từ chối đổi tài khoản NCC: ") + c.Vendor?.Name, c.NewBankName + " · " + c.NewBankAccount, c, Me);
        await Db.SaveChangesAsync();
        await FixUrlsAsync(c);
        TempData["Success"] = approve
            ? I18n.T("Đã áp dụng tài khoản mới cho {0}. Các khoản chi cho NCC này bị tạm giữ {1} ngày.", c.Vendor?.Name ?? "", Settings.BankChangeHoldDays)
            : I18n.T("Đã từ chối đề nghị.");
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id)
    {
        var c = await Db.VendorBankChanges.FirstOrDefaultAsync(x => x.Id == id);
        if (c == null) return NotFound();
        if (c.Status is not (BankChangeStatus.Requested or BankChangeStatus.Verified)) return BadRequest();
        if (!(User.IsAdmin() || c.RequestedById == Me)) return Forbid();
        c.Status = BankChangeStatus.Cancelled; c.DecidedById = Me; c.DecidedAt = DateTime.Now;
        Log(DocType.BankChange, id, "Hủy đề nghị");
        await Db.SaveChangesAsync();
        TempData["Success"] = I18n.T("Đã hủy đề nghị.");
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Letter(int id)
    {
        var c = await Db.VendorBankChanges.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.FileName, x.ContentType, x.Data }).FirstOrDefaultAsync();
        if (c == null || c.Data.Length == 0) return NotFound();
        return File(c.Data, c.ContentType, c.FileName);
    }

    // ---------------------------------------------------------------- hỗ trợ
    private static string? Cut(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(max, s.Trim().Length)];

    /// <summary>Ghi cảnh báo nếu tài khoản mới đang được NCC khác dùng</summary>
    private async Task Flag(VendorBankChange c)
    {
        var dups = await BankChangeRules.DuplicatesAsync(Db, c.VendorId, c.NewBankAccount);
        if (dups.Count > 0) c.DuplicateWarning = Cut("Tài khoản đang được NCC khác sử dụng: " + string.Join(", ", dups.Select(d => d.Code + " – " + d.Name)), 500);
    }

    private async Task<List<int>> UsersInAsync(params string[] roles) =>
        await Db.Users.Where(u => u.IsActive && roles.Contains(u.Role)).Select(u => u.Id).ToListAsync();

    private readonly List<Notification> _pending = new();

    private Task NotifyAsync(IEnumerable<int> users, string title, string? msg, VendorBankChange c, int actor)
    {
        foreach (var uid in users.Distinct().Where(u => u != actor))
        {
            var n = new Notification { UserId = uid, Kind = NotificationKind.Action, Title = title.Length > 200 ? title[..199] + "…" : title, Message = msg, CreatedAt = DateTime.Now };
            _pending.Add(n); Db.Notifications.Add(n);
        }
        return Task.CompletedTask;
    }

    private async Task FixUrlsAsync(VendorBankChange c)
    {
        if (_pending.Count == 0) return;
        foreach (var n in _pending) n.Url = $"/VendorBankChanges/Details/{c.Id}";
        _pending.Clear();
        await Db.SaveChangesAsync();
    }
}

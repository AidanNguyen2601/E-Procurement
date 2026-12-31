using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

public record MobileLogin(string? Username, string? Password, string? Code, string? Device);
public record MobileDecision(bool Approve, string? Comment, string? Password, string? SignKey = null);
public record MobilePassword(string? Username, string? CurrentPassword, string? NewPassword, string? Code);

/// <summary>
/// API cho ứng dụng điện thoại (thư mục mobile/). Chỉ nhận mã Bearer, không nhận cookie web nên không cần chống CSRF.
/// Quy tắc xem / duyệt dùng chung với web (<see cref="ApprovalRules"/>, <see cref="ApprovalDecisions"/>).
/// </summary>
[ApiController]
[MobileLanguage]
[Route("api/mobile")]
[Authorize(AuthenticationSchemes = MobileAuthHandler.SchemeName)]
public partial class MobileApiController : ControllerBase
{
    private const int Cap = 50;

    /// <summary>Số dòng mỗi nguồn trả về (mặc định 50, ứng dụng xin thêm bằng ?take=, tối đa 500) – để "tải thêm"</summary>
    private int PageSize => int.TryParse(Request.Query["take"], out var t) ? Math.Clamp(t, 1, 500) : Cap;
    private readonly EProcDbContext _db;
    private readonly ProcurementSettings _settings;
    private readonly SettingsStore _store;
    private readonly IPasswordHasher<AppUser> _hasher;

    public MobileApiController(EProcDbContext db, IOptions<ProcurementSettings> s, SettingsStore store, IPasswordHasher<AppUser> hasher)
    { _db = db; _settings = s.Value; _store = store; _hasher = hasher; }

    private int Me => User.GetUserId();
    private T Service<T>() where T : notnull => HttpContext.RequestServices.GetRequiredService<T>();
    private ObjectResult Fail(int status, string error, bool needCode = false) => StatusCode(status, new { error = I18n.T(error), needCode });

    /// <summary>Chức năng bị quản trị tắt cho vai trò này (Thiết lập → Phân quyền) thì ứng dụng điện thoại cũng không dùng được</summary>
    private async Task<bool> DeniedAsync(string feature)
    {
        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? "";
        return (await _store.GetAsync(SettingsStore.Permissions, () => new PermissionSettings())).IsDenied(feature, role);
    }

    // ------------------------------------------------------------------ đăng nhập
    [AllowAnonymous]
    [HttpPost("auth/login")]
    [EnableRateLimiting("mobile-login")]
    public async Task<IActionResult> Login(MobileLogin m)
    {
        var (user, failure) = await VerifyAsync(m.Username, m.Password, m.Code);
        if (user == null) return failure!;

        var sec = await _store.GetAsync(SettingsStore.Security, () => new SecuritySettings());
        var now = DateTime.Now;
        if (!user.TwoFactorEnabled && sec.Requires(user.Role)) return Fail(403, "Vai trò này bắt buộc xác thực hai lớp – bật trên web trước.");
        if (sec.MustChange(user.MustChangePassword, user.PasswordChangedAt, user.CreatedAt, now))
        {
            await _db.SaveChangesAsync();   // mã 2FA vừa dùng không dùng lại được
            return StatusCode(403, new { error = I18n.T("Bạn cần đổi mật khẩu trước khi tiếp tục."), mustChange = true });
        }

        var token = MobileSessions.NewToken();
        var device = m.Device?.Trim();
        _db.MobileSessions.Add(new MobileSession
        {
            UserId = user.Id, TokenHash = MobileSessions.Hash(token), Mfa = user.TwoFactorEnabled, Device = device?.Length > 100 ? device[..100] : device,
            CreatedAt = now, LastUsedAt = now, ExpiresAt = now + MobileSessions.Lifetime
        });
        user.FailedLogins = 0; user.LockoutEnd = null; user.LastLoginAt = now;
        await _db.SaveChangesAsync();
        return Ok(new { token, user = new { user.Username, user.FullName, user.Department, role = AppRoles.DisplayName(user.Role) } });
    }

    /// <summary>
    /// Đổi mật khẩu: dùng cả khi bị buộc đổi (chưa có phiên) nên xác thực bằng mật khẩu hiện tại (và mã 2FA), cùng khóa tài khoản như đăng nhập.
    /// Mọi phiên điện thoại cũ mất hiệu lực.
    /// </summary>
    [AllowAnonymous]
    [HttpPost("auth/password")]
    [EnableRateLimiting("mobile-login")]
    public async Task<IActionResult> ChangePassword(MobilePassword m)
    {
        var (user, failure) = await VerifyAsync(m.Username, m.CurrentPassword, m.Code);
        if (user == null) return failure!;
        var weak = PasswordPolicy.Check(m.NewPassword ?? "", user.Username, user.Email, m.NewPassword == m.CurrentPassword);
        if (weak.Count > 0)
        {
            await _db.SaveChangesAsync();
            return Fail(400, string.Join(" ", weak));
        }
        user.PasswordHash = _hasher.HashPassword(user, m.NewPassword!);
        user.PasswordChangedAt = DateTime.Now; user.MustChangePassword = false;
        user.FailedLogins = 0; user.LockoutEnd = null;
        await _db.SaveChangesAsync();
        UserLifecycle.InvalidateSession(Service<Microsoft.Extensions.Caching.Memory.IMemoryCache>(), user.Id);
        return Ok(new { message = I18n.T("Đổi mật khẩu thành công – đăng nhập bằng mật khẩu mới.") });
    }

    /// <summary>Kiểm tên đăng nhập, mật khẩu, mã 2FA; sai thì đếm và khóa như trên web. Người gọi lưu thay đổi.</summary>
    private async Task<(AppUser? User, IActionResult? Failure)> VerifyAsync(string? username, string? password, string? code)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == (username ?? ""));
        var sso = Service<IOptions<SsoOptions>>().Value;
        if (sso.Enabled && !sso.AllowLocalLogin && (user == null || user.Role != AppRoles.Admin))
            return (null, Fail(403, "Hệ thống dùng đăng nhập SSO – ứng dụng điện thoại chưa hỗ trợ."));
        if (user != null && LoginGuard.IsLocked(user.LockoutEnd)) return (null, Fail(401, LoginGuard.LockedMessage(user.LockoutEnd!.Value)));
        if (user == null || !user.IsActive || _hasher.VerifyHashedPassword(user, user.PasswordHash, password ?? "") == PasswordVerificationResult.Failed)
            return (null, await FailedAttemptAsync(user, "Tên đăng nhập hoặc mật khẩu không đúng, hoặc tài khoản đã bị khóa.", needCode: false));

        HttpContext.Items[AuditInterceptor.ActorKey] = (user.Id, user.Username);
        if (user.TwoFactorEnabled)
        {
            if (string.IsNullOrWhiteSpace(code)) return (null, Fail(401, "Nhập mã xác thực hai lớp.", needCode: true));
            var secret = Service<TwoFactorService>().UnprotectSecret(user.TwoFactorSecret);
            if (secret != null && Totp.Verify(secret, code, DateTimeOffset.UtcNow, user.TwoFactorLastStep, out var step)) user.TwoFactorLastStep = step;
            else if (!TwoFactorService.ConsumeRecovery(user, code)) return (null, await FailedAttemptAsync(user, "Mã xác thực không đúng hoặc đã hết hạn.", needCode: true));
        }
        return (user, null);
    }

    private async Task<IActionResult> FailedAttemptAsync(AppUser? user, string message, bool needCode)
    {
        if (user != null)
        {
            int failed = user.FailedLogins; DateTime? until = user.LockoutEnd;
            var locked = LoginGuard.Fail(ref failed, ref until);
            user.FailedLogins = failed; user.LockoutEnd = until;
            await _db.SaveChangesAsync();
            if (locked) return Fail(401, LoginGuard.LockedMessage(until!.Value));
        }
        return Fail(401, message, needCode);
    }

    [HttpPost("auth/logout")]
    public async Task<IActionResult> Logout()
    {
        var id = int.Parse(User.FindFirst(MobileAuthHandler.SessionClaim)!.Value);
        var s = await _db.MobileSessions.FirstOrDefaultAsync(x => x.Id == id);
        if (s != null) { s.RevokedAt = DateTime.Now; await _db.SaveChangesAsync(); }
        return Ok(new { });
    }

    // ------------------------------------------------------------------ trang chủ
    [HttpGet("me")]
    public async Task<IActionResult> Profile()
    {
        var entity = Service<CurrentEntity>();
        return Ok(new
        {
            username = User.Identity!.Name,
            fullName = User.FindFirst(ClaimsExtensions.FullNameClaim)?.Value,
            department = User.GetDepartment(),
            role = AppRoles.DisplayName(User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? ""),
            canApprove = User.IsAdmin() || User.IsInRole(AppRoles.Director) || User.IsInRole(AppRoles.Approver) || await Service<ApprovalFlowService>().IsFlowApproverAsync(User),
            canReceive = await MayReceiveAsync(),
            canCount = await MayStocktakeAsync(),
            canRequestStock = await MayRequestStockAsync(),
            canIssueStock = await MayIssueStockAsync(),
            requireSignature = _settings.RequireSignature,
            unread = await _db.Notifications.CountAsync(n => n.UserId == Me && n.ReadAt == null),
            // pháp nhân: gửi lại header X-Entity để chuyển
            entityId = entity.Id,
            allEntitiesAllowed = entity.IsGroupLevel && entity.Allowed.Count > 1,
            entities = entity.Allowed.Select(e => new { e.Id, e.Code, e.Name })
        });
    }

    [HttpGet("home")]
    public async Task<IActionResult> Dashboard()
    {
        var dash = Service<DashboardService>();
        var tasks = await dash.ViewAsync(new WidgetItem { Id = "tasks", Type = "tasks" }, User);
        var stats = new List<object>();
        foreach (var t in Dashboards.Catalog.Where(t => t.Key.StartsWith("kpi-", StringComparison.Ordinal) && DashboardService.CanSee(t, User)))
            if ((await dash.ViewAsync(new WidgetItem { Id = t.Key, Type = t.Key }, User)).Data is StatData s)
                stats.Add(new { key = t.Key, title = I18n.T(t.Title), value = s.Value, alert = s.Css == "text-danger" });
        return Ok(new
        {
            tasks = (tasks.Data as IEnumerable<RoleTask> ?? Enumerable.Empty<RoleTask>()).Select(x => new { label = I18n.T(x.Label), count = x.Count, alert = x.Alert }).ToList(),
            stats
        });
    }

    // ------------------------------------------------------------------ chờ tôi duyệt
    [HttpGet("approvals")]
    public async Task<IActionResult> Approvals()
    {
        var items = new List<object>();
        var others = new List<object>();
        if (await DeniedAsync("Approvals")) return Ok(new { items, others });
        // theo luồng cấu hình, người duyệt có thể thuộc bất kỳ vai trò nào
        var flows = Service<ApprovalFlowService>();
        var prFlow = await flows.PendingIdsAsync(User, DocType.PR); var poFlow = await flows.PendingIdsAsync(User, DocType.PO);
        var prSteps = await flows.StepTextAsync(DocType.PR, prFlow); var poSteps = await flows.StepTextAsync(DocType.PO, poFlow);
        static string Step(Dictionary<int, string> steps, int id) => steps.TryGetValue(id, out var s) ? " · " + I18n.T("Bước {0}", s) : "";

        if (!await DeniedAsync("PurchaseRequests"))
        {
            var prs = await ApprovalRules.PendingRequests(_db.PurchaseRequests.AsNoTracking(), User, prFlow)
                .OrderByDescending(p => p.Priority).ThenBy(p => p.SubmittedAt).Take(PageSize)
                .Select(p => new { p.Id, p.Number, p.Title, who = p.Requester!.FullName, p.Department, p.EstimatedTotal, p.SubmittedAt, p.Priority }).ToListAsync();
            items.AddRange(prs.Select(p => (object)new
            {
                type = "pr", p.Id, p.Number, p.Title, subtitle = $"{p.who} · {p.Department}" + Step(prSteps, p.Id), amount = p.EstimatedTotal,
                date = p.SubmittedAt, urgent = p.Priority >= PrPriority.Urgent
            }));
        }
        if (ApprovalRules.CanDecideOrders(User) || poFlow.Count > 0)
        {
            if (!await DeniedAsync("PurchaseOrders"))
            {
                var pos = await ApprovalRules.PendingOrders(_db.PurchaseOrders.AsNoTracking(), _db, User, poFlow).OrderBy(p => p.CreatedAt).Take(PageSize)
                    .Select(p => new { p.Id, p.Number, vendor = p.Vendor!.Name, buyer = p.Buyer!.FullName, p.Total, p.CreatedAt }).ToListAsync();
                items.AddRange(pos.Select(p => (object)new
                {
                    type = "po", p.Id, p.Number, title = p.vendor, subtitle = I18n.T("Người lập: {0}", p.buyer) + Step(poSteps, p.Id), amount = p.Total, date = (DateTime?)p.CreatedAt, urgent = false
                }));
            }
            await AddOtherApprovalsAsync(items);
            await AddMoreApprovalsAsync(items);
        }
        await AddStockRequestApprovalsAsync(items);
        // việc cần nhập nội dung dài: chỉ nhắc để mở web
        async Task Count(string label, Task<int> count) { var n = await count; if (n > 0) others.Add(new { label = I18n.T(label), count = n }); }
        if (ApprovalRules.CanDecideOrders(User) && !await DeniedAsync("Tenders"))
            await Count("Kiến nghị đấu thầu chưa giải quyết", _db.TenderComplaints.CountAsync(c => c.ResolvedAt == null && c.Tender!.Status == TenderStatus.Awarded));
        await Count("Báo cáo thẩm định được giao cho bạn", _db.TenderAppraisals.CountAsync(a => a.AppraiserId == Me && !a.IsVoid && a.CompletedAt == null && a.Tender!.Status == TenderStatus.PendingResultApproval));
        return Ok(new { items, others });
    }

    // ------------------------------------------------------------------ đề nghị mua hàng
    [HttpGet("purchase-requests/mine")]
    public async Task<IActionResult> MyRequests()
    {
        if (await DeniedAsync("PurchaseRequests")) return Forbid(MobileAuthHandler.SchemeName);
        var list = await _db.PurchaseRequests.AsNoTracking().Where(p => p.RequesterId == Me).OrderByDescending(p => p.CreatedAt).Take(PageSize)
            .Select(p => new { p.Id, p.Number, p.Title, p.EstimatedTotal, p.RequestDate, p.Status }).ToListAsync();
        return Ok(list.Select(p => new { p.Id, p.Number, p.Title, amount = p.EstimatedTotal, date = p.RequestDate, status = p.Status.GetDisplayName(), state = p.Status.ToString() }));
    }

    [HttpGet("purchase-requests/{id:int}")]
    public async Task<IActionResult> RequestDetail(int id)
    {
        if (await DeniedAsync("PurchaseRequests")) return Forbid(MobileAuthHandler.SchemeName);
        var pr = await _db.PurchaseRequests.Include(p => p.Requester).Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == id);
        if (pr == null) return NotFound(new { error = I18n.T("Không tìm thấy đề nghị.") });
        if (!ApprovalRules.CanView(pr, User) && !await ApprovalFlowService.IsApproverOfAsync(_db, User, DocType.PR, id)) return Forbid(MobileAuthHandler.SchemeName);
        var canDecide = await Service<ApprovalFlowService>().CanDecideRequestAsync(pr, User);
        var step = (await Service<ApprovalFlowService>().StepTextAsync(DocType.PR, new[] { id })).GetValueOrDefault(id);
        var decisions = Service<ApprovalDecisions>();
        var budget = canDecide ? await decisions.BudgetProblemAsync(pr) : null;
        var cfDefs = await CustomFieldStore.DefsAsync(_db, CustomFieldTarget.PurchaseRequest, activeOnly: false);
        var cfVals = await CustomFieldStore.ValuesAsync(_db, CustomFieldTarget.PurchaseRequest, id);
        var custom = cfDefs.Where(f => cfVals.ContainsKey(f.Id)).Select(f => (f.Label, (string?)CustomFieldStore.Display(f, cfVals[f.Id])));
        return Ok(new
        {
            type = "pr", pr.Id, pr.Number, title = pr.Title, status = pr.Status.GetDisplayName(), amount = pr.EstimatedTotal,
            fields = Fields(("Người đề nghị", pr.Requester?.FullName), ("Phòng ban", pr.Department), ("Ngày đề nghị", pr.RequestDate.ToString("dd/MM/yyyy")),
                ("Ngày cần hàng", pr.NeededDate.ToString("dd/MM/yyyy")), ("Mức độ", pr.Priority.GetDisplayName()), ("Mục đích", pr.Purpose), ("Bước duyệt", step))
                .Concat(custom.Select(c => (object)new { label = c.Label, value = c.Item2 })),
            lines = pr.Lines.OrderBy(l => l.SortOrder).Select(l => new { l.Description, l.Unit, l.Quantity, price = l.EstimatedPrice, l.Amount }),
            history = await HistoryAsync(DocType.PR, id),
            canDecide, warning = budget, warningBlocks = budget != null && decisions.BudgetBlocks,
            // người đề nghị mở lại bản nháp / bị từ chối để sửa trên điện thoại
            edit = pr.RequesterId != Me || pr.Status is not (PrStatus.Draft or PrStatus.Rejected) ? null : new
            {
                pr.Title, pr.NeededDate, priority = (int)pr.Priority, pr.Purpose,
                custom = cfVals.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value),
                lines = pr.Lines.OrderBy(l => l.SortOrder).Select(l => new { l.ItemId, l.Description, l.Unit, l.Quantity, price = l.EstimatedPrice })
            }
        });
    }

    [HttpPost("purchase-requests/{id:int}/decision")]
    public async Task<IActionResult> DecideRequest(int id, MobileDecision m)
    {
        if (await DeniedAsync("PurchaseRequests")) return Forbid(MobileAuthHandler.SchemeName);
        var pr = await _db.PurchaseRequests.FirstOrDefaultAsync(p => p.Id == id);
        if (pr == null) return NotFound(new { error = I18n.T("Không tìm thấy đề nghị.") });
        if (!await Service<ApprovalFlowService>().CanDecideRequestAsync(pr, User)) return Fail(409, "Đề nghị này không còn chờ bạn duyệt.");
        return await DecideAsync(DocType.PR, id, m, () => Service<ApprovalDecisions>().RequestAsync(pr, User, m.Approve, m.Comment), () => $"{pr.Number}: {pr.Status.GetDisplayName()}.");
    }

    // ------------------------------------------------------------------ đơn mua hàng
    [HttpGet("purchase-orders/{id:int}")]
    public async Task<IActionResult> Order(int id)
    {
        if ((!ApprovalRules.CanViewOrders(User) && !await ApprovalFlowService.IsApproverOfAsync(_db, User, DocType.PO, id)) || await DeniedAsync("PurchaseOrders")) return Forbid(MobileAuthHandler.SchemeName);
        var po = await _db.PurchaseOrders.AsNoTracking().Include(p => p.Vendor).Include(p => p.Buyer).Include(p => p.PurchaseRequest).Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == id);
        if (po == null) return NotFound(new { error = I18n.T("Không tìm thấy đơn hàng.") });
        var step = (await Service<ApprovalFlowService>().StepTextAsync(DocType.PO, new[] { id })).GetValueOrDefault(id);
        var reasons = string.Join("; ", new[] { po.PriceDeviationReason, po.StandardPriceReason }.Where(x => !string.IsNullOrWhiteSpace(x)));
        return Ok(new
        {
            type = "po", po.Id, po.Number, title = po.Vendor?.Name, status = po.Status.GetDisplayName(), amount = po.Total,
            fields = Fields(("Nhà cung cấp", po.Vendor?.Name), ("Người lập", po.Buyer?.FullName), ("Từ đề nghị", po.PurchaseRequest?.Number),
                ("Ngày đặt hàng", po.OrderDate.ToString("dd/MM/yyyy")), ("Ngày giao hàng", po.DeliveryDate.ToString("dd/MM/yyyy")),
                ("Địa điểm giao", po.DeliveryAddress), ("Thanh toán", po.PaymentTerms), ("Thuế GTGT", $"{po.VatPercent:0.##}%"), ("Bước duyệt", step)),
            lines = po.Lines.OrderBy(l => l.SortOrder).Select(l => new { l.Description, l.Unit, l.Quantity, price = l.UnitPrice, l.Amount }),
            history = await HistoryAsync(DocType.PO, id),
            canDecide = await Service<ApprovalFlowService>().CanDecideOrderAsync(po, User),
            warning = reasons.Length == 0 ? null : I18n.T("Lý do vượt giá: {0}", reasons), warningBlocks = false
        });
    }

    [HttpPost("purchase-orders/{id:int}/decision")]
    public async Task<IActionResult> DecideOrder(int id, MobileDecision m)
    {
        if ((!ApprovalRules.CanDecideOrders(User) && !await ApprovalFlowService.IsApproverOfAsync(_db, User, DocType.PO, id)) || await DeniedAsync("PurchaseOrders")) return Forbid(MobileAuthHandler.SchemeName);
        var po = await _db.PurchaseOrders.FirstOrDefaultAsync(p => p.Id == id);
        if (po == null) return NotFound(new { error = I18n.T("Không tìm thấy đơn hàng.") });
        if (!await Service<ApprovalFlowService>().CanDecideOrderAsync(po, User)) return Fail(409, "Đơn hàng này không còn chờ duyệt.");
        return await DecideAsync(DocType.PO, id, m, () => Service<ApprovalDecisions>().OrderAsync(po, User, m.Approve, m.Comment), () => $"{po.Number}: {po.Status.GetDisplayName()}.");
    }

    /// <summary>Cùng trình tự như web: ký bằng mật khẩu → áp quy tắc → ghi nhật ký → lưu chữ ký → thông báo</summary>
    private async Task<IActionResult> DecideAsync(DocType type, int id, MobileDecision m, Func<Task<Decision>> decide, Func<string> done)
    {
        if (await CheckSignatureAsync(m) is IActionResult badSign) return badSign;
        var decision = await decide();
        if (!decision.Ok) return Fail(400, decision.Error!);
        var history = ApprovalLog.Entry(User, type, id, decision.Action, decision.Comment);
        _db.ApprovalHistories.Add(history);
        try { await _db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { return Fail(409, "Chứng từ vừa được người khác xử lý – tải lại rồi thử lại."); }

        if (_settings.RequireSignature)
            await Service<SignatureService>().SignAsync(type, id, Me, SignaturePassword.Label(m.Approve, type), HttpContext.Connection.RemoteIpAddress?.ToString(), Request.Headers.UserAgent.ToString());
        try { await Service<NotificationService>().OnEventsAsync(new List<DocEvent> { new(type, id, Me, history.Action, history.Comment) }); }
        catch (Exception ex)
        {
            // Thông báo lỗi không được làm hỏng nghiệp vụ đã lưu
            Service<ILogger<MobileApiController>>().LogWarning(ex, "Không tạo được thông báo");
        }
        HttpContext.RequestServices.GetService<PushKick>()?.Request();   // đẩy ngay như khi duyệt trên web
        return Ok(new { message = done() });
    }

    // ------------------------------------------------------------------ thông báo
    [HttpGet("notifications")]
    public async Task<IActionResult> Notifications()
    {
        var list = await _db.Notifications.AsNoTracking().Where(n => n.UserId == Me).OrderByDescending(n => n.CreatedAt).Take(PageSize)
            .Select(n => new { n.Id, n.Title, n.Message, n.CreatedAt, n.ReadAt, n.DocumentType, n.DocumentId }).ToListAsync();
        return Ok(list.Select(n => new
        {
            n.Id, n.Title, n.Message, date = n.CreatedAt, read = n.ReadAt != null,
            // chỉ các loại chứng từ mở được trong ứng dụng
            type = KindOf(n.DocumentType), documentId = n.DocumentId
        }));
    }

    /// <summary>id = 0: đánh dấu đã đọc tất cả</summary>
    [HttpPost("notifications/{id:int}/read")]
    public async Task<IActionResult> Read(int id)
    {
        var list = await _db.Notifications.Where(n => n.UserId == Me && n.ReadAt == null && (id == 0 || n.Id == id)).ToListAsync();
        foreach (var n in list) n.ReadAt = DateTime.Now;
        await _db.SaveChangesAsync();
        return Ok(new { });
    }

    private static IEnumerable<object> Fields(params (string Label, string? Value)[] f) =>
        f.Where(x => !string.IsNullOrWhiteSpace(x.Value)).Select(x => (object)new { label = I18n.T(x.Label), value = x.Value }).ToList();

    private async Task<IEnumerable<object>> HistoryAsync(DocType type, int id) =>
        (await _db.ApprovalHistories.AsNoTracking().Where(h => h.DocumentType == type && h.DocumentId == id).OrderBy(h => h.CreatedAt)
            .Select(h => new { who = h.User!.FullName, h.Action, h.Comment, date = h.CreatedAt }).ToListAsync());
}

using System.Security.Claims;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Quy tắc luồng duyệt (thuần tính toán để kiểm thử)</summary>
public static class ApprovalFlowRules
{
    public const string Dept = "dept", Parent = "parent";
    public static string Role(string role) => "role:" + role;
    public static string User(int id) => "user:" + id;
    public static string DeptOf(string department) => "dept:" + department;
    /// <summary>Vai trò được chọn làm người duyệt (không gồm Quản trị – luôn duyệt thay được, và Người đề nghị)</summary>
    public static readonly string[] Roles = { AppRoles.Director, AppRoles.Accountant, AppRoles.Buyer };

    public static int? UserIdOf(string? code) => code != null && code.StartsWith("user:", StringComparison.Ordinal) && int.TryParse(code[5..], out var id) ? id : null;

    /// <summary>Mã người duyệt hợp lệ trong cấu hình</summary>
    /// <summary>Các loại chứng từ áp dụng được luồng duyệt cấu hình</summary>
    public static readonly DocType[] DocTypes = { DocType.PR, DocType.PO, DocType.Payment, DocType.DirectAward, DocType.Plan, DocType.SelectionPlan };

    /// <summary>Loại chứng từ mà người lập có thể chính là người giữ một cấp duyệt (trưởng bộ phận trình kế hoạch, Giám đốc tự lập…): bước đó tự bỏ qua</summary>
    public static bool SkipsOwnStep(DocType t) => t is DocType.DirectAward or DocType.Plan or DocType.SelectionPlan;

    public static bool CodeOk(string? code) => code is Dept or Parent || Roles.Any(r => code == Role(r)) || UserIdOf(code) is > 0;

    public static bool Matches(ApprovalFlow f, DocType type, int companyId, string? department, IReadOnlySet<int> categories, decimal amount) =>
        f.IsActive && f.DocumentType == type && (f.CompanyId == 0 || f.CompanyId == companyId)
        && (f.Department == null || f.Department == department) && (f.CategoryId == null || categories.Contains(f.CategoryId.Value))
        && amount >= f.MinAmount && (f.MaxAmount == null || amount < f.MaxAmount);

    /// <summary>Luồng cụ thể nhất thắng: nhóm hàng → phòng ban → pháp nhân → mức giá trị cao hơn → luồng tạo trước. Luồng không có bước nào áp dụng thì bỏ qua.</summary>
    public static ApprovalFlow? Pick(IEnumerable<ApprovalFlow> flows, DocType type, int companyId, string? department, IReadOnlySet<int> categories, decimal amount) =>
        flows.Where(f => Matches(f, type, companyId, department, categories, amount) && Applicable(f, amount).Count > 0)
            .OrderByDescending(f => f.CategoryId != null).ThenByDescending(f => f.Department != null).ThenByDescending(f => f.CompanyId != 0).ThenByDescending(f => f.MinAmount).ThenBy(f => f.Id).FirstOrDefault();

    public static List<ApprovalFlowStep> Applicable(ApprovalFlow f, decimal amount) => f.Steps.Where(s => s.MinAmount == 0 || amount > s.MinAmount).OrderBy(s => s.Order).ThenBy(s => s.Id).ToList();

    /// <summary>Cộng số giờ vào thời điểm bắt đầu; <paramref name="skipWeekend"/>: thứ Bảy, Chủ nhật không tính</summary>
    public static DateTime DueAt(DateTime start, int hours, bool skipWeekend)
    {
        if (!skipWeekend) return start.AddHours(hours);
        static DateTime Next(DateTime t) { while (t.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) t = t.Date.AddDays(1); return t; }
        var at = Next(start); var left = TimeSpan.FromHours(hours);
        while (left > TimeSpan.Zero)
        {
            var endOfDay = at.Date.AddDays(1);
            if (endOfDay - at >= left) return at + left;
            left -= endOfDay - at;
            at = Next(endOfDay);
        }
        return at;
    }

    /// <summary>Các bước cùng thứ tự đã đủ để đi tiếp chưa</summary>
    public static bool StageDone(IReadOnlyCollection<ApprovalTask> stage)
    {
        var live = stage.Where(t => t.Status != ApprovalTaskStatus.Skipped).ToList();
        if (live.Count == 0) return true;
        return stage.First().RequireAll ? live.All(t => t.Status == ApprovalTaskStatus.Approved) : live.Any(t => t.Status == ApprovalTaskStatus.Approved);
    }

    /// <summary>Người này (với các mã đang giữ) có được quyết định việc duyệt không</summary>
    public static bool CanAct(ApprovalTask t, IReadOnlySet<string> codes, int userId, bool isAdmin) =>
        t.Status == ApprovalTaskStatus.Pending && (isAdmin || (t.OwnerId != userId && (codes.Contains(t.Approver) || (t.EscalatedAt != null && t.EscalateTo != null && codes.Contains(t.EscalateTo)))));

    /// <summary>Kiểm tra cấu hình trước khi lưu</summary>
    public static List<string> Validate(ApprovalFlow f)
    {
        var e = new List<string>();
        if (string.IsNullOrWhiteSpace(f.Name)) e.Add(I18n.T("Nhập tên luồng"));
        if (!DocTypes.Contains(f.DocumentType)) e.Add(I18n.T("Loại chứng từ này chưa áp dụng được luồng duyệt."));
        if (f.MinAmount < 0 || f.MaxAmount <= f.MinAmount) e.Add(I18n.T("Khoảng giá trị không hợp lệ."));
        if (f.Steps.Count == 0) e.Add(I18n.T("Luồng cần ít nhất một bước."));
        foreach (var s in f.Steps)
        {
            if (string.IsNullOrWhiteSpace(s.Name)) e.Add(I18n.T("Mỗi bước cần có tên."));
            if (!CodeOk(s.Approver)) e.Add(I18n.T("Bước \"{0}\": chọn người duyệt.", s.Name));
            if (s.EscalateTo != null && !CodeOk(s.EscalateTo)) e.Add(I18n.T("Bước \"{0}\": người nhận khi quá hạn không hợp lệ.", s.Name));
            if (s.EscalateTo != null && s.SlaHours <= 0) e.Add(I18n.T("Bước \"{0}\": nhập hạn duyệt (giờ) để chuyển cấp khi quá hạn.", s.Name));
            if (s.EscalateTo != null && s.EscalateTo == s.Approver) e.Add(I18n.T("Bước \"{0}\": người nhận khi quá hạn phải khác người duyệt.", s.Name));
            if (s.Order is < 1 or > 20 || s.SlaHours is < 0 or > 720 || s.MinAmount < 0) e.Add(I18n.T("Bước \"{0}\": thứ tự 1–20, hạn 0–720 giờ, giá trị không âm.", s.Name));
        }
        return e.Distinct().ToList();
    }
}

/// <summary>Xác định ai giữ một mã người duyệt (dept:…, role:…, user:…), gồm người đang được ủy quyền</summary>
public static class ApprovalActors
{
    /// <summary>Các mã mà người dùng đang giữ. <paramref name="includeDelegated"/> = false: chỉ quyền của chính mình.</summary>
    public static async Task<HashSet<string>> CodesAsync(EProcDbContext db, ClaimsPrincipal user, bool includeDelegated = true)
    {
        var me = user.GetUserId(); var dept = user.GetDepartment(); var today = DateTime.Today;
        var baseRole = user.FindFirstValue(DelegationClaimsTransformation.BaseRoleClaim) ?? user.FindFirstValue(ClaimTypes.Role) ?? "";
        var codes = new HashSet<string>(StringComparer.Ordinal) { ApprovalFlowRules.User(me), ApprovalFlowRules.Role(baseRole) };
        if (baseRole == AppRoles.Approver) codes.Add(ApprovalFlowRules.DeptOf(dept));
        if (!includeDelegated) return codes;
        foreach (var d in await db.ApprovalDelegations.AsNoTracking().Where(d => d.ToUserId == me && d.RevokedAt == null && d.StartDate <= today && d.EndDate >= today && d.FromUser!.IsActive)
                     .Select(d => new { d.FromUserId, d.FromUser!.Role, d.FromUser.Department }).ToListAsync())
        {
            codes.Add(ApprovalFlowRules.User(d.FromUserId)); codes.Add(ApprovalFlowRules.Role(d.Role));
            if (d.Role == AppRoles.Approver) codes.Add(ApprovalFlowRules.DeptOf(d.Department));
        }
        return codes;
    }

    /// <summary>Người đang hoạt động giữ mã này (không gồm người được ủy quyền)</summary>
    public static async Task<List<int>> HoldersAsync(EProcDbContext db, string? code)
    {
        if (code == null) return new();
        var q = db.Users.AsNoTracking().Where(u => u.IsActive);
        if (ApprovalFlowRules.UserIdOf(code) is int id) q = q.Where(u => u.Id == id);
        else if (code.StartsWith("role:", StringComparison.Ordinal)) { var r = code[5..]; q = q.Where(u => u.Role == r); }
        else if (code.StartsWith("dept:", StringComparison.Ordinal)) { var d = code[5..]; q = q.Where(u => u.Role == AppRoles.Approver && u.Department == d); }
        else return new();
        return await q.Select(u => u.Id).ToListAsync();
    }

    /// <summary>Người nhận thông báo của một việc duyệt: người duyệt, người được chuyển cấp, người được ủy quyền; không ai thì Quản trị</summary>
    public static async Task<List<int>> NotifyAsync(EProcDbContext db, ApprovalTask t)
    {
        var ids = await HoldersAsync(db, t.Approver);
        if (t.EscalatedAt != null) ids.AddRange(await HoldersAsync(db, t.EscalateTo));
        var today = DateTime.Today;
        ids.AddRange(await db.ApprovalDelegations.AsNoTracking().Where(d => ids.Contains(d.FromUserId) && d.RevokedAt == null && d.StartDate <= today && d.EndDate >= today && d.ToUser!.IsActive).Select(d => d.ToUserId).ToListAsync());
        ids = ids.Where(i => i != t.OwnerId).Distinct().ToList();
        return ids.Count > 0 ? ids : await HoldersAsync(db, ApprovalFlowRules.Role(AppRoles.Admin));
    }

    /// <summary>Chữ hiển thị của mã người duyệt</summary>
    public static string Text(string? code, IReadOnlyDictionary<int, string> names) => code switch
    {
        null => "", ApprovalFlowRules.Dept => I18n.T("Trưởng bộ phận của phòng đề nghị"), ApprovalFlowRules.Parent => I18n.T("Trưởng đơn vị cấp trên"),
        _ when code.StartsWith("dept:", StringComparison.Ordinal) => I18n.T("Trưởng bộ phận {0}", code[5..]),
        _ when code.StartsWith("role:", StringComparison.Ordinal) => AppRoles.DisplayName(code[5..]),
        _ => ApprovalFlowRules.UserIdOf(code) is int id ? names.GetValueOrDefault(id, I18n.T("Người dùng không còn hoạt động")) : code
    };
}

/// <summary>Kết quả gửi duyệt theo luồng</summary>
public record FlowStart(string FlowName, bool Completed, List<(string Action, string? Comment)> Logs);

public enum FlowOutcome { Pending, Approved, Rejected }
public record FlowDecision(string? Error, FlowOutcome Outcome = FlowOutcome.Pending, string Action = "", string? Comment = null);

/// <summary>Chạy luồng duyệt: khởi tạo khi gửi duyệt, ghi quyết định, chuyển bước, chuyển cấp khi quá hạn. Không tự lưu (trừ khi ghi rõ) – nơi gọi lưu cùng chứng từ.</summary>
public class ApprovalFlowService
{
    private readonly EProcDbContext _db;
    public ApprovalFlowService(EProcDbContext db) => _db = db;

    /// <summary>Nhóm hàng của các dòng, gồm cả các nhóm cấp trên</summary>
    public async Task<HashSet<int>> CategoriesAsync(IEnumerable<int?> itemIds)
    {
        var ids = itemIds.OfType<int>().Distinct().ToList();
        var direct = await _db.Items.AsNoTracking().Where(i => ids.Contains(i.Id) && i.CategoryId != null).Select(i => i.CategoryId!.Value).Distinct().ToListAsync();
        var parents = await _db.Categories.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.ParentId);
        var all = new HashSet<int>();
        foreach (var d in direct) { int? c = d; while (c is int x && all.Add(x)) c = parents.GetValueOrDefault(x); }
        return all;
    }

    public async Task<ApprovalFlow?> MatchAsync(DocType type, int companyId, string? department, IReadOnlySet<int> categories, decimal amount) =>
        ApprovalFlowRules.Pick(await _db.ApprovalFlows.AsNoTracking().Include(f => f.Steps).Where(f => f.IsActive && f.DocumentType == type).ToListAsync(), type, companyId, department, categories, amount);

    /// <summary>Trưởng đơn vị cấp trên gần nhất có người phụ trách khác người lập; null nếu không xác định được</summary>
    private async Task<string?> ParentManagerAsync(string? department, int companyId, int ownerId)
    {
        if (department == null) return null;
        var units = await _db.OrgUnits.AsNoTracking().IgnoreQueryFilters().Where(u => u.CompanyId == companyId && u.IsActive).Select(u => new { u.Id, u.Name, u.ParentId, u.ManagerId }).ToListAsync();
        var map = units.ToDictionary(u => u.Id); var seen = new HashSet<int>();
        var cur = units.FirstOrDefault(u => u.Name == department);
        while (cur?.ParentId is int p && map.TryGetValue(p, out var up) && seen.Add(p))
        {
            if (up.ManagerId is int m && m != ownerId) return ApprovalFlowRules.User(m);
            cur = up;
        }
        return null;
    }

    private async Task<string> ResolveAsync(string code, string? department, int companyId, int ownerId) => code switch
    {
        ApprovalFlowRules.Dept => ApprovalFlowRules.DeptOf(department ?? ""),
        ApprovalFlowRules.Parent => await ParentManagerAsync(department, companyId, ownerId) ?? ApprovalFlowRules.User(0),
        _ => code
    };

    /// <summary>
    /// Gửi duyệt: tìm luồng khớp và tạo các việc duyệt. null = không có luồng nào khớp, nơi gọi dùng quy tắc mặc định.
    /// </summary>
    /// <param name="directorReason">Khác null: bắt buộc có bước Giám đốc (vd. vượt giá trần); luồng chưa có thì thêm vào cuối</param>
    public async Task<FlowStart?> StartAsync(DocType type, int docId, int companyId, int ownerId, string? department, IReadOnlySet<int> categories, decimal amount, string? directorReason = null)
    {
        var flow = await MatchAsync(type, companyId, department, categories, amount);
        if (flow == null) return null;
        var steps = ApprovalFlowRules.Applicable(flow, amount);
        if (directorReason != null && steps.All(s => s.Approver != ApprovalFlowRules.Role(AppRoles.Director)))
            steps.Add(new ApprovalFlowStep { Order = steps.Max(s => s.Order) + 1, Name = "Giám đốc", Approver = ApprovalFlowRules.Role(AppRoles.Director) });

        var owner = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == ownerId);
        var round = (await _db.ApprovalTasks.IgnoreQueryFilters().Where(t => t.DocumentType == type && t.DocumentId == docId).MaxAsync(t => (int?)t.Round) ?? 0) + 1;
        var logs = new List<(string, string?)>(); var tasks = new List<ApprovalTask>();
        foreach (var s in steps)
        {
            var t = new ApprovalTask
            {
                CompanyId = companyId, DocumentType = type, DocumentId = docId, Round = round, FlowName = flow.Name, Order = s.Order, Name = s.Name, RequireAll = s.RequireAll, OwnerId = ownerId,
                SlaHours = s.SlaHours, SkipWeekend = flow.SkipWeekend, Approver = await ResolveAsync(s.Approver, department, companyId, ownerId),
                EscalateTo = s.EscalateTo == null ? null : await ResolveAsync(s.EscalateTo, department, companyId, ownerId)
            };
            // như quy tắc mặc định của đề nghị: người đề nghị đang giữ chính cấp duyệt đó (hoặc cấp cao hơn) thì bỏ qua bước
            if (type == DocType.PR && (owner.Role == AppRoles.Director && s.Approver is ApprovalFlowRules.Dept or ApprovalFlowRules.Parent || owner.Role == AppRoles.Director && s.Approver == ApprovalFlowRules.Role(AppRoles.Director)
                                       || owner.Role == AppRoles.Approver && s.Approver == ApprovalFlowRules.Dept))
            {
                t.Status = ApprovalTaskStatus.Skipped; t.Note = "Người đề nghị giữ cấp duyệt này hoặc cao hơn";
                logs.Add(($"Tự động duyệt bước {s.Name}", t.Note));
            }
            // các chứng từ khác: chỉ có chính người trình giữ cấp duyệt này (không ai khác duyệt được, cũng không có nơi chuyển cấp) thì bỏ qua bước
            else if (ApprovalFlowRules.SkipsOwnStep(type) && t.EscalateTo == null && await ApprovalActors.HoldersAsync(_db, t.Approver) is { Count: > 0 } holders && holders.All(i => i == ownerId))
            {
                t.Status = ApprovalTaskStatus.Skipped; t.Note = "Người trình giữ cấp duyệt này";
                logs.Add(($"Tự động duyệt bước {s.Name}", t.Note));
            }
            tasks.Add(t);
        }
        _db.ApprovalTasks.AddRange(tasks);
        var done = await AdvanceAsync(tasks, DateTime.Now, logs);
        return new FlowStart(flow.Name, done, logs);
    }

    /// <summary>Mở bước kế tiếp còn chờ; trả về true khi không còn bước nào</summary>
    private async Task<bool> AdvanceAsync(List<ApprovalTask> tasks, DateTime now, List<(string, string?)>? logs = null)
    {
        foreach (var stage in tasks.GroupBy(t => t.Order).OrderBy(g => g.Key))
        {
            var list = stage.ToList();
            if (ApprovalFlowRules.StageDone(list)) continue;
            foreach (var t in list.Where(t => t.Status == ApprovalTaskStatus.Waiting))
            {
                t.Status = ApprovalTaskStatus.Pending; t.ActivatedAt = now;
                t.DueAt = t.SlaHours > 0 ? ApprovalFlowRules.DueAt(now, t.SlaHours, t.SkipWeekend) : null;
                // không có ai duyệt được (nghỉ việc, chưa gán trưởng đơn vị…): chuyển cấp ngay thay vì để kẹt tới hạn
                if (t.EscalateTo != null && (await ApprovalActors.HoldersAsync(_db, t.Approver)).All(i => i == t.OwnerId))
                {
                    t.EscalatedAt = now; t.Note = "Không có người duyệt ở bước này";
                    logs?.Add(($"Hệ thống chuyển cấp bước {t.Name}", t.Note));
                }
            }
            return false;
        }
        return true;
    }

    private IQueryable<ApprovalTask> Current(DocType type, int docId) => _db.ApprovalTasks.Where(t => t.DocumentType == type && t.DocumentId == docId
        && t.Round == _db.ApprovalTasks.Where(x => x.DocumentType == type && x.DocumentId == docId).Max(x => x.Round));

    public Task<bool> IsRunningAsync(DocType type, int docId) => _db.ApprovalTasks.AnyAsync(t => t.DocumentType == type && t.DocumentId == docId && t.Status == ApprovalTaskStatus.Pending);

    public async Task<bool> CanDecideAsync(ClaimsPrincipal user, DocType type, int docId)
    {
        var pending = await _db.ApprovalTasks.AsNoTracking().Where(t => t.DocumentType == type && t.DocumentId == docId && t.Status == ApprovalTaskStatus.Pending).ToListAsync();
        if (pending.Count == 0) return false;
        var codes = await ApprovalActors.CodesAsync(_db, user);
        return pending.Any(t => ApprovalFlowRules.CanAct(t, codes, user.GetUserId(), user.IsAdmin()));
    }

    /// <summary>Đề nghị này đang chờ người dùng duyệt không (theo luồng hoặc theo quy tắc mặc định)</summary>
    public async Task<bool> CanDecideRequestAsync(PurchaseRequest pr, ClaimsPrincipal user) =>
        pr.Status == PrStatus.InApproval ? await CanDecideAsync(user, DocType.PR, pr.Id) : ApprovalRules.CanDecide(pr, user);

    public async Task<bool> CanDecideOrderAsync(PurchaseOrder po, ClaimsPrincipal user) =>
        po.Status == PoStatus.PendingApproval && (await IsRunningAsync(DocType.PO, po.Id) ? await CanDecideAsync(user, DocType.PO, po.Id) : ApprovalRules.CanDecideOrders(user));

    /// <summary>Chứng từ đang chờ người dùng duyệt theo luồng</summary>
    public async Task<List<int>> PendingIdsAsync(ClaimsPrincipal user, DocType type)
    {
        var q = _db.ApprovalTasks.AsNoTracking().Where(t => t.DocumentType == type && t.Status == ApprovalTaskStatus.Pending);
        if (!user.IsAdmin())
        {
            var me = user.GetUserId(); var codes = (await ApprovalActors.CodesAsync(_db, user)).ToList();
            q = q.Where(t => t.OwnerId != me && (codes.Contains(t.Approver) || (t.EscalatedAt != null && t.EscalateTo != null && codes.Contains(t.EscalateTo))));
        }
        return await q.Select(t => t.DocumentId).Distinct().ToListAsync();
    }

    /// <summary>Người dùng là người duyệt của chứng từ (ở bước đã tới lượt, kể cả đã duyệt xong) – được xem chứng từ và tệp đính kèm</summary>
    public static async Task<bool> IsApproverOfAsync(EProcDbContext db, ClaimsPrincipal user, DocType type, int docId)
    {
        var tasks = await db.ApprovalTasks.AsNoTracking().Where(t => t.DocumentType == type && t.DocumentId == docId && t.ActivatedAt != null).Select(t => new { t.Approver, t.EscalateTo, t.EscalatedAt, t.DecidedById }).ToListAsync();
        if (tasks.Count == 0) return false;
        var me = user.GetUserId(); var codes = await ApprovalActors.CodesAsync(db, user);
        return tasks.Any(t => t.DecidedById == me || codes.Contains(t.Approver) || (t.EscalatedAt != null && t.EscalateTo != null && codes.Contains(t.EscalateTo)));
    }

    /// <summary>Vai trò không thuộc nhóm duyệt mặc định có được gán trong luồng nào không (để hiện mục «Chờ tôi duyệt»)</summary>
    public async Task<bool> IsFlowApproverAsync(ClaimsPrincipal user)
    {
        var codes = (await ApprovalActors.CodesAsync(_db, user)).ToList();
        return await _db.ApprovalTasks.AnyAsync(t => t.Status == ApprovalTaskStatus.Pending && (codes.Contains(t.Approver) || (t.EscalatedAt != null && t.EscalateTo != null && codes.Contains(t.EscalateTo))))
            || await _db.ApprovalFlows.AnyAsync(f => f.IsActive && f.Steps.Any(s => codes.Contains(s.Approver) || (s.EscalateTo != null && codes.Contains(s.EscalateTo))));
    }

    /// <summary>Ghi quyết định cho mọi việc duyệt đang chờ mà người dùng phụ trách ở bước hiện tại</summary>
    public async Task<FlowDecision> DecideAsync(ClaimsPrincipal user, DocType type, int docId, bool approve, string? comment)
    {
        var tasks = await Current(type, docId).ToListAsync();
        var me = user.GetUserId(); var codes = await ApprovalActors.CodesAsync(_db, user);
        var mine = tasks.Where(t => ApprovalFlowRules.CanAct(t, codes, me, user.IsAdmin())).OrderBy(t => t.Id).ToList();
        if (mine.Count == 0) return new(I18n.T("Chứng từ này không còn chờ bạn duyệt."));
        if (!approve && string.IsNullOrWhiteSpace(comment)) return new(I18n.T("Vui lòng nhập lý do từ chối."));

        var now = DateTime.Now; var orders = tasks.Select(t => t.Order).Distinct().OrderBy(o => o).ToList();
        var label = $"bước {orders.IndexOf(mine[0].Order) + 1}/{orders.Count}: {string.Join(", ", mine.Select(t => t.Name).Distinct())}";
        // ghi rõ khi duyệt không phải bằng quyền của chính mình
        var own = await ApprovalActors.CodesAsync(_db, user, includeDelegated: false);
        var action = approve ? "Duyệt " + label : "Từ chối ở " + label;
        if (!mine.Any(t => own.Contains(t.Approver) || (t.EscalatedAt != null && t.EscalateTo != null && own.Contains(t.EscalateTo))) && user.DelegationNote(action) == null)
        {
            var via = mine.Any(t => codes.Contains(t.Approver) || (t.EscalateTo != null && codes.Contains(t.EscalateTo))) ? "[Duyệt thay theo ủy quyền]" : "[Quản trị duyệt thay]";
            comment = string.IsNullOrWhiteSpace(comment) ? via : comment.Trim() + " " + via;
        }
        foreach (var t in mine) { t.Status = approve ? ApprovalTaskStatus.Approved : ApprovalTaskStatus.Rejected; t.DecidedById = me; t.DecidedAt = now; }
        if (!approve)
        {
            foreach (var t in tasks.Where(t => t.Status is ApprovalTaskStatus.Pending or ApprovalTaskStatus.Waiting)) t.Status = ApprovalTaskStatus.Cancelled;
            return new(null, FlowOutcome.Rejected, action, comment);
        }
        var stage = tasks.Where(t => t.Order == mine[0].Order).ToList();
        if (ApprovalFlowRules.StageDone(stage)) foreach (var t in stage.Where(t => t.Status == ApprovalTaskStatus.Pending)) { t.Status = ApprovalTaskStatus.Skipped; t.Note = "Đã có người khác duyệt"; }
        return new(null, await AdvanceAsync(tasks, now) ? FlowOutcome.Approved : FlowOutcome.Pending, action, comment);
    }

    /// <summary>Chứng từ bị hủy: dừng các việc duyệt còn lại</summary>
    public async Task CancelAsync(DocType type, int docId)
    {
        foreach (var t in await _db.ApprovalTasks.Where(t => t.DocumentType == type && t.DocumentId == docId && (t.Status == ApprovalTaskStatus.Pending || t.Status == ApprovalTaskStatus.Waiting)).ToListAsync())
            t.Status = ApprovalTaskStatus.Cancelled;
    }

    /// <summary>Chuyển cấp các việc duyệt quá hạn và lưu. Trả về các việc vừa chuyển để gửi thông báo. Người duyệt ban đầu vẫn duyệt được.</summary>
    public async Task<List<ApprovalTask>> EscalateDueAsync(DateTime now)
    {
        var due = await _db.ApprovalTasks.Where(t => t.Status == ApprovalTaskStatus.Pending && t.EscalatedAt == null && t.EscalateTo != null && t.DueAt != null && t.DueAt <= now).OrderBy(t => t.Id).Take(500).ToListAsync();
        if (due.Count == 0) return due;
        var names = await NamesAsync(due.Select(t => t.EscalateTo));
        foreach (var t in due)
        {
            t.EscalatedAt = now;
            _db.ApprovalHistories.Add(new ApprovalHistory
            {
                DocumentType = t.DocumentType, DocumentId = t.DocumentId, UserId = t.OwnerId, CreatedAt = now, Action = $"Hệ thống chuyển cấp: quá hạn bước {t.Name}"[..Math.Min(100, $"Hệ thống chuyển cấp: quá hạn bước {t.Name}".Length)],
                Comment = $"Hạn {t.DueAt:dd/MM/yyyy HH:mm}. Giao thêm cho {ApprovalActors.Text(t.EscalateTo, names)}"
            });
        }
        await _db.SaveChangesAsync();
        return due;
    }

    public async Task<Dictionary<int, string>> NamesAsync(IEnumerable<string?> codes)
    {
        var ids = codes.Select(ApprovalFlowRules.UserIdOf).OfType<int>().Distinct().ToList();
        return await _db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName + (u.IsActive ? "" : " (đã khóa)"));
    }

    /// <summary>Các việc duyệt của lần trình gần nhất, theo thứ tự (rỗng = chứng từ không đi theo luồng cấu hình)</summary>
    public Task<List<ApprovalTask>> TimelineAsync(DocType type, int docId) => Current(type, docId).AsNoTracking().Include(t => t.DecidedBy).OrderBy(t => t.Order).ThenBy(t => t.Id).ToListAsync();

    /// <summary>Bước đang chờ của nhiều chứng từ, dạng "2/3 · Kế toán trưởng"</summary>
    public async Task<Dictionary<int, string>> StepTextAsync(DocType type, IReadOnlyCollection<int> docIds)
    {
        if (docIds.Count == 0) return new();
        var rows = await _db.ApprovalTasks.AsNoTracking().Where(t => t.DocumentType == type && docIds.Contains(t.DocumentId)).Select(t => new { t.DocumentId, t.Round, t.Order, t.Name, t.Status }).ToListAsync();
        return rows.GroupBy(r => r.DocumentId).Select(g => (g.Key, Rows: g.Where(x => x.Round == g.Max(y => y.Round)).ToList())).Where(g => g.Rows.Any(r => r.Status == ApprovalTaskStatus.Pending))
            .ToDictionary(g => g.Key, g =>
            {
                var orders = g.Rows.Select(r => r.Order).Distinct().OrderBy(o => o).ToList(); var now = g.Rows.Where(r => r.Status == ApprovalTaskStatus.Pending).ToList();
                return $"{orders.IndexOf(now[0].Order) + 1}/{orders.Count} · {string.Join(", ", now.Select(r => r.Name).Distinct())}";
            });
    }
}

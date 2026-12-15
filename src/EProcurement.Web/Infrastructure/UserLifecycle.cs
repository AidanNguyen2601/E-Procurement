using System.Linq.Expressions;
using System.Security.Claims;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace EProcurement.Web.Infrastructure;

/// <summary>Một nhóm chứng từ đang mở có người phụ trách là một người dùng (để bàn giao khi người đó nghỉ / chuyển vị trí)</summary>
public class HandoverKind
{
    public string Key { get; init; } = "";
    public string Title { get; init; } = "";
    public string Controller { get; init; } = "";
    public Func<EProcDbContext, int, bool, Task<int>> Count { get; init; } = null!;
    public Func<EProcDbContext, int, int, HashSet<int>?, Task<(int Moved, int Skipped, List<int> Ids)>> Move { get; init; } = null!;
}

public record HandoverRow(HandoverKind Kind, int InScope, int OtherEntities);

/// <summary>Vòng đời người dùng: việc dở dang, bàn giao, thu hồi ủy quyền và kiểm tra phiên đăng nhập</summary>
public static class UserLifecycle
{
    // Trạng thái "còn mở" = chưa hoàn tất / hủy / từ chối
    private static readonly PrStatus[] OpenPr = { PrStatus.Draft, PrStatus.Submitted, PrStatus.PendingDirector, PrStatus.InApproval, PrStatus.Approved, PrStatus.Processing };
    private static readonly PackageStatus[] OpenPkg = { PackageStatus.Draft, PackageStatus.InPlan, PackageStatus.Approved, PackageStatus.Executing };
    private static readonly TenderStatus[] OpenTender = { TenderStatus.Draft, TenderStatus.PendingPlanApproval, TenderStatus.Published, TenderStatus.Opened, TenderStatus.PendingResultApproval, TenderStatus.Awarded };
    private static readonly RfqStatus[] OpenRfq = { RfqStatus.Draft, RfqStatus.Open, RfqStatus.Opened, RfqStatus.PendingApproval };
    private static readonly PoStatus[] OpenPo = { PoStatus.Draft, PoStatus.PendingApproval, PoStatus.Approved, PoStatus.Issued, PoStatus.PartiallyReceived };
    private static readonly DirectAwardStatus[] OpenDa = { DirectAwardStatus.Draft, DirectAwardStatus.PendingApproval };
    private static readonly AuctionStatus[] OpenAuction = { AuctionStatus.Draft, AuctionStatus.Open, AuctionStatus.Closed };
    private static readonly SourcingStatus[] OpenSourcing = { SourcingStatus.Draft, SourcingStatus.Open, SourcingStatus.Closed };

    /// <summary>Dựng nhóm: <paramref name="owned"/> chọn chứng từ mở của người dùng; <paramref name="assign"/> gán người phụ trách mới</summary>
    private static HandoverKind K<T>(string key, string title, string controller, Func<EProcDbContext, IQueryable<T>> set,
        Func<int, Expression<Func<T, bool>>> owned, Action<T, int> assign, Func<T, int>? idOf, Func<T, int>? company) where T : class => new()
    {
        Key = key, Title = title, Controller = controller,
        Count = (db, uid, everyEntity) => (everyEntity ? set(db).IgnoreQueryFilters() : set(db)).Where(owned(uid)).CountAsync(),
        Move = async (db, from, to, access) =>
        {
            var list = await set(db).Where(owned(from)).ToListAsync();
            int moved = 0, skipped = 0; var ids = new List<int>();
            foreach (var d in list)
            {
                if (access != null && company != null && !access.Contains(company(d))) { skipped++; continue; }
                assign(d, to); moved++; if (idOf != null) ids.Add(idOf(d));
            }
            return (moved, skipped, ids);
        }
    };

    public static readonly IReadOnlyList<HandoverKind> Kinds = new[]
    {
        K<PurchaseRequest>("pr", "Đề nghị mua hàng đang xử lý", "PurchaseRequests", d => d.PurchaseRequests, u => x => x.RequesterId == u && OpenPr.Contains(x.Status), (x, t) => x.RequesterId = t, x => x.Id, x => x.CompanyId),
        K<ProcurementPackage>("pkg", "Gói mua sắm đang mở", "Packages", d => d.ProcurementPackages, u => x => x.BuyerId == u && OpenPkg.Contains(x.Status), (x, t) => x.BuyerId = t, x => x.Id, x => x.CompanyId),
        K<Tender>("tender", "Gói thầu đang mở", "Tenders", d => d.Tenders, u => x => x.BuyerId == u && OpenTender.Contains(x.Status), (x, t) => x.BuyerId = t, x => x.Id, x => x.CompanyId),
        K<Rfq>("rfq", "Yêu cầu báo giá đang mở", "Rfqs", d => d.Rfqs, u => x => x.BuyerId == u && OpenRfq.Contains(x.Status), (x, t) => x.BuyerId = t, x => x.Id, x => x.CompanyId),
        K<PurchaseOrder>("po", "Đơn mua hàng chưa nhận đủ", "PurchaseOrders", d => d.PurchaseOrders, u => x => x.BuyerId == u && OpenPo.Contains(x.Status), (x, t) => x.BuyerId = t, x => x.Id, x => x.CompanyId),
        K<DirectAward>("da", "Hồ sơ chỉ định thầu đang soạn / chờ duyệt", "DirectAwards", d => d.DirectAwards, u => x => x.BuyerId == u && OpenDa.Contains(x.Status), (x, t) => x.BuyerId = t, x => x.Id, x => x.CompanyId),
        K<Auction>("auction", "Phiên đấu giá chưa kết thúc", "Auctions", d => d.Auctions, u => x => x.BuyerId == u && OpenAuction.Contains(x.Status), (x, t) => x.BuyerId = t, x => x.Id, x => x.CompanyId),
        K<SourcingEvent>("sourcing", "Đợt RFI / RFP đang mở", "Sourcing", d => d.SourcingEvents, u => x => x.BuyerId == u && OpenSourcing.Contains(x.Status), (x, t) => x.BuyerId = t, x => x.Id, x => x.CompanyId),
        K<ContractObligation>("obl", "Nghĩa vụ hợp đồng chưa hoàn thành", "Contracts", d => d.ContractObligations, u => x => x.OwnerUserId == u && x.Status == ObligationStatus.Open, (x, t) => x.OwnerUserId = t, null, null),
        // việc duyệt và bước trong luồng gán đích danh người này (người duyệt hoặc người nhận khi quá hạn)
        K<ApprovalTask>("task", "Việc duyệt theo luồng đang giao đích danh", "Approvals", d => d.ApprovalTasks,
            u => { var c = ApprovalFlowRules.User(u); return x => x.Approver == c && (x.Status == ApprovalTaskStatus.Pending || x.Status == ApprovalTaskStatus.Waiting); },
            (x, t) => x.Approver = ApprovalFlowRules.User(t), x => x.Id, x => x.CompanyId),
        K<ApprovalTask>("task-esc", "Việc duyệt nhận chuyển cấp khi quá hạn", "Approvals", d => d.ApprovalTasks,
            u => { var c = ApprovalFlowRules.User(u); return x => x.EscalateTo == c && (x.Status == ApprovalTaskStatus.Pending || x.Status == ApprovalTaskStatus.Waiting); },
            (x, t) => x.EscalateTo = ApprovalFlowRules.User(t), x => x.Id, x => x.CompanyId),
        K<ApprovalFlowStep>("flow", "Bước trong luồng duyệt gán đích danh", "ApprovalFlows", d => d.ApprovalFlowSteps,
            u => { var c = ApprovalFlowRules.User(u); return x => x.Approver == c; }, (x, t) => x.Approver = ApprovalFlowRules.User(t), x => x.Id, null),
        K<ApprovalFlowStep>("flow-esc", "Bước trong luồng duyệt nhận chuyển cấp", "ApprovalFlows", d => d.ApprovalFlowSteps,
            u => { var c = ApprovalFlowRules.User(u); return x => x.EscalateTo == c; }, (x, t) => x.EscalateTo = ApprovalFlowRules.User(t), x => x.Id, null),
        K<OrgUnit>("org", "Đơn vị đang làm trưởng đơn vị", "OrgUnits", d => d.OrgUnits, u => x => x.ManagerId == u && x.IsActive, (x, t) => x.ManagerId = t, x => x.Id, x => x.CompanyId),
    };

    /// <summary>Đếm việc dở theo từng nhóm: trong pháp nhân đang chọn (xử lý được) và ở pháp nhân khác (phải chuyển sang pháp nhân đó)</summary>
    public static async Task<List<HandoverRow>> OpenWorkAsync(EProcDbContext db, int userId)
    {
        var rows = new List<HandoverRow>();
        foreach (var k in Kinds)
        {
            var inScope = await k.Count(db, userId, false);
            var all = await k.Count(db, userId, true);
            rows.Add(new HandoverRow(k, inScope, Math.Max(0, all - inScope)));
        }
        return rows;
    }

    /// <summary>Vai trò người này đang giữ mà không còn ai khác (đang hoạt động) giữ → chứng từ chờ duyệt theo vai trò sẽ kẹt</summary>
    public static async Task<bool> IsLastHolderOfRoleAsync(EProcDbContext db, AppUser u) =>
        u.IsActive && !await db.Users.AnyAsync(x => x.Id != u.Id && x.IsActive && x.Role == u.Role);

    /// <summary>Người nhận phải đang hoạt động và (nếu không phải cấp tập đoàn) có quyền ở pháp nhân của chứng từ</summary>
    public static async Task<(HashSet<int>? Access, string? Error)> TargetAccessAsync(EProcDbContext db, int fromId, int toId)
    {
        if (fromId == toId) return (null, "Người nhận phải khác người bàn giao.");
        var to = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == toId);
        if (to == null || !to.IsActive) return (null, "Người nhận phải là tài khoản đang hoạt động.");
        if (to.IsGroupLevel) return (null, null);
        return ((await db.UserEntities.AsNoTracking().Where(x => x.UserId == toId).Select(x => x.CompanyId).ToListAsync()).ToHashSet(), null);
    }

    /// <summary>Thu hồi mọi ủy quyền duyệt còn hiệu lực mà người dùng là người ủy quyền hoặc người nhận; trả số ủy quyền đã thu hồi</summary>
    public static async Task<int> RevokeDelegationsAsync(EProcDbContext db, IMemoryCache cache, int userId)
    {
        var list = await db.ApprovalDelegations.Where(d => d.RevokedAt == null && d.EndDate >= DateTime.Today && (d.FromUserId == userId || d.ToUserId == userId)).ToListAsync();
        foreach (var d in list) { d.RevokedAt = DateTime.Now; DelegationClaimsTransformation.Invalidate(cache, d.ToUserId); }
        return list.Count;
    }

    // ---- Phiên đăng nhập: khóa / hạ quyền có hiệu lực ngay (tối đa vài chục giây) thay vì chờ cookie hết hạn ----
    public record SessionState(bool Active, string Role, bool MustChangePassword = false);
    public static string SessionKey(int userId) => "sess:" + userId;
    public static void InvalidateSession(IMemoryCache cache, int userId) => cache.Remove(SessionKey(userId));

    /// <summary>Trạng thái người dùng cho phiên (lưu đệm 30 giây): còn hoạt động, vai trò, có phải đổi mật khẩu ngay không</summary>
    public static async Task<SessionState?> StateAsync(IServiceProvider sp, int id)
    {
        var cache = sp.GetRequiredService<IMemoryCache>();
        return await cache.GetOrCreateAsync(SessionKey(id), async e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30);
            var db = sp.GetRequiredService<EProcDbContext>();
            var u = await db.Users.AsNoTracking().IgnoreQueryFilters().Where(x => x.Id == id).Select(x => new { x.IsActive, x.Role, x.MustChangePassword, x.PasswordChangedAt, x.CreatedAt }).FirstOrDefaultAsync();
            if (u == null) return new SessionState(false, "");
            var sec = await sp.GetRequiredService<SettingsStore>().GetAsync(SettingsStore.Security, () => new SecuritySettings());
            return new SessionState(u.IsActive, u.Role, sec.MustChange(u.MustChangePassword, u.PasswordChangedAt, u.CreatedAt, DateTime.Now));
        });
    }

    public static async Task ValidateSessionAsync(CookieValidatePrincipalContext ctx)
    {
        var p = ctx.Principal;
        if (p?.Identity?.IsAuthenticated != true || p.IsVendorPrincipal()) return;   // cổng NCC có phiên riêng
        var id = p.GetUserId();
        if (id == 0) return;
        var state = await StateAsync(ctx.HttpContext.RequestServices, id);
        var role = p.FindFirstValue(ClaimTypes.Role);
        if (state == null || !state.Active || (role != null && !string.Equals(role, state.Role, StringComparison.Ordinal)))
        {
            ctx.RejectPrincipal();
            await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
    }
}

/// <summary>Người dùng bị buộc đổi mật khẩu (quản trị vừa đặt lại, hoặc quá hạn theo chính sách) chỉ được vào trang đổi mật khẩu và đăng xuất</summary>
public class PasswordChangeEnforcementMiddleware
{
    private readonly RequestDelegate _next;
    public PasswordChangeEnforcementMiddleware(RequestDelegate next) => _next = next;
    private static readonly string[] Allowed = { "/Account/ChangePassword", "/Account/Logout", "/lib/", "/css/", "/js/", "/health", "/Lang", "/favicon" };

    public async Task InvokeAsync(HttpContext ctx)
    {
        var u = ctx.User;
        if (u.Identity?.IsAuthenticated == true && !u.IsVendorPrincipal())
        {
            var path = ctx.Request.Path.Value ?? "";
            if (!Allowed.Any(a => path.StartsWith(a, StringComparison.OrdinalIgnoreCase)))
            {
                var id = u.GetUserId();
                if (id != 0 && (await UserLifecycle.StateAsync(ctx.RequestServices, id)) is { MustChangePassword: true })
                {
                    if (HttpMethods.IsGet(ctx.Request.Method)) { ctx.Response.Redirect("/Account/ChangePassword?forced=1"); return; }
                    ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return;
                }
            }
        }
        await _next(ctx);
    }
}

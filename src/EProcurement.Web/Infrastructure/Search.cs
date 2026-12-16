using System.Security.Claims;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

public record SearchHit(string Number, string Title, string? Detail, string Url, string? Status);
public record SearchGroup(string Key, string Label, string Icon, List<SearchHit> Hits, string? MoreUrl);

/// <summary>
/// Tìm chứng từ, nhà cung cấp, hàng hóa theo số / tên. Chỉ trả về loại người dùng được phép xem (vai trò + Thiết lập phân quyền)
/// và với đề nghị mua hàng chỉ các đề nghị người đó được xem; pháp nhân theo bộ lọc dữ liệu của phiên làm việc.
/// </summary>
public class GlobalSearchService
{
    public const int MinLength = 2;
    private readonly EProcDbContext _db;
    public GlobalSearchService(EProcDbContext db) => _db = db;

    /// <summary>Chuẩn hóa từ khóa: bỏ khoảng trắng thừa, giới hạn độ dài</summary>
    public static string Clean(string? q) { q = (q ?? "").Trim(); return q.Length > 60 ? q[..60] : q; }

    public static bool Allowed(string role, string group, PermissionSettings perms)
    {
        var pd = role is AppRoles.Admin or AppRoles.Buyer or AppRoles.Director;
        var finance = pd || role == AppRoles.Accountant;
        var ok = group switch
        {
            "PurchaseRequests" or "Items" => true,
            "Rfqs" or "DirectAwards" or "Tenders" or "Packages" => pd,
            _ => finance   // PurchaseOrders, Contracts, Invoices, Payments, Vendors
        };
        return ok && !perms.IsDenied(group, role);
    }

    public async Task<List<SearchGroup>> SearchAsync(string? query, ClaimsPrincipal user, PermissionSettings perms, int take)
    {
        var q = Clean(query);
        var res = new List<SearchGroup>();
        if (q.Length < MinLength) return res;
        var role = user.FindFirst(ClaimTypes.Role)?.Value ?? "";
        var me = user.GetUserId();
        void Add(string key, string label, string icon, List<SearchHit> hits, string? more = null) { if (hits.Count > 0) res.Add(new(key, label, icon, hits, more)); }
        string Money(decimal v) => v.ToString("N0") + " đ";

        if (Allowed(role, "PurchaseRequests", perms))
        {
            var pr = _db.PurchaseRequests.AsNoTracking().Include(p => p.Requester).Where(p => p.Number.Contains(q) || p.Title.Contains(q));
            var seesAll = role is AppRoles.Admin or AppRoles.Buyer or AppRoles.Director;
            if (!seesAll)
            {
                var dept = user.GetDepartment();
                pr = role == AppRoles.Approver ? pr.Where(p => p.Department == dept || p.RequesterId == me) : pr.Where(p => p.RequesterId == me);
            }
            Add("PurchaseRequests", "Đề nghị mua hàng", "file-text", (await pr.OrderByDescending(p => p.Id).Take(take).ToListAsync())
                .Select(p => new SearchHit(p.Number, p.Title, $"{p.Department} · {p.Requester?.FullName} · {Money(p.EstimatedTotal)}", $"/PurchaseRequests/Details/{p.Id}", p.Status.GetDisplayName())).ToList(), $"/PurchaseRequests?keyword={Uri.EscapeDataString(q)}");
        }
        if (Allowed(role, "PurchaseOrders", perms))
            Add("PurchaseOrders", "Đơn mua hàng", "cart", (await _db.PurchaseOrders.AsNoTracking().Include(p => p.Vendor)
                    .Where(p => p.Number.Contains(q) || (p.Vendor != null && p.Vendor.Name.Contains(q))).OrderByDescending(p => p.Id).Take(take).ToListAsync())
                .Select(p => new SearchHit(p.Number, p.Vendor?.Name ?? "", $"{p.OrderDate:dd/MM/yyyy} · {Money(p.Total)}", $"/PurchaseOrders/Details/{p.Id}", p.Status.GetDisplayName())).ToList(), $"/PurchaseOrders?keyword={Uri.EscapeDataString(q)}");
        if (Allowed(role, "Rfqs", perms))
            Add("Rfqs", "Chào giá cạnh tranh", "file-text", (await _db.Rfqs.AsNoTracking().Where(r => r.Number.Contains(q) || r.Title.Contains(q)).OrderByDescending(r => r.Id).Take(take).ToListAsync())
                .Select(r => new SearchHit(r.Number, r.Title, $"Hạn nộp {r.Deadline:dd/MM/yyyy}", $"/Rfqs/Details/{r.Id}", r.Status.GetDisplayName())).ToList(), $"/Rfqs?keyword={Uri.EscapeDataString(q)}");
        if (Allowed(role, "DirectAwards", perms))
            Add("DirectAwards", "Chỉ định thầu", "award", (await _db.DirectAwards.AsNoTracking().Include(d => d.Vendor)
                    .Where(d => d.Number.Contains(q) || d.Title.Contains(q) || d.Vendor!.Name.Contains(q)).OrderByDescending(d => d.Id).Take(take).ToListAsync())
                .Select(d => new SearchHit(d.Number, d.Title, d.Vendor?.Name, $"/DirectAwards/Details/{d.Id}", d.Status.GetDisplayName())).ToList());
        if (Allowed(role, "Tenders", perms))
            Add("Tenders", "Gói thầu", "trophy", (await _db.Tenders.AsNoTracking().Where(t => t.Number.Contains(q) || t.Title.Contains(q)).OrderByDescending(t => t.Id).Take(take).ToListAsync())
                .Select(t => new SearchHit(t.Number, t.Title, Money(t.PackageBudget), $"/Tenders/Details/{t.Id}", t.Status.GetDisplayName())).ToList(), $"/Tenders?keyword={Uri.EscapeDataString(q)}");
        if (Allowed(role, "Packages", perms))
            Add("Packages", "Gói mua sắm", "package", (await _db.ProcurementPackages.AsNoTracking().Where(p => p.Number.Contains(q) || p.Title.Contains(q)).OrderByDescending(p => p.Id).Take(take).ToListAsync())
                .Select(p => new SearchHit(p.Number, p.Title, Money(p.Budget), $"/Packages/Details/{p.Id}", p.Status.GetDisplayName())).ToList());
        if (Allowed(role, "Contracts", perms))
            Add("Contracts", "Hợp đồng", "file-check", (await _db.Contracts.AsNoTracking().Include(c => c.Vendor)
                    .Where(c => c.Number.Contains(q) || c.Title.Contains(q) || c.Vendor!.Name.Contains(q)).OrderByDescending(c => c.Id).Take(take).ToListAsync())
                .Select(c => new SearchHit(c.Number, c.Title, $"{c.Vendor?.Name} · {Money(c.Value)}", $"/Contracts/Details/{c.Id}", c.Status.GetDisplayName())).ToList(), $"/Contracts?keyword={Uri.EscapeDataString(q)}");
        if (Allowed(role, "Invoices", perms))
            Add("Invoices", "Hóa đơn", "receipt", (await _db.Invoices.AsNoTracking().Include(i => i.Vendor)
                    .Where(i => i.Number.Contains(q) || i.InvoiceNo.Contains(q) || i.Vendor!.Name.Contains(q)).OrderByDescending(i => i.Id).Take(take).ToListAsync())
                .Select(i => new SearchHit(i.Number, $"Hóa đơn {i.InvoiceNo}", $"{i.Vendor?.Name} · {Money(i.Total)}", $"/Invoices/Details/{i.Id}", i.Status.GetDisplayName())).ToList());
        if (Allowed(role, "Payments", perms))
            Add("Payments", "Thanh toán", "wallet", (await _db.Payments.AsNoTracking().Include(p => p.Vendor)
                    .Where(p => p.Number.Contains(q) || p.Vendor!.Name.Contains(q)).OrderByDescending(p => p.Id).Take(take).ToListAsync())
                .Select(p => new SearchHit(p.Number, p.Vendor?.Name ?? "", Money(p.Amount), $"/Payments/Details/{p.Id}", p.Status.GetDisplayName())).ToList());
        if (Allowed(role, "Vendors", perms))
            Add("Vendors", "Nhà cung cấp", "users", (await _db.Vendors.AsNoTracking()
                    .Where(v => v.Name.Contains(q) || v.Code.Contains(q) || (v.TaxCode != null && v.TaxCode.Contains(q)) || (v.Email != null && v.Email.Contains(q))).OrderBy(v => v.Name).Take(take).ToListAsync())
                .Select(v => new SearchHit(v.Code, v.Name, $"MST {v.TaxCode}", $"/Vendors/Details/{v.Id}", v.Status.GetDisplayName())).ToList(), $"/Vendors?keyword={Uri.EscapeDataString(q)}");
        if (Allowed(role, "Items", perms))
            Add("Items", "Hàng hóa", "box", (await _db.Items.AsNoTracking().Where(i => i.IsActive && (i.Name.Contains(q) || i.Code.Contains(q) || (i.Barcode != null && i.Barcode == q))).OrderBy(i => i.Code).Take(take).ToListAsync())
                .Select(i => new SearchHit(i.Code, i.Name, i.Unit, $"/Items?keyword={Uri.EscapeDataString(i.Code)}", null)).ToList(), $"/Items?keyword={Uri.EscapeDataString(q)}");
        return res;
    }

    /// <summary>Chỉ một kết quả có số trùng đúng từ khóa (không phân biệt hoa thường): dùng để nhảy thẳng tới chứng từ</summary>
    public static SearchHit? ExactHit(IReadOnlyList<SearchGroup> groups, string? query)
    {
        var q = Clean(query);
        var exact = groups.SelectMany(g => g.Hits).Where(h => h.Number.Equals(q, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
        return exact.Count == 1 ? exact[0] : null;
    }
}

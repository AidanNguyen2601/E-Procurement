using System.Security.Claims;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Tests;

/// <summary>Tìm kiếm toàn cục: đúng từ khóa, đúng quyền xem từng loại và từng chứng từ</summary>
public class SearchTests
{
    private static ClaimsPrincipal Who(int id, string role, string dept = "Phòng CNTT") =>
        new(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, id.ToString()), new Claim(ClaimTypes.Role, role), new Claim(ClaimsExtensions.DepartmentClaim, dept) }, "t"));

    private static (EProcDbContext Db, GlobalSearchService Svc, AppUser Req, AppUser Other, Vendor Vendor) Setup()
    {
        var db = TestDb.Create();
        var (buyer, v, _, _, laptop, _) = TestDb.Seed(db);
        laptop.Barcode = "8930001112223";
        var req = new AppUser { Username = "r1", FullName = "Người đề nghị", Role = AppRoles.Requester, Department = "Phòng CNTT", PasswordHash = "x" };
        var other = new AppUser { Username = "r2", FullName = "Người khác", Role = AppRoles.Requester, Department = "Phòng Hành chính", PasswordHash = "x" };
        db.Users.AddRange(req, other); db.SaveChanges();
        db.PurchaseRequests.AddRange(
            new PurchaseRequest { Number = "PR-2026-0001", Title = "Mua laptop cho nhân viên", RequesterId = req.Id, Department = "Phòng CNTT", CompanyId = 1 },
            new PurchaseRequest { Number = "PR-2026-0002", Title = "Mua laptop phòng hành chính", RequesterId = other.Id, Department = "Phòng Hành chính", CompanyId = 1 });
        db.PurchaseOrders.Add(new PurchaseOrder { Number = "PO-2026-0008", VendorId = v.Id, BuyerId = buyer.Id, CompanyId = 1, Total = 5_500_000 });
        db.Rfqs.Add(new Rfq { Number = "RFQ-2026-0003", Title = "Laptop văn phòng", BuyerId = buyer.Id, CompanyId = 1 });
        db.SaveChanges();
        return (db, new GlobalSearchService(db), req, other, v);
    }

    private static Task<List<SearchGroup>> Run(GlobalSearchService s, string q, ClaimsPrincipal u, PermissionSettings? p = null) => s.SearchAsync(q, u, p ?? new PermissionSettings(), 10);

    [Fact]
    public async Task Short_or_blank_keywords_return_nothing_and_long_ones_are_trimmed()
    {
        var (_, svc, _, _, _) = Setup();
        Assert.Empty(await Run(svc, "", Who(1, AppRoles.Buyer)));
        Assert.Empty(await Run(svc, "p", Who(1, AppRoles.Buyer)));
        Assert.Equal(60, GlobalSearchService.Clean(new string('a', 200)).Length);
        Assert.Equal("po", GlobalSearchService.Clean("  po "));
    }

    [Fact]
    public async Task Buyer_finds_documents_vendors_and_items_by_number_name_tax_code_and_barcode()
    {
        var (_, svc, _, _, _) = Setup();
        var buyer = Who(1, AppRoles.Buyer);
        Assert.Equal(new[] { "PR-2026-0001", "PR-2026-0002" }, (await Run(svc, "laptop", buyer)).Single(g => g.Key == "PurchaseRequests").Hits.Select(h => h.Number).OrderBy(x => x));
        Assert.Equal("PO-2026-0008", (await Run(svc, "PO-2026-0008", buyer)).Single(g => g.Key == "PurchaseOrders").Hits.Single().Number);
        Assert.Equal("PO-2026-0008", (await Run(svc, "NCC thử", buyer)).Single(g => g.Key == "PurchaseOrders").Hits.Single().Number);   // theo tên NCC của đơn
        Assert.Equal("NCC001", (await Run(svc, "0100000001", buyer)).Single(g => g.Key == "Vendors").Hits.Single().Number);
        Assert.Equal("LAP", (await Run(svc, "8930001112223", buyer)).Single(g => g.Key == "Items").Hits.Single().Number);
        Assert.DoesNotContain(await Run(svc, "893000111", buyer), g => g.Key == "Items");                                                // mã vạch phải khớp đúng, không khớp một phần
        Assert.Equal("RFQ-2026-0003", (await Run(svc, "văn phòng", buyer)).Single(g => g.Key == "Rfqs").Hits.Single().Number);
        Assert.All((await Run(svc, "laptop", buyer)).SelectMany(g => g.Hits), h => Assert.StartsWith("/", h.Url));
    }

    [Fact]
    public async Task Requesters_only_see_their_own_requests_and_no_other_types()
    {
        var (_, svc, req, other, _) = Setup();
        var groups = await Run(svc, "laptop", Who(req.Id, AppRoles.Requester));
        Assert.Equal("PR-2026-0001", Assert.Single(groups.Single(g => g.Key == "PurchaseRequests").Hits).Number);
        Assert.DoesNotContain(groups, g => g.Key is "Rfqs" or "PurchaseOrders" or "Vendors");
        Assert.Empty(await Run(svc, "PO-2026", Who(req.Id, AppRoles.Requester)));
        Assert.Empty(await Run(svc, "NCC thử", Who(req.Id, AppRoles.Requester)));
        Assert.Equal("PR-2026-0002", (await Run(svc, "PR-2026-000", Who(other.Id, AppRoles.Requester))).Single().Hits.Single().Number);
    }

    [Fact]
    public async Task Department_heads_see_the_whole_department_and_directors_everything()
    {
        var (_, svc, _, _, _) = Setup();
        var head = await Run(svc, "PR-2026-000", Who(99, AppRoles.Approver, "Phòng CNTT"));
        Assert.Equal("PR-2026-0001", head.Single(g => g.Key == "PurchaseRequests").Hits.Single().Number);
        Assert.Equal(2, (await Run(svc, "PR-2026-000", Who(99, AppRoles.Director))).Single(g => g.Key == "PurchaseRequests").Hits.Count);
        var acc = await Run(svc, "laptop", Who(99, AppRoles.Accountant));
        Assert.DoesNotContain(acc, g => g.Key is "Rfqs" or "Tenders" or "DirectAwards");   // kế toán không xem hồ sơ lựa chọn NCC
    }

    [Fact]
    public async Task A_feature_switched_off_for_the_role_disappears_from_the_results()
    {
        var (_, svc, _, _, _) = Setup();
        var perms = new PermissionSettings();
        perms.Denied["Vendors"] = new List<string> { AppRoles.Buyer };
        Assert.DoesNotContain(await Run(svc, "NCC", Who(1, AppRoles.Buyer), perms), g => g.Key == "Vendors");
        Assert.Contains(await Run(svc, "NCC", Who(1, AppRoles.Director), perms), g => g.Key == "Vendors");
    }

    [Fact]
    public async Task Exact_document_number_with_a_single_match_opens_directly()
    {
        var (_, svc, _, _, _) = Setup();
        var groups = await Run(svc, "PO-2026-0008", Who(1, AppRoles.Buyer));
        Assert.Equal("/PurchaseOrders/Details/" + groups.Single().Hits.Single().Url.Split('/').Last(), GlobalSearchService.ExactHit(groups, "PO-2026-0008")!.Url);
        Assert.Null(GlobalSearchService.ExactHit(groups, "PO-2026"));
        Assert.Null(GlobalSearchService.ExactHit(await Run(svc, "laptop", Who(1, AppRoles.Buyer)), "laptop"));
    }

    [Fact]
    public async Task Percent_and_underscore_in_the_keyword_are_literal()
    {
        var (db, svc, _, _, _) = Setup();
        Assert.Empty(await Run(svc, "%%", Who(1, AppRoles.Buyer)));
        Assert.Empty(await Run(svc, "PR_2026", Who(1, AppRoles.Buyer)));
    }
}

using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Data;

/// <summary>
/// Dữ liệu mẫu cho mô hình holding: thêm hai pháp nhân thành viên (ABC, XYZ) với cơ cấu phòng ban, ngân sách, đề nghị mua hàng và đơn hàng riêng,
/// người dùng chỉ thuộc từng pháp nhân (abc.buyer, abc.requester, xyz.buyer, xyz.requester). Chạy lại không tạo trùng.
/// </summary>
public static class SampleHolding
{
    private static readonly (string Code, string Name, string Tax, string Rep, string Address)[] Entities =
    {
        ("ABC", "Công ty TNHH Thương mại ABC", "0309999991", "Nguyễn Minh Hải", "12 Nguyễn Huệ, Quận 1, TP. Hồ Chí Minh"),
        ("XYZ", "Công ty CP Xây dựng XYZ", "0109999992", "Trần Quốc Bảo", "45 Láng Hạ, Đống Đa, Hà Nội"),
    };

    public static async Task<int> LoadAsync(EProcDbContext db, IPasswordHasher<AppUser> hasher)
    {
        using var _noAudit = AuditScope.Suppress();
        var rnd = new Random(20261202); var year = DateTime.Today.Year; var today = DateTime.Today; var made = 0;
        var vendors = await db.Vendors.Where(v => v.Status == VendorStatus.Approved).OrderBy(v => v.Id).Take(30).ToListAsync();
        var items = await db.Items.Where(i => i.ReferencePrice > 0).OrderBy(i => i.Id).Take(60).ToListAsync();
        if (vendors.Count == 0 || items.Count == 0) return 0;
        var rootUnits = await db.OrgUnits.IgnoreQueryFilters().Where(o => o.CompanyId == LegalEntities.RootId).OrderBy(o => o.ParentId.HasValue).ThenBy(o => o.Id).ToListAsync();
        var rootBudgets = await db.Budgets.IgnoreQueryFilters().Where(b => b.CompanyId == LegalEntities.RootId && b.Year == year).ToListAsync();
        var depts = rootUnits.Where(o => o.Type == OrgUnitType.Department).Select(o => o.Name).Distinct().Take(4).ToList();
        if (depts.Count == 0) depts = new List<string> { "Phòng Hành chính" };

        foreach (var (code, name, tax, rep, address) in Entities)
        {
            var e = await db.LegalEntities.FirstOrDefaultAsync(x => x.Code == code);
            if (e != null) continue;                                        // đã nạp
            e = new LegalEntity { Code = code, Name = name, TaxCode = tax, Representative = rep, Address = address, UseCodeInNumber = true, Note = "Pháp nhân mẫu (dữ liệu mẫu holding)" };
            db.LegalEntities.Add(e); await db.SaveChangesAsync();

            // Cơ cấu tổ chức: sao chép cây của pháp nhân gốc
            var map = new Dictionary<int, OrgUnit>();
            foreach (var o in rootUnits)
            {
                var n = new OrgUnit { CompanyId = e.Id, Code = o.Code, Name = o.Name, Type = o.Type, CostCenter = o.CostCenter, Note = o.Note, SortOrder = o.SortOrder, Phone = o.Phone };
                if (o.ParentId is int p && map.TryGetValue(p, out var par)) n.Parent = par;
                db.OrgUnits.Add(n); map[o.Id] = n;
            }
            await db.SaveChangesAsync();

            // Người dùng riêng của pháp nhân + thêm một số người dùng dùng chung vào pháp nhân này
            AppUser NewUser(string u, string full, string role, string dept)
            {
                var x = new AppUser { Username = u, FullName = full, Role = role, Department = dept, Email = $"{u}@{code.ToLower()}.local" };
                x.PasswordHash = hasher.HashPassword(x, "Abc@123"); db.Users.Add(x); return x;
            }
            var lc = code.ToLower();
            var buyer = await db.Users.FirstOrDefaultAsync(u => u.Username == lc + ".buyer") ?? NewUser(lc + ".buyer", $"Nhân viên mua hàng {code}", AppRoles.Buyer, depts[0]);
            var requester = await db.Users.FirstOrDefaultAsync(u => u.Username == lc + ".requester") ?? NewUser(lc + ".requester", $"Người đề nghị {code}", AppRoles.Requester, depts[^1]);
            await db.SaveChangesAsync();
            db.UserEntities.Add(new UserEntity { UserId = buyer.Id, CompanyId = e.Id, IsDefault = true });
            db.UserEntities.Add(new UserEntity { UserId = requester.Id, CompanyId = e.Id, IsDefault = true });
            foreach (var shared in await db.Users.Where(u => u.Username == "approver" || u.Username == "ketoan.tt" || u.Username == "buyer").ToListAsync())
                if (!await db.UserEntities.AnyAsync(x => x.UserId == shared.Id && x.CompanyId == e.Id)) db.UserEntities.Add(new UserEntity { UserId = shared.Id, CompanyId = e.Id });
            await db.SaveChangesAsync();

            // Ngân sách năm = 40% ngân sách pháp nhân gốc
            foreach (var b in rootBudgets.Take(12))
                db.Budgets.Add(new Budget { CompanyId = e.Id, Year = year, Department = b.Department, CategoryId = b.CategoryId, Amount = Math.Round(b.Amount * 0.4m / 1000m) * 1000m, Note = "Mẫu holding" });

            // Đề nghị mua hàng + đơn hàng
            var statuses = new[] { PrStatus.Draft, PrStatus.Submitted, PrStatus.PendingDirector, PrStatus.Approved, PrStatus.Approved, PrStatus.Completed, PrStatus.Completed, PrStatus.Rejected };
            for (var i = 0; i < statuses.Length; i++)
            {
                var date = today.AddDays(-rnd.Next(5, 120));
                var pr = new PurchaseRequest
                {
                    CompanyId = e.Id, Number = $"{code}-PR-{year}-{i + 1:D4}", Title = $"Mua sắm {items[rnd.Next(items.Count)].Name} – {code}", RequesterId = requester.Id, Department = depts[i % depts.Count],
                    RequestDate = date, NeededDate = date.AddDays(20), Status = statuses[i], Purpose = "Đáp ứng nhu cầu hoạt động (dữ liệu mẫu holding)", SubmittedAt = statuses[i] == PrStatus.Draft ? null : date.AddHours(9),
                };
                var s = 1;
                foreach (var it in items.OrderBy(_ => rnd.Next()).Take(rnd.Next(1, 4)))
                    pr.Lines.Add(new PurchaseRequestLine { ItemId = it.Id, Description = it.Name, Unit = it.Unit, Quantity = rnd.Next(1, 12), EstimatedPrice = it.ReferencePrice, SortOrder = s++ });
                pr.Recalculate(); db.PurchaseRequests.Add(pr); made++;
                if (statuses[i] is PrStatus.Completed or PrStatus.Approved && rnd.Next(2) == 0 || statuses[i] == PrStatus.Completed)
                {
                    var v = vendors[rnd.Next(vendors.Count)];
                    var po = new PurchaseOrder
                    {
                        CompanyId = e.Id, Number = $"{code}-PO-{year}-{i + 1:D4}", Vendor = v, PurchaseRequest = pr, BuyerId = buyer.Id, Method = ProcurementMethod.CompetitiveQuotation,
                        OrderDate = date.AddDays(3), DeliveryDate = date.AddDays(18), Status = statuses[i] == PrStatus.Completed ? PoStatus.Received : PoStatus.Issued, VatPercent = 10, IssuedAt = date.AddDays(3),
                    };
                    s = 1; foreach (var l in pr.Lines) po.Lines.Add(new PurchaseOrderLine { ItemId = l.ItemId, Description = l.Description, Unit = l.Unit, Quantity = l.Quantity, UnitPrice = l.EstimatedPrice, Amount = l.Quantity * l.EstimatedPrice, ReceivedQuantity = statuses[i] == PrStatus.Completed ? l.Quantity : 0, SortOrder = s++ });
                    po.Recalculate(); db.PurchaseOrders.Add(po); made++;
                }
            }
            await db.SaveChangesAsync();
        }
        return made;
    }
}

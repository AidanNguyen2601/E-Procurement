using System.Text;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Data;

/// <summary>
/// Dữ liệu mẫu kiểm soát gian lận: đề nghị đổi tài khoản NCC ở đủ các bước, khai báo quan hệ lợi ích, và các tình huống để báo cáo
/// "Phát hiện bất thường" có kết quả (PO chia nhỏ dưới ngưỡng, NCC dùng chung điện thoại / tài khoản, NCC mới nhận đơn lớn).
/// Mọi bản ghi mang dấu <see cref="Marker"/> hoặc mã NCC "MAU-…" để gỡ sạch. Vi phạm phân tách nhiệm vụ lấy từ chính phiếu nhận hàng mẫu.
/// </summary>
public static class SampleControls
{
    public const string Marker = "[Mẫu] ";
    private static readonly byte[] Letter = Encoding.UTF8.GetBytes("Giấy xác nhận tài khoản của ngân hàng (nội dung mẫu).");

    public static async Task<List<string>> LoadAsync(EProcDbContext db)
    {
        var done = new List<string>();
        if (await db.VendorBankChanges.AnyAsync(c => c.Reason != null && c.Reason.StartsWith(Marker))) return done;
        using var _noAudit = AuditScope.Suppress();
        var buyer = await db.Users.FirstOrDefaultAsync(u => u.Username == "buyer"); var buyer2 = await db.Users.FirstOrDefaultAsync(u => u.Username == "buyer2") ?? buyer;
        var director = await db.Users.FirstOrDefaultAsync(u => u.Role == AppRoles.Director); var accountant = await db.Users.FirstOrDefaultAsync(u => u.Role == AppRoles.Accountant) ?? director;
        if (buyer == null || buyer2 == null || director == null || accountant == null) return done;
        var vendors = await db.Vendors.Where(v => v.Status == VendorStatus.Approved && !v.Code.StartsWith("MAU-")).OrderBy(v => v.Id).Take(8).ToListAsync();
        if (vendors.Count < 6) return done;
        var now = DateTime.Now;
        var portalUser = await db.VendorUsers.FirstOrDefaultAsync(u => u.VendorId == vendors[0].Id);

        // ---- 1. Đổi tài khoản NCC ở từng bước
        VendorBankChange Bc(Vendor v, string bank, string acc, string reason, BankChangeStatus st, DateTime at) => new()
        {
            VendorId = v.Id, OldBankName = v.BankName, OldBankAccount = v.BankAccount, NewBankName = bank, NewBankAccount = acc, Reason = Marker + reason, Status = st, RequestedAt = at,
            FileName = "giay-xac-nhan-ngan-hang-mau.txt", ContentType = "text/plain", Size = Letter.Length, Data = Letter
        };
        var c1 = Bc(vendors[0], "Ngân hàng TMCP Á Châu (ACB)", "246813579", "Đổi sang tài khoản mới tại chi nhánh gần kho", BankChangeStatus.Requested, now.AddHours(-5));
        if (portalUser != null) c1.RequestedByVendorUserId = portalUser.Id; else c1.RequestedById = buyer.Id;
        var c2 = Bc(vendors[1], "Ngân hàng TMCP Kỹ Thương (Techcombank)", "190300112233", "Chuyển ngân hàng giao dịch chính", BankChangeStatus.Verified, now.AddDays(-2));
        c2.RequestedById = buyer.Id; c2.VerifiedById = buyer2.Id; c2.VerifiedAt = now.AddDays(-1);
        c2.VerifyNote = Marker + "Gọi số 028 3822 xxxx trong hồ sơ, bà Lan (kế toán trưởng) xác nhận đúng NCC đề nghị đổi tài khoản.";
        var dupAcc = vendors[5].BankAccount;                                  // trùng tài khoản NCC khác → cảnh báo
        var c3 = Bc(vendors[2], vendors[5].BankName ?? "Ngân hàng TMCP Ngoại thương (Vietcombank)", string.IsNullOrWhiteSpace(dupAcc) ? "0011002233445" : dupAcc,
            "Đề nghị đổi tài khoản (có cảnh báo trùng NCC khác)", BankChangeStatus.Requested, now.AddDays(-1));
        c3.RequestedById = buyer.Id; c3.DuplicateWarning = $"Tài khoản đang được NCC khác sử dụng: {vendors[5].Code} – {vendors[5].Name}.";
        var c4 = Bc(vendors[3], "Ngân hàng TMCP Quân đội (MB)", "0987654321001", "Đổi tài khoản sau khi đóng tài khoản cũ", BankChangeStatus.Approved, now.AddDays(-2));
        c4.RequestedById = buyer.Id; c4.VerifiedById = buyer2.Id; c4.VerifiedAt = now.AddDays(-2).AddHours(3); c4.VerifyNote = Marker + "Đã gọi lại số trong hồ sơ, giám đốc NCC xác nhận.";
        c4.DecidedById = accountant.Id; c4.DecidedAt = now.AddDays(-1); c4.DecisionNote = "Đã đối chiếu giấy xác nhận ngân hàng.";
        var c5 = Bc(vendors[4], "Ngân hàng TMCP Công thương (VietinBank)", "1122334455", "Đề nghị gửi từ một địa chỉ email lạ", BankChangeStatus.Rejected, now.AddDays(-6));
        c5.RequestedById = buyer.Id; c5.VerifiedById = buyer2.Id; c5.VerifiedAt = now.AddDays(-5); c5.VerifyNote = Marker + "Gọi số hồ sơ: NCC cho biết không gửi đề nghị này.";
        c5.DecidedById = director.Id; c5.DecidedAt = now.AddDays(-5).AddHours(2); c5.DecisionNote = "Nghi giả mạo – từ chối, báo NCC kiểm tra email.";
        db.VendorBankChanges.AddRange(c1, c2, c3, c4, c5);
        vendors[3].BankName = c4.NewBankName; vendors[3].BankAccount = c4.NewBankAccount; vendors[3].BankChangedAt = c4.DecidedAt;   // đang trong thời gian tạm giữ chi
        await db.SaveChangesAsync();
        void H(VendorBankChange c, AppUser u, string action, string? comment, DateTime at) => db.ApprovalHistories.Add(new ApprovalHistory { DocumentType = DocType.BankChange, DocumentId = c.Id, UserId = u.Id, Action = action, Comment = comment, CreatedAt = at });
        foreach (var c in new[] { c1, c2, c3, c4, c5 }) H(c, c.RequestedById == buyer.Id ? buyer : buyer, "Lập đề nghị đổi tài khoản", $"{c.NewBankAccount} – {c.NewBankName}", c.RequestedAt);
        H(c2, buyer2, "Đã gọi lại xác minh", c2.VerifyNote, c2.VerifiedAt!.Value);
        H(c4, buyer2, "Đã gọi lại xác minh", c4.VerifyNote, c4.VerifiedAt!.Value); H(c4, accountant, "Duyệt và áp dụng tài khoản mới", c4.DecisionNote, c4.DecidedAt!.Value);
        H(c5, buyer2, "Đã gọi lại xác minh", c5.VerifyNote, c5.VerifiedAt!.Value); H(c5, director, "Từ chối đổi tài khoản", c5.DecisionNote, c5.DecidedAt!.Value);
        done.Add("5 đề nghị đổi tài khoản NCC (chờ xác minh, chờ duyệt, trùng tài khoản, đã áp dụng đang tạm giữ chi, bị từ chối)");

        // ---- 2. Sổ khai báo quan hệ lợi ích
        db.ConflictInterests.AddRange(
            new ConflictInterest { UserId = buyer2.Id, VendorId = vendors[7 % vendors.Count].Id, Relation = ConflictRelation.Family, Description = Marker + "Anh ruột là giám đốc công ty này", Source = "Tự khai báo", DeclaredById = buyer2.Id, DeclaredAt = now.AddDays(-20) },
            new ConflictInterest { UserId = accountant.Id, VendorId = vendors[6 % vendors.Count].Id, Relation = ConflictRelation.Shareholder, Description = Marker + "Sở hữu 5% cổ phần (đã chuyển nhượng)", Source = "Tự khai báo", DeclaredById = accountant.Id, DeclaredAt = now.AddDays(-90),
                IsActive = false, EndedAt = now.AddDays(-30), EndedById = director.Id, EndedNote = "Đã chuyển nhượng hết cổ phần, có hợp đồng chuyển nhượng" });
        done.Add("2 khai báo quan hệ lợi ích (1 đang hiệu lực, 1 đã chấm dứt)");

        // ---- 3. Tình huống cho báo cáo "Phát hiện bất thường"
        string MobileDup = "0903 777 888", BankDup = "7771112223334";
        var sharedA = new Vendor { Code = "MAU-TRUNG-01", Name = Marker + "Công ty TNHH An Phát", TaxCode = "0399000011", Status = VendorStatus.Approved, Phone = MobileDup, BankAccount = BankDup, BankName = "Ngân hàng TMCP Á Châu (ACB)", Address = "88 Nguyễn Trãi, Quận 5", Email = "anphat@mau.vn", PaymentTerms = "Thanh toán 30 ngày" };
        var sharedB = new Vendor { Code = "MAU-TRUNG-02", Name = Marker + "Công ty TNHH Phát An", TaxCode = "0399000028", Status = VendorStatus.Approved, Phone = MobileDup, BankAccount = BankDup, BankName = "Ngân hàng TMCP Á Châu (ACB)", Address = "90 Nguyễn Trãi, Quận 5", Email = "phatan@mau.vn", PaymentTerms = "Thanh toán 30 ngày" };
        var fresh = new Vendor { Code = "MAU-MOI-01", Name = Marker + "Công ty TNHH Khởi Nghiệp Mới", TaxCode = "0399000035", Status = VendorStatus.Approved, Phone = "0911 000 111", BankAccount = "5550001112", BankName = "Ngân hàng TMCP Quân đội (MB)", Address = "5 Lê Lợi, Quận 1", CreatedAt = now.AddDays(-6) };
        db.Vendors.AddRange(sharedA, sharedB, fresh); await db.SaveChangesAsync();
        var item = await db.Items.OrderBy(i => i.Id).FirstAsync();
        PurchaseOrder Po(string no, Vendor v, decimal price, int daysAgo, AppUser creator)
        {
            var po = new PurchaseOrder { Number = no, VendorId = v.Id, BuyerId = creator.Id, Method = ProcurementMethod.CompetitiveQuotation, OrderDate = now.Date.AddDays(-daysAgo), DeliveryDate = now.Date.AddDays(14 - daysAgo), Status = PoStatus.Issued, VatPercent = 10, IssuedAt = now.AddDays(-daysAgo), CreatedAt = now.AddDays(-daysAgo) };
            po.Lines.Add(new PurchaseOrderLine { ItemId = item.Id, Description = item.Name, Unit = item.Unit, Quantity = 1, UnitPrice = price, Amount = price, SortOrder = 1 });
            po.Recalculate(); db.PurchaseOrders.Add(po); return po;
        }
        var split = new[] { Po("MAU-PO-BT-01", vendors[0], 58_000_000, 12, buyer2), Po("MAU-PO-BT-02", vendors[0], 49_000_000, 10, buyer2), Po("MAU-PO-BT-03", vendors[0], 45_000_000, 9, buyer2) };
        var big = Po("MAU-PO-BT-04", fresh, 240_000_000, 3, buyer);
        await db.SaveChangesAsync();
        foreach (var p in split.Append(big))
        {
            var creator = p == big ? buyer : buyer2;
            db.ApprovalHistories.Add(new ApprovalHistory { DocumentType = DocType.PO, DocumentId = p.Id, UserId = creator.Id, Action = "Tạo đơn mua hàng", CreatedAt = p.CreatedAt });
        }
        await db.SaveChangesAsync();
        done.Add("Tình huống bất thường: 3 PO chia nhỏ dưới ngưỡng duyệt, 2 NCC dùng chung điện thoại và tài khoản, NCC mới tạo nhận đơn lớn");
        return done;
    }

    public static async Task RemoveAsync(EProcDbContext db)
    {
        var changes = await db.VendorBankChanges.Where(c => c.Reason != null && c.Reason.StartsWith(Marker)).ToListAsync();
        foreach (var c in changes.Where(c => c.Status == BankChangeStatus.Approved))      // trả lại tài khoản cũ cho NCC
        {
            var v = await db.Vendors.FirstOrDefaultAsync(x => x.Id == c.VendorId);
            if (v != null && v.BankAccount == c.NewBankAccount) { v.BankName = c.OldBankName; v.BankAccount = c.OldBankAccount; v.BankChangedAt = null; }
        }
        var ids = changes.Select(c => c.Id).ToList();
        await db.ApprovalHistories.Where(h => h.DocumentType == DocType.BankChange && ids.Contains(h.DocumentId)).ExecuteDeleteAsync();
        await db.DocumentSignatures.Where(h => h.DocumentType == DocType.BankChange && ids.Contains(h.DocumentId)).ExecuteDeleteAsync();
        db.VendorBankChanges.RemoveRange(changes);
        db.ConflictInterests.RemoveRange(await db.ConflictInterests.Where(c => c.Description.StartsWith(Marker)).ToListAsync());
        await db.SaveChangesAsync();
        var vIds = await db.Vendors.Where(v => v.Code.StartsWith("MAU-TRUNG-") || v.Code.StartsWith("MAU-MOI-")).Select(v => v.Id).ToListAsync();
        var poIds = await db.PurchaseOrders.Where(p => p.Number.StartsWith("MAU-PO-BT-")).Select(p => p.Id).ToListAsync();
        await db.ApprovalHistories.Where(h => h.DocumentType == DocType.PO && poIds.Contains(h.DocumentId)).ExecuteDeleteAsync();
        await db.PurchaseOrderLines.Where(l => poIds.Contains(l.PurchaseOrderId)).ExecuteDeleteAsync();
        await db.PurchaseOrders.Where(p => poIds.Contains(p.Id)).ExecuteDeleteAsync();
        await db.VendorRiskSnapshots.Where(s => vIds.Contains(s.VendorId)).ExecuteDeleteAsync();
        await db.VendorEvaluations.Where(e => vIds.Contains(e.VendorId)).ExecuteDeleteAsync();
        await db.Vendors.Where(v => vIds.Contains(v.Id)).ExecuteDeleteAsync();
    }
}

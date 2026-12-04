using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Quy tắc đổi tài khoản ngân hàng NCC: 3 bước độc lập (đề nghị → xác minh gọi lại → phê duyệt) để chặn giả mạo NCC.</summary>
public static class BankChangeRules
{
    /// <summary>Chỉ giữ chữ và số, in hoa – dùng để so sánh số tài khoản giữa các NCC</summary>
    public static string Normalize(string? acc) => new string((acc ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

    /// <summary>Kiểm tra đề nghị mới; trả về thông báo lỗi hoặc null</summary>
    public static string? ValidateRequest(string? oldBank, string? oldAccount, string? newBank, string? newAccount, bool hasFile)
    {
        if (string.IsNullOrWhiteSpace(newBank)) return "Nhập tên ngân hàng mới.";
        if (BankFile.AccountOk(newAccount) == "") return "Số tài khoản mới phải gồm 6–20 chữ và số.";
        if (Normalize(newAccount) == Normalize(oldAccount) && string.Equals(newBank.Trim(), (oldBank ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
            return "Tài khoản mới trùng tài khoản hiện tại.";
        if (!hasFile) return "Đính kèm giấy xác nhận tài khoản của ngân hàng (hoặc mẫu ủy nhiệm chi có dấu ngân hàng).";
        return null;
    }

    /// <summary>Người xác minh phải khác người đề nghị (nội bộ) và là bộ phận mua hàng; cần ghi kết quả gọi lại</summary>
    public static string? CanVerify(VendorBankChange c, int userId, bool isPurchasing, string? note)
    {
        if (c.Status != BankChangeStatus.Requested) return "Đề nghị không ở bước chờ xác minh.";
        if (!isPurchasing) return "Chỉ bộ phận mua hàng xác minh được.";
        if (c.RequestedById == userId) return "Người đề nghị không được tự xác minh.";
        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length < 10)
            return "Ghi rõ kết quả gọi lại: số điện thoại đã gọi (lấy từ hồ sơ có sẵn, không dùng số trong đề nghị), người nghe máy và xác nhận.";
        return null;
    }

    /// <summary>Người phê duyệt là Giám đốc hoặc Kế toán, khác người đề nghị và người xác minh; NCC khác đang dùng cùng tài khoản thì bắt buộc ghi ý kiến</summary>
    public static string? CanDecide(VendorBankChange c, int userId, bool isApproverRole, bool approve, string? note)
    {
        if (c.Status != BankChangeStatus.Verified) return "Đề nghị chưa được xác minh hoặc đã xử lý.";
        if (!isApproverRole) return "Chỉ Giám đốc hoặc Kế toán phê duyệt đổi tài khoản.";
        if (c.RequestedById == userId) return "Người đề nghị không được tự phê duyệt.";
        if (c.VerifiedById == userId) return "Người xác minh không được đồng thời phê duyệt (phân tách nhiệm vụ).";
        if (!approve && string.IsNullOrWhiteSpace(note)) return "Nhập lý do từ chối.";
        if (approve && !string.IsNullOrEmpty(c.DuplicateWarning) && string.IsNullOrWhiteSpace(note))
            return "Tài khoản mới đang được NCC khác sử dụng – ghi ý kiến giải trình trước khi duyệt.";
        return null;
    }

    /// <summary>Thời điểm được phép chi sau lần đổi tài khoản gần nhất; null = không bị giữ</summary>
    public static DateTime? HoldUntil(DateTime? changedAt, int holdDays) =>
        changedAt.HasValue && holdDays > 0 ? changedAt.Value.AddDays(holdDays) : null;

    /// <summary>Các NCC khác đang dùng cùng số tài khoản (so sánh sau chuẩn hóa)</summary>
    public static async Task<List<Vendor>> DuplicatesAsync(EProcDbContext db, int vendorId, string newAccount)
    {
        var n = Normalize(newAccount);
        if (n == "") return new();
        var candidates = await db.Vendors.AsNoTracking().Where(v => v.Id != vendorId && v.BankAccount != null).ToListAsync();
        return candidates.Where(v => Normalize(v.BankAccount) == n).ToList();
    }

    public static async Task ApplyAsync(EProcDbContext db, VendorBankChange c, DateTime now)
    {
        var v = await db.Vendors.FirstAsync(x => x.Id == c.VendorId);
        v.BankName = c.NewBankName; v.BankAccount = c.NewBankAccount; v.BankChangedAt = now;
    }
}

/// <summary>Sổ quan hệ lợi ích: người có khai báo đang hiệu lực với NCC không được chấm, duyệt hay chọn NCC đó.</summary>
public static class ConflictRules
{
    public static string RelationText(ConflictInterest c) => c.Relation.GetDisplayName() + ": " + c.Description;

    /// <summary>Khai báo đang hiệu lực của người dùng với các NCC (khóa theo mã NCC)</summary>
    public static async Task<Dictionary<int, ConflictInterest>> ActiveAsync(EProcDbContext db, int userId, IEnumerable<int?> vendorIds)
    {
        var ids = vendorIds.Where(i => i.HasValue).Select(i => i!.Value).Distinct().ToList();
        if (ids.Count == 0) return new();
        var list = await db.ConflictInterests.AsNoTracking().Include(c => c.Vendor)
            .Where(c => c.UserId == userId && c.IsActive && ids.Contains(c.VendorId)).ToListAsync();
        return list.GroupBy(c => c.VendorId).ToDictionary(g => g.Key, g => g.First());
    }

    /// <summary>Thông báo chặn nếu người dùng có quan hệ lợi ích với một trong các NCC; null nếu không</summary>
    public static async Task<string?> BlockAsync(EProcDbContext db, int userId, params int?[] vendorIds)
    {
        var found = await ActiveAsync(db, userId, vendorIds);
        if (found.Count == 0) return null;
        var c = found.Values.First();
        return I18n.T("Bạn đã khai báo quan hệ lợi ích với {0} ({1}) – không được xử lý chứng từ của nhà cung cấp này. Chuyển cho người khác xử lý.", c.Vendor?.Name ?? "NCC", c.Relation.GetDisplayName());
    }

    /// <summary>Thêm / cập nhật khai báo; trả về bản ghi (đã có thì không thêm trùng)</summary>
    public static async Task<ConflictInterest> DeclareAsync(EProcDbContext db, int userId, int vendorId, ConflictRelation relation, string description, string? source, int declaredById)
    {
        var ex = await db.ConflictInterests.FirstOrDefaultAsync(c => c.UserId == userId && c.VendorId == vendorId && c.IsActive);
        if (ex != null) return ex;
        var c = new ConflictInterest { UserId = userId, VendorId = vendorId, Relation = relation, Description = description.Trim(), Source = source, DeclaredById = declaredById, DeclaredAt = DateTime.Now };
        db.ConflictInterests.Add(c);
        return c;
    }

    public static string AddRecused(string? ids, int userId)
    {
        var set = (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        set.Add(userId.ToString());
        return string.Join(",", set);
    }
}

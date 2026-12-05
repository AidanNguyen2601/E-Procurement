using System.Text.Json;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Quy tắc bảo vệ dữ liệu cá nhân (Nghị định 13/2023/NĐ-CP) – thuần logic, kiểm thử được</summary>
public static class PrivacyRules
{
    /// <summary>Hạn xử lý yêu cầu của chủ thể: 72 giờ kể từ khi nhận</summary>
    public const int RequestHours = 72;
    /// <summary>Hạn thông báo sự cố cho cơ quan chuyên trách: 72 giờ kể từ khi phát hiện</summary>
    public const int BreachHours = 72;

    public static DateTime RequestDue(DateTime received) => received.AddHours(RequestHours);
    public static DateTime BreachDue(DateTime detected) => detected.AddHours(BreachHours);

    public static bool RequestOverdue(DsrStatus st, DateTime due, DateTime now) => st is DsrStatus.Received or DsrStatus.Processing && now > due;
    public static bool BreachOverdue(BreachStatus st, DateTime due, DateTime now) => st == BreachStatus.Open && now > due;

    /// <summary>Giờ còn lại tới hạn (âm = đã quá hạn)</summary>
    public static double HoursLeft(DateTime due, DateTime now) => Math.Round((due - now).TotalHours, 1);

    public static string? ValidateRequest(DsrKind kind, string? description)
    {
        if (kind is DsrKind.Correct or DsrKind.Restrict or DsrKind.Object && string.IsNullOrWhiteSpace(description)) return "Mô tả nội dung cần chỉnh sửa / hạn chế / phản đối.";
        if (description is { Length: > 1000 }) return "Mô tả quá dài (tối đa 1000 ký tự).";
        return null;
    }

    public static string? ValidateComplete(DsrStatus to, string? note)
    {
        if (to is DsrStatus.Completed or DsrStatus.Rejected && string.IsNullOrWhiteSpace(note)) return "Nhập kết quả xử lý hoặc lý do từ chối.";
        return null;
    }

    public static bool CanTransition(DsrStatus from, DsrStatus to) => from switch
    {
        DsrStatus.Received => to is DsrStatus.Processing or DsrStatus.Completed or DsrStatus.Rejected,
        DsrStatus.Processing => to is DsrStatus.Completed or DsrStatus.Rejected,
        _ => false
    };

    public static string? ValidateBreach(string? description, int affected, bool notified, DateTime? notifiedAt, DateTime detected)
    {
        if (string.IsNullOrWhiteSpace(description)) return "Mô tả sự cố.";
        if (affected < 0) return "Số chủ thể bị ảnh hưởng không hợp lệ.";
        if (notified && notifiedAt == null) return "Nhập thời điểm đã thông báo cơ quan chức năng.";
        if (notifiedAt != null && notifiedAt < detected) return "Thời điểm thông báo không thể trước thời điểm phát hiện.";
        return null;
    }

    public static string? ValidateConsent(string? purpose) => string.IsNullOrWhiteSpace(purpose) ? "Nhập mục đích xử lý." : null;

    /// <summary>Trạng thái đồng ý hiện tại cho từng mục đích: bản ghi mới nhất thắng</summary>
    public static Dictionary<string, bool> CurrentConsent(IEnumerable<ConsentRecord> records) =>
        records.GroupBy(r => r.Purpose.Trim(), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.RecordedAt).ThenByDescending(r => r.Id).First().Granted, StringComparer.OrdinalIgnoreCase);

    /// <summary>Mã ẩn danh ổn định cho một chủ thể</summary>
    public static string AnonName(PrivacySubject t, int id) => $"Đã ẩn danh {(int)t}-{id}";
    public static string AnonEmail(PrivacySubject t, int id) => $"anonymized-{(int)t}-{id}@anonymized.invalid";
    public static bool IsAnonymized(string? email) => email != null && email.EndsWith("@anonymized.invalid", StringComparison.OrdinalIgnoreCase);

    /// <summary>Hoạt động xử lý mặc định để quản trị rà soát lại cho phù hợp thực tế doanh nghiệp</summary>
    public static IReadOnlyList<DataProcessingActivity> DefaultActivities() => new List<DataProcessingActivity>
    {
        new() { Name = "Quản lý tài khoản người dùng nội bộ", Purpose = "Xác thực, phân quyền và ghi nhận người thực hiện thao tác trên hệ thống mua sắm", DataCategories = "Họ tên, tên đăng nhập, email, phòng ban, lịch sử đăng nhập, địa chỉ IP", Subjects = "Nhân viên, người duyệt", Basis = LegalBasis.Contract, RetentionMonths = 60, Recipients = "Quản trị hệ thống", Owner = "Phòng CNTT" },
        new() { Name = "Quản lý nhà cung cấp và đầu mối liên hệ", Purpose = "Mời thầu, ký hợp đồng, giao nhận và thanh toán", DataCategories = "Tên người liên hệ, số điện thoại, email, chức vụ, tài khoản ngân hàng", Subjects = "Đại diện / nhân viên của nhà cung cấp", Basis = LegalBasis.Contract, RetentionMonths = 120, Recipients = "Bộ phận mua hàng, kế toán", Owner = "Phòng Mua hàng" },
        new() { Name = "Cổng nhà cung cấp", Purpose = "Cho nhà cung cấp nộp báo giá, hồ sơ dự thầu, hồ sơ năng lực", DataCategories = "Họ tên, email đăng nhập, điện thoại, chức vụ", Subjects = "Người dùng cổng NCC", Basis = LegalBasis.Consent, RetentionMonths = 60, Owner = "Phòng Mua hàng" },
        new() { Name = "Chữ ký xác nhận phê duyệt", Purpose = "Chứng minh người duyệt, chống chối bỏ", DataCategories = "Mã người dùng, thời điểm, địa chỉ IP, thiết bị", Subjects = "Người duyệt", Basis = LegalBasis.LegalObligation, RetentionMonths = 120, Owner = "Phòng CNTT" },
        new() { Name = "Kê khai xung đột lợi ích", Purpose = "Phòng ngừa xung đột lợi ích trong lựa chọn nhà cung cấp", DataCategories = "Quan hệ cá nhân với nhà cung cấp", Subjects = "Nhân viên mua sắm", Basis = LegalBasis.LegalObligation, RetentionMonths = 60, Sensitive = true, Owner = "Pháp chế" },
    };
}

/// <summary>Truy xuất, ẩn danh dữ liệu cá nhân theo yêu cầu của chủ thể</summary>
public class PrivacyService
{
    private readonly EProcDbContext _db;
    public PrivacyService(EProcDbContext db) { _db = db; }

    public async Task<string?> NameOfAsync(PrivacySubject t, int id) => t switch
    {
        PrivacySubject.User => (await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id))?.FullName,
        PrivacySubject.VendorUser => (await _db.VendorUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id))?.FullName,
        PrivacySubject.VendorContact => (await _db.Vendors.AsNoTracking().FirstOrDefaultAsync(v => v.Id == id)) is { } v ? (v.ContactPerson ?? v.Name) : null,
        _ => null
    };

    /// <summary>Gói dữ liệu cá nhân của chủ thể (JSON) để trả lời yêu cầu truy cập</summary>
    public async Task<string> ExportAsync(PrivacySubject t, int id)
    {
        object? data = null;
        switch (t)
        {
            case PrivacySubject.User:
                var u = await _db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
                if (u != null) data = new
                {
                    Loai = "Người dùng nội bộ", u.Username, u.FullName, u.Email, u.Department, u.Role, u.IsActive, u.CreatedAt, u.LastLoginAt, u.TwoFactorEnabled,
                    SoLanPheDuyet = await _db.ApprovalHistories.CountAsync(h => h.UserId == id),
                    SoChuKy = await _db.DocumentSignatures.CountAsync(s => s.UserId == id),
                    SoBinhLuan = await _db.DocComments.CountAsync(c => c.UserId == id),
                    DongY = await _db.ConsentRecords.AsNoTracking().Where(c => c.SubjectType == t && c.SubjectId == id).OrderBy(c => c.RecordedAt).Select(c => new { c.Purpose, c.Granted, c.RecordedAt, c.Source }).ToListAsync()
                };
                break;
            case PrivacySubject.VendorUser:
                var vu = await _db.VendorUsers.AsNoTracking().Include(x => x.Vendor).FirstOrDefaultAsync(x => x.Id == id);
                if (vu != null) data = new
                {
                    Loai = "Tài khoản cổng NCC", vu.Email, vu.FullName, vu.Phone, vu.Position, NhaCungCap = vu.Vendor?.Name, vu.IsActive, vu.LastLoginAt,
                    DongY = await _db.ConsentRecords.AsNoTracking().Where(c => c.SubjectType == t && c.SubjectId == id).OrderBy(c => c.RecordedAt).Select(c => new { c.Purpose, c.Granted, c.RecordedAt, c.Source }).ToListAsync()
                };
                break;
            case PrivacySubject.VendorContact:
                var v = await _db.Vendors.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
                if (v != null) data = new
                {
                    Loai = "Đầu mối liên hệ của NCC", NhaCungCap = v.Name, v.ContactPerson, v.ContactPhone, v.Email,
                    DongY = await _db.ConsentRecords.AsNoTracking().Where(c => c.SubjectType == t && c.SubjectId == id).OrderBy(c => c.RecordedAt).Select(c => new { c.Purpose, c.Granted, c.RecordedAt, c.Source }).ToListAsync()
                };
                break;
        }
        return JsonSerializer.Serialize(new { XuatLuc = DateTime.Now, ChuThe = t.ToString(), Ma = id, DuLieu = data }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    /// <summary>Ẩn danh dữ liệu định danh. Chứng từ và lịch sử giữ nguyên (nghĩa vụ lưu trữ) nhưng không còn nhận diện được cá nhân. Trả về mô tả đã làm.</summary>
    public async Task<string> AnonymizeAsync(PrivacySubject t, int id, int actingUserId)
    {
        switch (t)
        {
            case PrivacySubject.User:
                if (id == actingUserId) throw new InvalidOperationException("Không tự ẩn danh tài khoản của chính mình.");
                var u = await _db.Users.FindAsync(id) ?? throw new InvalidOperationException("Không tìm thấy người dùng.");
                if (u.Role == AppRoles.Admin && await _db.Users.CountAsync(x => x.Role == AppRoles.Admin && x.IsActive && x.Id != id) == 0) throw new InvalidOperationException("Không ẩn danh Quản trị cuối cùng đang hoạt động.");
                u.FullName = PrivacyRules.AnonName(t, id); u.Email = PrivacyRules.AnonEmail(t, id); u.Username = "anon" + id; u.IsActive = false;
                u.PasswordHash = Guid.NewGuid().ToString("N"); u.TwoFactorEnabled = false; u.TwoFactorSecret = null; u.TwoFactorRecovery = null; u.UiPrefs = null;
                await _db.SaveChangesAsync();
                return "Đã ẩn danh họ tên, email, tên đăng nhập và khóa tài khoản; lịch sử duyệt giữ nguyên theo nghĩa vụ lưu trữ.";
            case PrivacySubject.VendorUser:
                var vu = await _db.VendorUsers.FindAsync(id) ?? throw new InvalidOperationException("Không tìm thấy tài khoản cổng NCC.");
                vu.FullName = PrivacyRules.AnonName(t, id); vu.Email = PrivacyRules.AnonEmail(t, id); vu.Phone = null; vu.Position = null; vu.IsActive = false; vu.PasswordHash = Guid.NewGuid().ToString("N");
                await _db.SaveChangesAsync();
                return "Đã ẩn danh họ tên, email, điện thoại, chức vụ và khóa tài khoản cổng NCC.";
            case PrivacySubject.VendorContact:
                var v = await _db.Vendors.FindAsync(id) ?? throw new InvalidOperationException("Không tìm thấy nhà cung cấp.");
                v.ContactPerson = null; v.ContactPhone = null;
                await _db.SaveChangesAsync();
                return "Đã xóa tên và số điện thoại đầu mối liên hệ; thông tin pháp nhân của nhà cung cấp giữ nguyên.";
        }
        throw new InvalidOperationException("Loại chủ thể không hợp lệ.");
    }
}

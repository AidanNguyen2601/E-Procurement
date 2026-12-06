namespace EProcurement.Web.Infrastructure;

/// <summary>Chính sách mật khẩu khi ĐẶT / ĐỔI (không áp khi đăng nhập, để tài khoản cũ vẫn vào được và buộc đổi dần):
/// tối thiểu 10 ký tự, có ít nhất 3 trong 4 nhóm (chữ thường, chữ hoa, số, ký hiệu), không chứa tên đăng nhập / phần đầu email,
/// không nằm trong danh sách mật khẩu phổ biến, không trùng mật khẩu hiện tại.</summary>
public static class PasswordPolicy
{
    public const int MinLength = 10;
    public const int MaxLength = 100;

    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "password1", "password123", "passw0rd", "p@ssw0rd", "p@ssword", "qwerty", "qwerty123", "qwertyuiop", "abc123", "abc@123", "abcd1234", "abcd@1234",
        "12345678", "123456789", "1234567890", "111111", "000000", "admin", "admin123", "admin@123", "administrator", "welcome", "welcome1", "letmein", "iloveyou",
        "matkhau", "matkhau123", "vietnam", "vietnam123", "congty", "congty123", "eprocurement", "eproc123", "eproc@123", "changeme", "default", "guest", "root", "toor"
    };

    /// <summary>Danh sách lỗi (rỗng = đạt). Mỗi lỗi là một câu tiếng Việt sẵn dịch qua I18n.T</summary>
    public static List<string> Check(string? password, string? username = null, string? email = null, bool? sameAsCurrent = null)
    {
        var errs = new List<string>();
        var p = password ?? "";
        if (p.Length < MinLength) errs.Add($"Mật khẩu tối thiểu {MinLength} ký tự.");
        if (p.Length > MaxLength) errs.Add($"Mật khẩu tối đa {MaxLength} ký tự.");
        var classes = (p.Any(char.IsLower) ? 1 : 0) + (p.Any(char.IsUpper) ? 1 : 0) + (p.Any(char.IsDigit) ? 1 : 0) + (p.Any(c => !char.IsLetterOrDigit(c)) ? 1 : 0);
        if (classes < 3) errs.Add("Mật khẩu cần ít nhất 3 trong 4 nhóm: chữ thường, chữ hoa, chữ số, ký hiệu.");
        var low = p.ToLowerInvariant();
        foreach (var part in new[] { username, email?.Split('@')[0] })
            if (!string.IsNullOrWhiteSpace(part) && part.Trim().Length >= 3 && low.Contains(part.Trim().ToLowerInvariant())) { errs.Add("Mật khẩu không được chứa tên đăng nhập hoặc email."); break; }
        if (Common.Contains(p) || Common.Contains(StripTail(p))) errs.Add("Mật khẩu quá phổ biến – chọn mật khẩu khó đoán hơn.");
        if (p.Length >= 4 && p.Distinct().Count() < 5) errs.Add("Mật khẩu không được chỉ lặp một vài ký tự.");
        if (sameAsCurrent == true) errs.Add("Mật khẩu mới phải khác mật khẩu hiện tại.");
        return errs;
    }

    /// <summary>Mật khẩu tạm ngẫu nhiên (mặc định 12 ký tự) đạt chính sách: đủ 4 nhóm, không dùng ký tự dễ nhầm (0 O 1 l I)</summary>
    public static string Generate(int length = 12)
    {
        const string lower = "abcdefghijkmnopqrstuvwxyz", upper = "ABCDEFGHJKLMNPQRSTUVWXYZ", digits = "23456789", symbols = "!@#$%&*?";
        var all = lower + upper + digits + symbols; length = Math.Clamp(length, 10, MaxLength);
        var rng = System.Security.Cryptography.RandomNumberGenerator.Create();
        char Pick(string set) { var b = new byte[4]; rng.GetBytes(b); return set[(int)(BitConverter.ToUInt32(b) % (uint)set.Length)]; }
        var chars = new List<char> { Pick(lower), Pick(upper), Pick(digits), Pick(symbols) };
        while (chars.Count < length) chars.Add(Pick(all));
        for (var i = chars.Count - 1; i > 0; i--) { var b = new byte[4]; rng.GetBytes(b); var j = (int)(BitConverter.ToUInt32(b) % (uint)(i + 1)); (chars[i], chars[j]) = (chars[j], chars[i]); }
        return new string(chars.ToArray());
    }

    // "Admin@123456" → "Admin@" không có ý nghĩa; bỏ chữ số cuối để bắt dạng "Password2025" "Admin123"
    private static string StripTail(string p) => p.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', '!', '@', '#', '$');
}

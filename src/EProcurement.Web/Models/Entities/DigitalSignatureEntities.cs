using System.ComponentModel.DataAnnotations;

namespace EProcurement.Web.Models.Entities;

/// <summary>Chữ ký số CA (CMS / PKCS#7 tách rời) trên nội dung chứng từ, ký bằng chứng thư số của tổ chức / cá nhân ở ngoài hệ thống (USB token, HSM, phần mềm của CA)</summary>
public class CaSignature
{
    public int Id { get; set; }
    public DocType DocumentType { get; set; }
    public int DocumentId { get; set; }
    /// <summary>SHA-256 của nội dung chứng từ tại thời điểm tải chữ ký lên</summary>
    [Required, StringLength(64)] public string ContentHash { get; set; } = string.Empty;
    public byte[] SignatureData { get; set; } = Array.Empty<byte>();
    [StringLength(500)] public string SignerSubject { get; set; } = string.Empty;
    [StringLength(500)] public string? Issuer { get; set; }
    [StringLength(100)] public string? SerialNumber { get; set; }
    [StringLength(64)] public string? Thumbprint { get; set; }
    public DateTime NotBefore { get; set; }
    public DateTime NotAfter { get; set; }
    /// <summary>Thời điểm ký người ký khai trong chữ ký (có thể giả); chỉ tham khảo</summary>
    public DateTime? ClaimedSigningTime { get; set; }
    /// <summary>Chữ ký toán học đúng với nội dung</summary>
    public bool SignatureValid { get; set; }
    /// <summary>Chuỗi chứng thư dẫn tới CA tin cậy đã cấu hình và còn hạn lúc tải lên</summary>
    public bool Trusted { get; set; }
    [StringLength(500)] public string? Problems { get; set; }
    [StringLength(300)] public string? Note { get; set; }
    public int UploadedById { get; set; }
    public AppUser? UploadedBy { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.Now;
}

/// <summary>Chứng thư số gốc / trung gian của CA được tổ chức tin cậy (ví dụ các CA được Bộ TT&TT cấp phép)</summary>
public class TrustedCa
{
    public int Id { get; set; }
    [Required, StringLength(500)] public string Subject { get; set; } = string.Empty;
    [Required, StringLength(64)] public string Thumbprint { get; set; } = string.Empty;
    public byte[] CertificateData { get; set; } = Array.Empty<byte>();
    public DateTime NotAfter { get; set; }
    public bool IsActive { get; set; } = true;
    [StringLength(200)] public string? Note { get; set; }
    public int AddedById { get; set; }
    public AppUser? AddedBy { get; set; }
    public DateTime AddedAt { get; set; } = DateTime.Now;
}

using QRCoder;

namespace EProcurement.Web.Infrastructure;

/// <summary>Mã quét khi nhận hàng: mã QR in trên đơn đặt hàng và mã vạch của mặt hàng</summary>
public static class ReceivingCodes
{
    private const string PoPrefix = "EPROC:PO:";

    /// <summary>Nội dung mã QR in trên đơn đặt hàng</summary>
    public static string ForOrder(string poNumber) => PoPrefix + poNumber;

    /// <summary>Phân loại chuỗi quét được: số đơn hàng (từ mã QR của hệ thống, hoặc gõ tay) hay mã vạch hàng hóa. Trả về chuỗi đã gọt (bỏ khoảng trắng, tiền tố).</summary>
    public static (bool IsOrderCode, string Value) Parse(string? raw)
    {
        var s = (raw ?? "").Trim();
        if (s.StartsWith(PoPrefix, StringComparison.OrdinalIgnoreCase)) return (true, s[PoPrefix.Length..].Trim());
        return (false, s);
    }

    /// <summary>Ảnh SVG của mã QR (in cùng đơn đặt hàng)</summary>
    public static string QrSvg(string text, int pixelsPerModule = 4)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new SvgQRCode(data).GetGraphic(pixelsPerModule, "#000000", "#ffffff", drawQuietZones: true);
    }
}

public record PhotoRef(int Id, string FileName);

/// <summary>Ảnh hàng nhận chụp bằng điện thoại: gắn vào đơn hàng (tệp đính kèm của PO) kèm ghi chú nêu số phiếu nhận</summary>
public static class ReceiptPhotos
{
    public const int MaxPerReceipt = 8;
    public const long MaxBytes = 8L * 1024 * 1024;
    /// <summary>Chỉ cho thêm ảnh trong thời gian ngắn sau khi lập phiếu (ảnh là bằng chứng lúc nhận)</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(48);

    public static string NoteFor(string grnNumber) => "Ảnh nhận hàng " + grnNumber;

    /// <summary>Nhận dạng ảnh theo nội dung (không tin tên tệp hay Content-Type): JPEG hoặc PNG; null nếu không phải</summary>
    public static (string Extension, string ContentType)? Detect(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return (".jpg", "image/jpeg");
        if (b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47 && b[4] == 0x0D && b[5] == 0x0A && b[6] == 0x1A && b[7] == 0x0A) return (".png", "image/png");
        return null;
    }

    /// <summary>Lý do không thêm được ảnh; null nếu được</summary>
    public static string? Problem(DateTime createdAt, DateTime now, int existing, bool isOwner)
    {
        if (!isOwner) return "Chỉ người lập phiếu nhận thêm được ảnh.";
        if (now - createdAt > Window) return "Đã quá 48 giờ kể từ khi lập phiếu nhận, không thêm ảnh được nữa.";
        if (existing >= MaxPerReceipt) return $"Mỗi phiếu nhận tối đa {MaxPerReceipt} ảnh.";
        return null;
    }
}

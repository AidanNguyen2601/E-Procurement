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

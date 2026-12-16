using EProcurement.Web.Infrastructure;

namespace EProcurement.Tests;

/// <summary>Ảnh hàng nhận chụp bằng điện thoại: nhận dạng theo nội dung và các giới hạn</summary>
public class ReceiptPhotoTests
{
    [Fact]
    public void Images_are_recognised_by_content_not_by_name_or_declared_type()
    {
        Assert.Equal((".jpg", "image/jpeg"), ReceiptPhotos.Detect(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10 }));
        Assert.Equal((".png", "image/png"), ReceiptPhotos.Detect(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0 }));
        Assert.Null(ReceiptPhotos.Detect("<html><script>alert(1)</script></html>"u8));
        Assert.Null(ReceiptPhotos.Detect("%PDF-1.4"u8));
        Assert.Null(ReceiptPhotos.Detect("GIF89a"u8));
        Assert.Null(ReceiptPhotos.Detect(new byte[] { 0xFF, 0xD8 }));   // quá ngắn
        Assert.Null(ReceiptPhotos.Detect(ReadOnlySpan<byte>.Empty));
    }

    [Fact]
    public void Only_the_receiver_may_add_photos_within_48_hours_and_up_to_the_limit()
    {
        var now = new DateTime(2026, 12, 16, 12, 0, 0);
        Assert.Null(ReceiptPhotos.Problem(now.AddHours(-47), now, 0, true));
        Assert.Null(ReceiptPhotos.Problem(now.AddHours(-1), now, ReceiptPhotos.MaxPerReceipt - 1, true));
        Assert.NotNull(ReceiptPhotos.Problem(now.AddHours(-1), now, 0, false));
        Assert.NotNull(ReceiptPhotos.Problem(now.AddHours(-49), now, 0, true));
        Assert.NotNull(ReceiptPhotos.Problem(now.AddHours(-1), now, ReceiptPhotos.MaxPerReceipt, true));
        Assert.Equal("Ảnh nhận hàng GRN-7", ReceiptPhotos.NoteFor("GRN-7"));
    }
}

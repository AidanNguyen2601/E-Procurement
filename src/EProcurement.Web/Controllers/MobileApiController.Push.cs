using EProcurement.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EProcurement.Web.Controllers;

public record MobilePushToken(string? Token);

public partial class MobileApiController
{
    /// <summary>Thông số Firebase cho ứng dụng (khóa phía máy khách, không phải khóa máy chủ)</summary>
    [HttpGet("push/config")]
    public IActionResult PushConfig()
    {
        var s = HttpContext.RequestServices.GetRequiredService<IOptions<PushSettings>>().Value;
        return s.Enabled ? Ok(new { enabled = true, s.ProjectId, s.AppId, s.ApiKey, s.SenderId }) : Ok(new { enabled = false });
    }

    /// <summary>Gắn mã thiết bị nhận thông báo vào phiên đăng nhập hiện tại (đăng xuất / thu hồi phiên thì ngừng gửi)</summary>
    [HttpPost("push/token")]
    public async Task<IActionResult> PushToken(MobilePushToken m)
    {
        var token = m.Token?.Trim();
        if (string.IsNullOrEmpty(token) || token.Length > 512) return Fail(400, "Mã thiết bị không hợp lệ.");
        var id = int.Parse(User.FindFirst(MobileAuthHandler.SessionClaim)!.Value);
        // một máy chỉ thuộc phiên đăng nhập mới nhất: người dùng trước không nhận nhầm trên máy đã đổi chủ
        foreach (var other in await _db.MobileSessions.Where(x => x.PushToken == token && x.Id != id).ToListAsync()) other.PushToken = null;
        var session = await _db.MobileSessions.FirstOrDefaultAsync(x => x.Id == id);
        if (session == null) return Fail(401, "Phiên đăng nhập không còn hiệu lực.");
        session.PushToken = token;
        await _db.SaveChangesAsync();
        return Ok(new { });
    }
}

using EProcurement.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace EProcurement.Web.Controllers;

/// <summary>Sổ tay hướng dẫn sử dụng: các quy trình nghiệp vụ theo chương, kèm ảnh minh họa. Mọi người dùng nội bộ xem được.</summary>
public class GuideController : Controller
{
    public IActionResult Index() => View(GuideContent.Chapters);
}

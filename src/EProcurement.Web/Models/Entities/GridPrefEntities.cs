using System.ComponentModel.DataAnnotations;

namespace EProcurement.Web.Models.Entities;

/// <summary>Thiết lập một bảng danh sách của một người dùng: cột ẩn, thứ tự, độ rộng, số dòng / trang (JSON do grid.js ghi). Dùng chung mọi pháp nhân.</summary>
public class UserGridPref
{
    public int Id { get; set; }
    public int UserId { get; set; }
    [Required, StringLength(200)] public string Key { get; set; } = "";
    [Required, StringLength(4000)] public string Json { get; set; } = "{}";
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

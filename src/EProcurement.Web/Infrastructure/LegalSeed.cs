using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>
/// Nạp khung ban đầu cho thư viện văn bản: chỉ các văn bản nền tảng, KHÔNG kèm trích dẫn điều khoản và đều ở trạng thái "chưa đối chiếu nguồn".
/// Bộ phận mua hàng phải đối chiếu với cổng văn bản chính thức (và bổ sung các văn bản sửa đổi, thay thế mới) trước khi dựa vào.
/// </summary>
public static class LegalSeed
{
    public static async Task EnsureAsync(EProcDbContext db)
    {
        if (await db.LegalDocuments.AnyAsync()) return;
        LegalDocument D(string number, string title, LegalDocType type, string issuer, DateTime issued, DateTime? effective, DateTime? expiry, LegalStatus status, string topic, string summary, string note) =>
            new() { Number = number, Title = title, Type = type, Issuer = issuer, IssueDate = issued, EffectiveDate = effective, ExpiryDate = expiry, Status = status, Topic = topic, Summary = summary, Note = note };
        var law = D("22/2023/QH15", "Luật Đấu thầu", LegalDocType.Law, "Quốc hội", new DateTime(2023, 6, 23), new DateTime(2024, 1, 1), null, LegalStatus.InForce, "Khung pháp lý chung",
            "Luật cơ bản về lựa chọn nhà thầu, nhà đầu tư. Hệ thống dùng Điều 45 làm mặc định cho thời gian tối thiểu trong lựa chọn nhà thầu (Thiết lập → Mốc thời gian theo luật).",
            "Kiểm tra các luật sửa đổi, bổ sung có hiệu lực sau ngày ban hành trước khi áp dụng.");
        var decree = D("24/2024/NĐ-CP", "Nghị định quy định chi tiết một số điều và biện pháp thi hành Luật Đấu thầu về lựa chọn nhà thầu", LegalDocType.Decree, "Chính phủ", new DateTime(2024, 2, 27), null, null, LegalStatus.InForce, "Lựa chọn nhà thầu",
            "Hướng dẫn chi tiết lựa chọn nhà thầu: hình thức, hồ sơ, đánh giá, hợp đồng.", "Đã có văn bản sửa đổi, thay thế sau này không? Kiểm tra và cập nhật tình trạng, ngày có hiệu lực.");
        var old = D("43/2013/QH13", "Luật Đấu thầu (cũ)", LegalDocType.Law, "Quốc hội", new DateTime(2013, 11, 26), null, new DateTime(2023, 12, 31), LegalStatus.Expired, "Khung pháp lý chung",
            "Luật Đấu thầu trước đây, thay thế bởi Luật Đấu thầu 22/2023/QH15. Giữ để tra cứu hồ sơ phát sinh trước ngày chuyển tiếp.", "Chỉ dùng cho hồ sơ thuộc thời kỳ cũ.");
        db.LegalDocuments.AddRange(law, decree, old);
        await db.SaveChangesAsync();
        db.LegalRelations.Add(new LegalRelation { FromId = law.Id, ToId = old.Id, Kind = LegalRelationKind.Replaces });
        db.LegalRelations.Add(new LegalRelation { FromId = decree.Id, ToId = law.Id, Kind = LegalRelationKind.Guides });
        await db.SaveChangesAsync();
    }
}

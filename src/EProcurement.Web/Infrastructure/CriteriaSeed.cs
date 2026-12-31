using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>Bộ tiêu chí mẫu cho thư viện còn trống (gọi lại an toàn)</summary>
public static class CriteriaSeed
{
    public static async Task EnsureAsync(EProcDbContext db)
    {
        if (await db.CriteriaSets.AnyAsync(s => s.Name != GreenSetName)) { await EnsureGreenAsync(db); await EnsureFieldSetsAsync(db); return; }
        var owner = await db.Users.Where(u => u.Role == AppRoles.Admin || u.Role == AppRoles.Buyer).OrderBy(u => u.Role == AppRoles.Buyer ? 0 : 1).Select(u => (int?)u.Id).FirstOrDefaultAsync();
        if (owner == null) return;
        CriteriaSet S(string name, CriteriaKind kind, string desc, params (string Name, string Req, bool Mand, int Score, VendorDocumentType? Doc)[] items)
        {
            var s = new CriteriaSet { Name = name, Kind = kind, Description = desc, CreatedById = owner.Value };
            var i = 0;
            foreach (var it in items) s.Items.Add(new CriteriaItem { Name = it.Name, Requirement = it.Req, IsMandatory = it.Mand, MaxScore = it.Mand ? 0 : it.Score, DocumentType = it.Doc, SortOrder = ++i });
            return s;
        }
        db.CriteriaSets.AddRange(
            S("Sơ tuyển NCC hàng hóa – mẫu chung", CriteriaKind.Prequalification, "Tư cách pháp lý, năng lực tài chính, kinh nghiệm, chất lượng",
                ("Tư cách pháp lý", "Có giấy chứng nhận đăng ký doanh nghiệp còn hiệu lực, ngành nghề phù hợp", true, 0, VendorDocumentType.BusinessLicense),
                ("Không trong danh sách cấm / nợ thuế", "Không đang bị cấm tham gia, không nợ đọng thuế", true, 0, null),
                ("Năng lực tài chính", "Doanh thu bình quân 3 năm gần nhất ≥ 1,5 lần giá trị dự kiến mua hằng năm", false, 30, VendorDocumentType.Financial),
                ("Kinh nghiệm", "Đã thực hiện ≥ 2 hợp đồng tương tự trong 3 năm gần nhất", false, 30, VendorDocumentType.Experience),
                ("Hệ thống quản lý chất lượng", "Có chứng chỉ ISO 9001 hoặc tương đương", false, 20, VendorDocumentType.Quality),
                ("Dịch vụ sau bán hàng", "Có trung tâm bảo hành / đội hỗ trợ tại khu vực, cam kết thời gian phản hồi", false, 20, null)),
            S("Năng lực, kinh nghiệm – gói mua sắm hàng hóa", CriteriaKind.TenderQualification, "Đánh giá đạt / không đạt bước 2 của HSDT",
                ("Hợp đồng tương tự", "Đã hoàn thành ≥ 2 hợp đồng cung cấp hàng hóa tương tự, mỗi hợp đồng ≥ 70% giá gói thầu, trong 3 năm gần nhất", true, 0, null),
                ("Doanh thu", "Doanh thu bình quân 3 năm ≥ 1,5 lần giá gói thầu", true, 0, VendorDocumentType.Financial),
                ("Tình hình tài chính", "Không lỗ trong 2 năm gần nhất; giá trị tài sản ròng dương", true, 0, VendorDocumentType.Financial),
                ("Ủy quyền nhà sản xuất", "Có giấy ủy quyền bán hàng / cam kết hỗ trợ kỹ thuật của hãng sản xuất (với thiết bị chính)", true, 0, VendorDocumentType.Authorization)),
            S("Kỹ thuật – thiết bị CNTT", CriteriaKind.TenderTechnical, "Chấm điểm kỹ thuật thang 100",
                ("Đáp ứng thông số kỹ thuật", "Đáp ứng toàn bộ thông số yêu cầu; vượt yêu cầu được cộng điểm", false, 40, null),
                ("Xuất xứ, chất lượng", "Hàng mới 100%, có CO/CQ, xuất xứ rõ ràng", false, 15, null),
                ("Bảo hành, bảo trì", "Thời gian bảo hành ≥ 24 tháng, phản hồi sự cố trong 4 giờ", false, 20, null),
                ("Tiến độ giao hàng", "Giao hàng, lắp đặt trong thời hạn yêu cầu; có kế hoạch triển khai chi tiết", false, 15, null),
                ("Đào tạo, chuyển giao", "Đào tạo vận hành cho người dùng, tài liệu hướng dẫn tiếng Việt", false, 10, null)),
            S("Đánh giá báo giá – chào hàng cạnh tranh", CriteriaKind.Quotation, "Kiểm tra tính hợp lệ của báo giá",
                ("Hiệu lực báo giá", "Báo giá còn hiệu lực ≥ 30 ngày", true, 0, null),
                ("Đáp ứng yêu cầu kỹ thuật", "Hàng hóa chào đáp ứng mô tả, số lượng yêu cầu", true, 0, null),
                ("Điều kiện thương mại", "Điều kiện giao hàng, thanh toán, bảo hành phù hợp yêu cầu", true, 0, null)));
        await db.SaveChangesAsync();
        await EnsureGreenAsync(db);
        await EnsureFieldSetsAsync(db);
    }

    public const string GreenSetName = "Mua sắm xanh – ESG (tiêu chí kỹ thuật bổ sung)";

    /// <summary>Bộ tiêu chí mua sắm xanh / ESG mẫu – thêm một lần nếu thư viện chưa có</summary>
    public static async Task EnsureGreenAsync(EProcDbContext db)
    {
        if (await db.CriteriaSets.AnyAsync(s => s.Name == GreenSetName)) return;
        var owner = await db.Users.Where(u => u.Role == AppRoles.Admin || u.Role == AppRoles.Buyer).OrderBy(u => u.Role == AppRoles.Buyer ? 0 : 1).Select(u => (int?)u.Id).FirstOrDefaultAsync();
        if (owner == null) return;
        var s = new CriteriaSet { Name = GreenSetName, Kind = CriteriaKind.TenderTechnical, CreatedById = owner.Value,
            Description = "Chèn vào phần chấm điểm kỹ thuật: môi trường – an toàn lao động – trách nhiệm xã hội – quản trị. Điều chỉnh điểm theo tính chất gói." };
        var i = 0;
        foreach (var (n, req, score, doc) in new (string, string, int, VendorDocumentType?)[]
        {
            ("Hệ thống quản lý môi trường", "Nhà thầu có chứng nhận ISO 14001 hoặc tương đương còn hiệu lực", 5, VendorDocumentType.Environmental),
            ("Sản phẩm tiết kiệm năng lượng / nhãn sinh thái", "Hàng hóa chính có nhãn năng lượng, nhãn sinh thái hoặc tiêu chuẩn tiết kiệm năng lượng tương đương", 5, VendorDocumentType.Environmental),
            ("Vật liệu tái chế, giảm phát thải", "Tỷ lệ vật liệu tái chế / phát thải thấp; phương án giảm khí thải, bụi, tiếng ồn khi thi công, vận chuyển", 4, null),
            ("Thu hồi bao bì, xử lý chất thải", "Cam kết thu hồi bao bì, thiết bị thải bỏ; xử lý chất thải theo quy định về bảo vệ môi trường", 3, null),
            ("An toàn, vệ sinh lao động", "Có chứng nhận ISO 45001 hoặc kế hoạch an toàn lao động chi tiết; không có tai nạn lao động nghiêm trọng 3 năm gần nhất", 4, VendorDocumentType.SocialResponsibility),
            ("Tuân thủ lao động & trách nhiệm xã hội", "Cam kết không sử dụng lao động trẻ em / cưỡng bức, đóng bảo hiểm đầy đủ; ưu tiên lao động địa phương", 2, VendorDocumentType.SocialResponsibility),
            ("Quản trị & liêm chính", "Cam kết chống tham nhũng, không xung đột lợi ích; minh bạch nguồn gốc hàng hóa", 2, null),
        })
            s.Items.Add(new CriteriaItem { Name = n, Requirement = req, MaxScore = score, DocumentType = doc, IsSustainability = true, SortOrder = ++i });
        db.CriteriaSets.Add(s);
        await db.SaveChangesAsync();
    }
    public const string FieldSeedMarker = "seed.criteria.fields";

    /// <summary>
    /// Bộ tiêu chí mẫu theo lĩnh vực (kỹ thuật / năng lực / tài chính) – nạp một lần (đánh dấu trong AppSettings), người dùng xóa / sửa thì không nạp lại.
    /// Nội dung là mẫu tham khảo: người lập HSMT rà soát theo quy định hiện hành và tính chất gói.
    /// </summary>
    public static async Task EnsureFieldSetsAsync(EProcDbContext db)
    {
        if (await db.AppSettings.AnyAsync(s => s.Key == FieldSeedMarker)) return;
        var owner = await db.Users.Where(u => u.Role == AppRoles.Admin || u.Role == AppRoles.Buyer).OrderBy(u => u.Role == AppRoles.Buyer ? 0 : 1).Select(u => (int?)u.Id).FirstOrDefaultAsync();
        if (owner == null) return;
        const string Goods = "Hàng hóa", Works = "Xây lắp", Consult = "Dịch vụ tư vấn", NonConsult = "Dịch vụ phi tư vấn", Mixed = "Hỗn hợp";
        const string Note = " Mẫu tham khảo – rà soát theo quy định hiện hành và tính chất gói.";
        var names = await db.CriteriaSets.Select(s => s.Name).ToListAsync();
        void S(string name, CriteriaKind kind, string desc, string[] fields, params (string Name, string Req, bool Mand, int Score)[] items)
        {
            if (names.Contains(name)) return;
            var s = new CriteriaSet { Name = name, Kind = kind, Description = desc + Note, CreatedById = owner.Value };
            foreach (var f in fields) s.Fields.Add(new CriteriaSetField { Field = f });
            var i = 0;
            foreach (var it in items) s.Items.Add(new CriteriaItem { Name = it.Name, Requirement = it.Req, IsMandatory = it.Mand, MaxScore = it.Mand ? 0 : it.Score, SortOrder = ++i });
            db.CriteriaSets.Add(s);
        }
        S("Kỹ thuật – Xây lắp", CriteriaKind.TenderTechnical, "Chấm điểm kỹ thuật thang 100 cho gói xây lắp.", new[] { Works, Mixed },
            ("Giải pháp kỹ thuật, biện pháp thi công", "Biện pháp tổ chức thi công tổng thể và chi tiết các hạng mục chính, phù hợp hồ sơ thiết kế và điều kiện công trường", false, 25),
            ("Tiến độ thi công", "Đáp ứng thời gian thực hiện hợp đồng; có biểu đồ tiến độ, bố trí nhân lực và thiết bị hợp lý", false, 15),
            ("Nhân sự chủ chốt", "Chỉ huy trưởng, cán bộ kỹ thuật có chứng chỉ hành nghề phù hợp, kinh nghiệm công trình tương tự", false, 15),
            ("Máy móc, thiết bị thi công", "Thiết bị chủ yếu (sở hữu hoặc thuê) có giấy tờ chứng minh, đáp ứng số lượng và công suất yêu cầu", false, 15),
            ("Vật liệu và quản lý chất lượng", "Nguồn gốc vật liệu chính; quy trình kiểm tra, thí nghiệm, nghiệm thu", false, 10),
            ("An toàn lao động, phòng cháy chữa cháy, vệ sinh môi trường", "Biện pháp bảo đảm an toàn, phòng cháy chữa cháy, giảm bụi, tiếng ồn, xử lý chất thải", false, 10),
            ("Bảo hành công trình", "Thời gian bảo hành, cam kết thời gian khắc phục hư hỏng", false, 10));
        S("Năng lực, kinh nghiệm – Xây lắp", CriteriaKind.TenderQualification, "Đánh giá đạt / không đạt năng lực, kinh nghiệm cho gói xây lắp.", new[] { Works, Mixed },
            ("Hợp đồng tương tự", "Đã hoàn thành công trình tương tự về loại, cấp và quy mô trong 5 năm gần nhất (số lượng, giá trị theo HSMT)", true, 0),
            ("Doanh thu bình quân", "Doanh thu bình quân hằng năm từ hoạt động xây dựng trong 3 năm gần nhất đạt mức yêu cầu tính theo giá gói thầu", true, 0),
            ("Tình hình tài chính", "Giá trị tài sản ròng năm gần nhất dương", true, 0),
            ("Nguồn lực tài chính cho gói thầu", "Tài sản có khả năng thanh khoản hoặc cam kết tín dụng đáp ứng yêu cầu nguồn lực tài chính của gói", true, 0),
            ("Nhân sự chủ chốt", "Đủ số lượng, chứng chỉ hành nghề và số năm kinh nghiệm theo bảng yêu cầu", true, 0),
            ("Thiết bị thi công chủ yếu", "Đủ chủng loại, số lượng thiết bị chủ yếu theo bảng yêu cầu", true, 0));
        S("Kỹ thuật – Hàng hóa", CriteriaKind.TenderTechnical, "Chấm điểm kỹ thuật thang 100 cho gói mua sắm hàng hóa.", new[] { Goods },
            ("Đặc tính, thông số kỹ thuật", "Đáp ứng toàn bộ thông số yêu cầu; vượt yêu cầu được cộng điểm", false, 40),
            ("Xuất xứ, chất lượng, chứng nhận", "Hàng mới 100%, có chứng nhận xuất xứ, chất lượng (CO/CQ) và tiêu chuẩn áp dụng", false, 15),
            ("Tiến độ giao hàng, lắp đặt", "Giao hàng, lắp đặt trong thời hạn yêu cầu; kế hoạch triển khai chi tiết", false, 15),
            ("Bảo hành, bảo trì, hỗ trợ kỹ thuật", "Thời gian bảo hành, thời gian phản hồi sự cố, mạng lưới hỗ trợ", false, 20),
            ("Đào tạo, chuyển giao", "Đào tạo vận hành, tài liệu hướng dẫn tiếng Việt", false, 10));
        S("Kỹ thuật – Dịch vụ tư vấn", CriteriaKind.TenderTechnical, "Chấm điểm kỹ thuật thang 100 cho gói dịch vụ tư vấn.", new[] { Consult },
            ("Kinh nghiệm và năng lực của nhà thầu", "Hợp đồng tư vấn tương tự đã thực hiện; năng lực tổ chức", false, 15),
            ("Giải pháp và phương pháp luận", "Hiểu rõ mục tiêu, phạm vi; cách tiếp cận, phương pháp, kế hoạch công tác và sản phẩm", false, 35),
            ("Nhân sự chủ chốt thực hiện", "Trình độ, kinh nghiệm, chứng chỉ của chủ nhiệm và chuyên gia chính", false, 50));
        S("Năng lực, kinh nghiệm – Dịch vụ tư vấn", CriteriaKind.TenderQualification, "Đánh giá đạt / không đạt năng lực cho gói tư vấn.", new[] { Consult },
            ("Hợp đồng tư vấn tương tự", "Đã thực hiện hợp đồng tư vấn tương tự về tính chất, quy mô (số lượng theo HSMT)", true, 0),
            ("Chứng chỉ năng lực hoạt động", "Có chứng chỉ năng lực / điều kiện kinh doanh phù hợp khi pháp luật yêu cầu", true, 0));
        S("Kỹ thuật – Dịch vụ phi tư vấn", CriteriaKind.TenderTechnical, "Chấm điểm kỹ thuật thang 100 cho gói dịch vụ phi tư vấn (vệ sinh, bảo vệ, vận chuyển, bảo trì…).", new[] { NonConsult },
            ("Phương án tổ chức thực hiện", "Phương án bố trí, ca kíp, quy trình thực hiện dịch vụ phù hợp phạm vi", false, 30),
            ("Nhân sự thực hiện", "Số lượng, trình độ, chứng chỉ nghề của nhân sự trực tiếp", false, 25),
            ("Thiết bị, phương tiện, vật tư", "Thiết bị, phương tiện, vật tư dùng cho dịch vụ đáp ứng yêu cầu", false, 20),
            ("Chỉ tiêu chất lượng dịch vụ", "Cam kết chỉ tiêu chất lượng (SLA), cách kiểm soát và xử lý vi phạm", false, 15),
            ("Kinh nghiệm hợp đồng tương tự", "Hợp đồng dịch vụ tương tự đã thực hiện", false, 10));
        S("Tài chính – giá đánh giá thấp nhất", CriteriaKind.TenderFinancial, "Các bước xác định giá đánh giá và xếp hạng khi đánh giá theo giá đánh giá thấp nhất.", new[] { Goods, Works, NonConsult, Mixed },
            ("Giá dự thầu", "Giá ghi trong đơn dự thầu, kể cả thư giảm giá (nếu có)", false, 0),
            ("Sửa lỗi số học", "Sửa lỗi số học theo nguyên tắc quy định trong HSMT", false, 0),
            ("Hiệu chỉnh sai lệch", "Bổ sung phần chào thiếu, trừ phần chào thừa theo nguyên tắc của HSMT", false, 0),
            ("Giảm giá", "Trừ giá trị giảm giá (nếu có) sau khi sửa lỗi, hiệu chỉnh sai lệch", false, 0),
            ("Chi phí quy đổi", "Cộng chi phí vận hành, bảo trì, tiêu hao năng lượng… quy về cùng mặt bằng (nếu HSMT quy định)", false, 0),
            ("Ưu đãi", "Áp dụng ưu đãi cho nhà thầu thuộc đối tượng ưu đãi theo quy định hiện hành", false, 0),
            ("Xếp hạng", "Nhà thầu có giá đánh giá thấp nhất xếp thứ nhất", false, 0));
        S("Tài chính – kết hợp kỹ thuật và giá", CriteriaKind.TenderFinancial, "Cách tính điểm giá và điểm tổng hợp khi đánh giá kết hợp kỹ thuật và giá.", new[] { Consult },
            ("Giá dùng để tính điểm", "Giá dự thầu sau sửa lỗi, hiệu chỉnh sai lệch, trừ giá trị giảm giá", false, 0),
            ("Điểm giá", "Điểm giá = (giá thấp nhất / giá đang xét) × thang điểm giá", false, 0),
            ("Điểm tổng hợp", "Điểm tổng hợp = điểm kỹ thuật × tỷ trọng kỹ thuật + điểm giá × tỷ trọng giá (theo HSMT)", false, 0),
            ("Xếp hạng", "Chỉ xét HSDT đạt điểm kỹ thuật tối thiểu; điểm tổng hợp cao nhất xếp thứ nhất", false, 0));
        // bộ mẫu cũ dành cho hàng hóa: gắn lĩnh vực Hàng hóa nếu chưa gắn
        var goodsQual = await db.CriteriaSets.Include(s => s.Fields).Where(s => s.Name == "Năng lực, kinh nghiệm – gói mua sắm hàng hóa").OrderBy(s => s.Id).FirstOrDefaultAsync();
        if (goodsQual != null && goodsQual.Fields.Count == 0) goodsQual.Fields.Add(new CriteriaSetField { Field = Goods });
        db.AppSettings.Add(new AppSetting { Key = FieldSeedMarker, Value = "true", UpdatedAt = DateTime.Now });
        await db.SaveChangesAsync();
    }
}

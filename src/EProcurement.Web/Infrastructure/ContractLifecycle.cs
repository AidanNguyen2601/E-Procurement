using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

public record ClauseIssues(List<ClauseTemplate> MissingMandatory, List<ContractClause> Deviations, List<ContractClause> HighRiskDeviations);
public record KpiSummary(int Periods, int Failed, decimal Penalty, bool? LastMet);
public record RenewalState(int DaysLeft, DateTime NoticeDate, bool NeedsDecision, string Level);

/// <summary>Quản lý hợp đồng sau ký: điều khoản chuẩn, nghĩa vụ, chỉ tiêu dịch vụ (KPI / SLA), gia hạn</summary>
public static class ContractLifecycle
{
    // ------------------------------------------------------------------ điều khoản
    /// <summary>Chuẩn hóa để so sánh nội dung điều khoản (bỏ khác biệt khoảng trắng / xuống dòng)</summary>
    public static string Norm(string? s) => string.Join(' ', (s ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static bool Differs(string text, ClauseTemplate t) => Norm(text) != Norm(t.Text);

    /// <summary>Điều khoản bắt buộc còn thiếu và các điều khoản bị sửa khác bản chuẩn (cần pháp chế xem xét, nhất là điều khoản rủi ro cao)</summary>
    public static ClauseIssues Check(IEnumerable<ContractClause> clauses, IEnumerable<ClauseTemplate> library)
    {
        var cl = clauses.ToList(); var lib = library.Where(t => t.IsActive).ToList();
        var have = cl.Where(c => c.TemplateId.HasValue).Select(c => c.TemplateId!.Value).ToHashSet();
        var missing = lib.Where(t => t.IsMandatory && !have.Contains(t.Id)).ToList();
        var dev = cl.Where(c => c.Deviates).ToList();
        var high = dev.Where(c => lib.FirstOrDefault(t => t.Id == c.TemplateId)?.Risk == ClauseRisk.High).ToList();
        return new(missing, dev, high);
    }

    // ------------------------------------------------------------------ KPI / SLA
    public static bool Met(ContractKpi k, decimal value) => k.HigherIsBetter ? value >= k.Target : value <= k.Target;

    /// <summary>Tổng hợp các kỳ đo: số kỳ, số kỳ không đạt, phạt đề xuất = giá trị hợp đồng × % phạt × số kỳ không đạt</summary>
    public static KpiSummary Summary(ContractKpi k, decimal contractValue)
    {
        var rs = k.Readings.OrderBy(r => r.Period, StringComparer.Ordinal).ThenBy(r => r.Id).ToList();
        var failed = rs.Count(r => !Met(k, r.Value));
        return new(rs.Count, failed, Math.Round(contractValue * k.PenaltyPercent / 100m * failed, 0), rs.Count == 0 ? null : Met(k, rs[^1].Value));
    }

    public static decimal SuggestedPenalty(IEnumerable<ContractKpi> kpis, decimal contractValue) => kpis.Sum(k => Summary(k, contractValue).Penalty);

    // ------------------------------------------------------------------ nghĩa vụ
    public static string ObligationState(ContractObligation o, DateTime today, int soonDays = 7) =>
        o.Status != ObligationStatus.Open ? o.Status == ObligationStatus.Done ? "Đã hoàn thành" : "Miễn / hủy"
        : o.DueDate.Date < today ? "Quá hạn" : o.DueDate.Date <= today.AddDays(soonDays) ? "Sắp đến hạn" : "Đang chờ";

    /// <summary>Hoàn thành một nghĩa vụ; nghĩa vụ lặp lại tạo ngay kỳ kế tiếp (tính từ hạn cũ để không trôi lịch)</summary>
    public static ContractObligation? Complete(ContractObligation o, DateTime now, string? note)
    {
        o.Status = ObligationStatus.Done; o.CompletedAt = now; if (!string.IsNullOrWhiteSpace(note)) o.Note = note.Trim();
        if (o.RepeatMonths <= 0) return null;
        var next = o.DueDate.AddMonths(o.RepeatMonths);
        while (next.Date <= now.Date) next = next.AddMonths(o.RepeatMonths);   // bỏ qua các kỳ đã trôi qua
        return new ContractObligation { ContractId = o.ContractId, Title = o.Title, Party = o.Party, DueDate = next, RepeatMonths = o.RepeatMonths, OwnerUserId = o.OwnerUserId };
    }

    // ------------------------------------------------------------------ gia hạn
    public static RenewalState Renewal(Contract c, DateTime today)
    {
        var days = (c.EndDate.Date - today).Days;
        var notice = c.EndDate.Date.AddDays(-c.RenewalNoticeDays);
        var open = c.Status == ContractStatus.Active && c.RenewalDecision == RenewalDecision.None;
        var needs = open && today >= notice;
        return new(days, notice, needs, days < 0 ? "Đã hết hạn" : needs ? (days <= 30 ? "Khẩn" : "Cần quyết định") : c.RenewalDecision != RenewalDecision.None ? "Đã quyết định" : "Chưa đến hạn báo");
    }
}

/// <summary>Thư viện điều khoản chuẩn mẫu (nạp một lần nếu thư viện còn trống) – pháp chế điều chỉnh theo thực tế của tổ chức</summary>
public static class ClauseSeed
{
    public static async Task EnsureAsync(EProcDbContext db)
    {
        if (await db.ClauseTemplates.AnyAsync()) return;
        ClauseTemplate T(string code, string title, string cat, ClauseRisk risk, bool mandatory, string text) => new() { Code = code, Title = title, Category = cat, Risk = risk, IsMandatory = mandatory, Text = text };
        db.ClauseTemplates.AddRange(
            T("PHAM-VI", "Phạm vi công việc và tài liệu hợp đồng", "Chung", ClauseRisk.Medium, true,
                "Nhà cung cấp thực hiện đúng phạm vi, khối lượng, chất lượng nêu trong hợp đồng và các phụ lục. Thứ tự ưu tiên khi có mâu thuẫn: hợp đồng, phụ lục, hồ sơ mời thầu / yêu cầu báo giá, hồ sơ dự thầu / báo giá."),
            T("GIA-TT", "Giá hợp đồng và thanh toán", "Tài chính", ClauseRisk.High, true,
                "Giá hợp đồng đã bao gồm mọi chi phí và thuế theo quy định. Thanh toán bằng chuyển khoản trong thời hạn nêu trong hợp đồng kể từ khi bên mua nhận đủ hồ sơ thanh toán hợp lệ. Bên mua được khấu trừ các khoản phạt, bồi thường và tạm ứng chưa thu hồi trước khi thanh toán."),
            T("BAO-DAM", "Bảo đảm thực hiện hợp đồng", "Tài chính", ClauseRisk.High, true,
                "Nhà cung cấp nộp bảo đảm thực hiện hợp đồng theo mức và thời hạn quy định, có hiệu lực đến khi hoàn thành nghĩa vụ. Bên mua có quyền nhận tiền bảo đảm khi nhà cung cấp vi phạm nghĩa vụ mà không khắc phục trong thời hạn yêu cầu."),
            T("BAO-HANH", "Bảo hành và giữ lại bảo hành", "Chất lượng", ClauseRisk.High, false,
                "Thời hạn bảo hành tính từ ngày nghiệm thu bàn giao. Bên mua giữ lại một tỷ lệ giá trị thanh toán để bảo đảm bảo hành, hoàn trả khi hết thời hạn bảo hành hoặc khi nhà cung cấp nộp bảo lãnh bảo hành tương ứng."),
            T("TIEN-DO", "Tiến độ, giao nhận và nghiệm thu", "Chung", ClauseRisk.Medium, true,
                "Nhà cung cấp giao hàng / hoàn thành công việc đúng tiến độ. Việc nghiệm thu thực hiện theo từng đợt bằng biên bản có xác nhận của hai bên; khối lượng nghiệm thu là căn cứ thanh toán."),
            T("PHAT", "Phạt vi phạm và bồi thường", "Pháp lý", ClauseRisk.High, true,
                "Giao hàng chậm bị phạt theo tỷ lệ phần trăm giá trị phần chậm cho mỗi ngày chậm, tối đa theo mức quy định. Mức phạt và bồi thường tuân thủ quy định pháp luật hiện hành về hợp đồng."),
            T("BAT-KHA-KHANG", "Bất khả kháng", "Pháp lý", ClauseRisk.Medium, false,
                "Bên bị ảnh hưởng thông báo bằng văn bản trong thời hạn quy định, nêu bằng chứng và biện pháp khắc phục. Hai bên thương lượng điều chỉnh tiến độ, không bên nào chịu phạt đối với phần chậm trễ do sự kiện bất khả kháng."),
            T("CHAM-DUT", "Chấm dứt hợp đồng", "Pháp lý", ClauseRisk.High, true,
                "Mỗi bên có quyền chấm dứt hợp đồng khi bên kia vi phạm nghiêm trọng mà không khắc phục trong thời hạn thông báo. Khi chấm dứt, hai bên quyết toán phần đã thực hiện và hoàn trả tạm ứng chưa thu hồi."),
            T("TRANH-CHAP", "Giải quyết tranh chấp", "Pháp lý", ClauseRisk.Medium, true,
                "Tranh chấp được giải quyết bằng thương lượng; nếu không thành, đưa ra Tòa án / Trọng tài có thẩm quyền theo thỏa thuận."),
            T("BAO-MAT", "Bảo mật thông tin", "Chung", ClauseRisk.Medium, false,
                "Nhà cung cấp bảo mật thông tin kinh doanh và dữ liệu của bên mua, chỉ dùng cho mục đích thực hiện hợp đồng, nghĩa vụ này còn hiệu lực sau khi hợp đồng kết thúc."),
            T("LIEM-CHINH", "Chống tham nhũng và xung đột lợi ích", "Tuân thủ", ClauseRisk.High, true,
                "Nhà cung cấp cam kết không đưa hoặc nhận bất kỳ lợi ích không chính đáng nào liên quan đến hợp đồng, không có xung đột lợi ích với người tham gia lập, đánh giá hồ sơ và ký hợp đồng. Vi phạm là căn cứ chấm dứt hợp đồng."),
            T("THAU-PHU", "Chuyển nhượng và thầu phụ", "Pháp lý", ClauseRisk.Medium, false,
                "Nhà cung cấp không được chuyển nhượng hợp đồng. Chỉ được giao thầu phụ phần việc đã kê khai trong hồ sơ dự thầu và chịu trách nhiệm toàn bộ về nhà thầu phụ."),
            T("MOI-TRUONG", "Môi trường, an toàn lao động và trách nhiệm xã hội", "Tuân thủ", ClauseRisk.Medium, false,
                "Nhà cung cấp tuân thủ quy định về bảo vệ môi trường, an toàn vệ sinh lao động và pháp luật lao động; không sử dụng lao động trẻ em hoặc lao động cưỡng bức."));
        await db.SaveChangesAsync();
    }
}

using System.Text;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

public record KraljicInput(string Category, decimal Spend, int Vendors, decimal TopVendorShare, decimal AvgVendorRisk);
public record KraljicResult(string Category, decimal Spend, decimal SharePct, string AbcClass, decimal Impact, decimal Risk, int Vendors, decimal TopVendorShare, decimal AvgVendorRisk,
    KraljicQuadrant Auto, KraljicQuadrant Final, bool Overridden, string? OverrideNote, string Strategy);

/// <summary>Ma trận Kraljic: tác động lợi nhuận (chi tiêu) × rủi ro nguồn cung (số NCC, tập trung, điểm rủi ro NCC)</summary>
public static class KraljicRules
{
    public const decimal RiskThreshold = 50;
    /// <summary>Nhóm hàng chiếm từ ngần này % tổng chi tiêu trở lên luôn coi là tác động cao, dù không nằm trong nhóm A của Pareto</summary>
    public const decimal ImpactShareThreshold = 10;

    /// <summary>Điểm rủi ro nguồn cung 0–100: khan hiếm NCC 40%, phụ thuộc NCC lớn nhất 35%, điểm rủi ro trung bình của NCC 25% (thiếu điểm thì chia lại trọng số)</summary>
    public static decimal RiskScore(int vendors, decimal topShare, decimal avgVendorRisk)
    {
        decimal scarcity = vendors <= 1 ? 100 : vendors == 2 ? 70 : vendors == 3 ? 40 : vendors == 4 ? 20 : 0;
        decimal conc = Math.Clamp(topShare, 0, 100);
        if (avgVendorRisk < 0) return Math.Round((scarcity * 40 + conc * 35) / 75m, 1);
        return Math.Round((scarcity * 40 + conc * 35 + Math.Clamp(avgVendorRisk, 0, 100) * 25) / 100m, 1);
    }

    public static bool HighImpact(string abcClass, decimal sharePct) => abcClass == "A" || sharePct >= ImpactShareThreshold;

    public static KraljicQuadrant Classify(bool highImpact, bool highRisk) =>
        highImpact ? (highRisk ? KraljicQuadrant.Strategic : KraljicQuadrant.Leverage) : (highRisk ? KraljicQuadrant.Bottleneck : KraljicQuadrant.NonCritical);

    public static string Strategy(KraljicQuadrant q) => q switch
    {
        KraljicQuadrant.Strategic => "Quan hệ đối tác dài hạn, hợp đồng khung nhiều năm, phát triển thêm nguồn thay thế, họp rà soát định kỳ với NCC chủ chốt.",
        KraljicQuadrant.Leverage => "Tận dụng sức mua: gộp nhu cầu, đấu thầu cạnh tranh, đàm phán giá và điều khoản, chuyển NCC khi có giá tốt hơn.",
        KraljicQuadrant.Bottleneck => "Đảm bảo nguồn cung: tìm NCC thay thế, tồn kho an toàn, hợp đồng dài hạn giữ giá, chuẩn hóa để dễ thay thế.",
        _ => "Giảm công sức xử lý: danh mục / catalog, mua theo hợp đồng khung, tự động hóa đặt hàng, gom đơn nhỏ."
    };

    public static List<KraljicResult> Analyze(IEnumerable<KraljicInput> inputs, IReadOnlyDictionary<string, KraljicOverride>? overrides = null)
    {
        var list = inputs.Where(i => i.Spend > 0).OrderByDescending(i => i.Spend).ToList();
        var total = list.Sum(i => i.Spend); var max = list.Count == 0 ? 0 : list.Max(i => i.Spend);
        decimal cum = 0; var res = new List<KraljicResult>();
        foreach (var i in list)
        {
            var share = total == 0 ? 0 : Math.Round(i.Spend * 100 / total, 1);
            var cls = cum * 100 / total < 80 ? "A" : cum * 100 / total < 95 ? "B" : "C"; // lớp theo lũy kế TRƯỚC nhóm này, như ABC của phân tích chi tiêu
            cum += i.Spend;
            var risk = RiskScore(i.Vendors, i.TopVendorShare, i.AvgVendorRisk);
            var auto = Classify(HighImpact(cls, share), risk >= RiskThreshold);
            var ov = overrides != null && overrides.TryGetValue(i.Category, out var o) ? o : null;
            var fin = ov?.Quadrant ?? auto;
            res.Add(new KraljicResult(i.Category, i.Spend, share, cls, max == 0 ? 0 : Math.Round(i.Spend * 100 / max, 1), risk, i.Vendors, i.TopVendorShare, i.AvgVendorRisk, auto, fin, ov != null, ov?.Note, Strategy(fin)));
        }
        return res;
    }

    public static string? ValidateOverride(string? note) => string.IsNullOrWhiteSpace(note) ? "Nhập lý do điều chỉnh phân loại." : note.Length > 500 ? "Lý do quá dài (tối đa 500 ký tự)." : null;
}

public class KraljicService
{
    private readonly EProcDbContext _db;
    public KraljicService(EProcDbContext db) { _db = db; }

    public async Task<List<KraljicResult>> AnalyzeAsync(DateTime from, DateTime to)
    {
        var rows = await SpendAnalytics.LoadAsync(_db, from, to);
        var snaps = await _db.VendorRiskSnapshots.AsNoTracking().OrderByDescending(s => s.ComputedAt).Select(s => new { s.VendorId, s.Score }).ToListAsync();
        var risk = snaps.GroupBy(s => s.VendorId).ToDictionary(g => g.Key, g => g.First().Score);
        var ov = await _db.KraljicOverrides.AsNoTracking().ToDictionaryAsync(o => o.CategoryName);
        var inputs = rows.GroupBy(r => r.Category).Select(g =>
        {
            var total = g.Sum(r => r.Amount);
            var byVendor = g.Where(r => r.VendorId != null).GroupBy(r => r.VendorId!.Value).Select(v => (Id: v.Key, Spend: v.Sum(r => r.Amount))).ToList();
            var top = total == 0 || byVendor.Count == 0 ? 0 : Math.Round(byVendor.Max(v => v.Spend) * 100 / total, 1);
            var scored = byVendor.Where(v => risk.ContainsKey(v.Id)).ToList();
            var scoredSpend = scored.Sum(v => v.Spend);
            var avg = scoredSpend == 0 ? -1 : Math.Round(scored.Sum(v => risk[v.Id] * v.Spend) / scoredSpend, 1);
            return new KraljicInput(g.Key, total, byVendor.Count, top, avg);
        }).ToList();
        return KraljicRules.Analyze(inputs, ov);
    }
}

/// <summary>Quy tắc mẫu RFx</summary>
public static class RfxRules
{
    public record ItemInput(string? Section, string? Text, RfxAnswerType Type, bool Required, int Weight);

    public static string? Validate(string? name, RfxKind kind, IEnumerable<ItemInput> items)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Nhập tên mẫu.";
        var list = items.Where(i => !string.IsNullOrWhiteSpace(i.Text)).ToList();
        if (list.Count == 0) return "Thêm ít nhất một câu hỏi.";
        if (list.Count > 100) return "Tối đa 100 câu hỏi cho một mẫu.";
        if (list.Any(i => i.Text!.Length > 500)) return "Câu hỏi quá dài (tối đa 500 ký tự).";
        if (list.Any(i => i.Weight < 0 || i.Weight > 100)) return "Trọng số phải từ 0 đến 100.";
        var w = list.Sum(i => i.Weight);
        if (kind == RfxKind.RFP && w != 0 && w != 100) return $"Trọng số của RFP phải cộng đúng 100 (hiện {w}).";
        if (kind != RfxKind.RFP && w != 0) return "Chỉ mẫu RFP mới dùng trọng số chấm điểm.";
        return null;
    }

    public static string TypeText(RfxAnswerType t) => t switch { RfxAnswerType.Number => "số", RfxAnswerType.YesNo => "có / không", RfxAnswerType.File => "đính kèm tệp", _ => "văn bản" };
    public static string Roman(int n) => n switch { 1 => "I", 2 => "II", 3 => "III", 4 => "IV", 5 => "V", 6 => "VI", 7 => "VII", 8 => "VIII", 9 => "IX", 10 => "X", _ => n.ToString() };

    /// <summary>Nội dung văn bản để chèn vào ô yêu cầu của RFQ / gói thầu</summary>
    public static string Render(RfxTemplate t)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"[{t.Kind}] {t.Name}");
        if (!string.IsNullOrWhiteSpace(t.Description)) sb.AppendLine(t.Description.Trim());
        var sections = t.Items.OrderBy(i => i.SortOrder).GroupBy(i => i.Section?.Trim() ?? "", StringComparer.Ordinal).ToList();
        var s = 0;
        foreach (var g in sections)
        {
            sb.AppendLine();
            if (g.Key.Length > 0) sb.AppendLine($"{Roman(++s)}. {g.Key}");
            var n = 0;
            foreach (var i in g)
                sb.AppendLine($"{++n}. {i.Text.Trim()} ({(i.Required ? "bắt buộc" : "tùy chọn")}; trả lời: {TypeText(i.AnswerType)}{(i.Weight > 0 ? $"; trọng số {i.Weight}%" : "")})");
        }
        if (!string.IsNullOrWhiteSpace(t.Terms)) { sb.AppendLine(); sb.AppendLine("Điều kiện chung:"); sb.AppendLine(t.Terms.Trim()); }
        return sb.ToString().TrimEnd();
    }

    public static RfxTemplate Clone(RfxTemplate t, int userId) => new()
    {
        Name = t.Name + " (bản sao)", Kind = t.Kind, CategoryId = t.CategoryId, Description = t.Description, Terms = t.Terms, CreatedById = userId, UpdatedAt = DateTime.Now,
        Items = t.Items.OrderBy(i => i.SortOrder).Select(i => new RfxTemplateItem { SortOrder = i.SortOrder, Section = i.Section, Text = i.Text, AnswerType = i.AnswerType, Required = i.Required, Weight = i.Weight }).ToList()
    };

    public static List<RfxTemplate> Defaults() => new()
    {
        new() { Name = "RFI – khảo sát năng lực nhà cung cấp", Kind = RfxKind.RFI, Description = "Thu thập thông tin sơ bộ trước khi mời chào giá hoặc đấu thầu.",
            Terms = "Thông tin cung cấp chỉ dùng cho mục đích đánh giá; chúng tôi không cam kết ký hợp đồng.",
            Items = { I(1, "Thông tin chung", "Tên pháp nhân, mã số thuế, năm thành lập", RfxAnswerType.Text, true), I(2, "Thông tin chung", "Số lượng nhân sự và quy mô hoạt động", RfxAnswerType.Text, false), I(3, "Năng lực", "Các dự án / hợp đồng tương tự trong 3 năm gần nhất", RfxAnswerType.Text, true),
                I(4, "Năng lực", "Chứng chỉ, giấy phép liên quan (ISO, đại lý ủy quyền…)", RfxAnswerType.File, false), I(5, "Tài chính", "Doanh thu 3 năm gần nhất (đồng)", RfxAnswerType.Number, true), I(6, "Tuân thủ", "Có tranh chấp hoặc vi phạm hợp đồng trong 3 năm qua không?", RfxAnswerType.YesNo, true) } },
        new() { Name = "RFQ – hàng hóa thông dụng", Kind = RfxKind.RFQ, Description = "Yêu cầu báo giá hàng hóa có quy cách rõ ràng.",
            Terms = "Giá chào đã gồm vận chuyển đến kho; hiệu lực báo giá tối thiểu 30 ngày; thanh toán trong 30 ngày kể từ khi nhận hóa đơn hợp lệ.",
            Items = { I(1, "Báo giá", "Đơn giá từng mặt hàng (trước VAT)", RfxAnswerType.Number, true), I(2, "Báo giá", "Thời gian giao hàng (ngày)", RfxAnswerType.Number, true), I(3, "Báo giá", "Hiệu lực báo giá (ngày)", RfxAnswerType.Number, true),
                I(4, "Điều kiện", "Thời gian bảo hành và địa điểm bảo hành", RfxAnswerType.Text, true), I(5, "Điều kiện", "Có chiết khấu thanh toán sớm không? Nêu điều khoản", RfxAnswerType.Text, false), I(6, "Điều kiện", "Catalog / tài liệu kỹ thuật", RfxAnswerType.File, false) } },
        new() { Name = "RFP – dịch vụ công nghệ thông tin", Kind = RfxKind.RFP, Description = "Yêu cầu đề xuất giải pháp, chấm điểm theo trọng số.",
            Terms = "Hồ sơ đề xuất có hiệu lực 90 ngày. Chủ đầu tư có quyền không chọn bên nào và không hoàn lại chi phí lập đề xuất.",
            Items = { I(1, "Giải pháp", "Mô tả giải pháp và kiến trúc đề xuất", RfxAnswerType.Text, true, 30), I(2, "Giải pháp", "Kế hoạch triển khai và mốc bàn giao", RfxAnswerType.Text, true, 15), I(3, "Năng lực", "Kinh nghiệm triển khai tương tự và tham chiếu khách hàng", RfxAnswerType.Text, true, 20),
                I(4, "Năng lực", "Đội ngũ chủ chốt và chứng chỉ", RfxAnswerType.File, true, 10), I(5, "Thương mại", "Tổng chi phí sở hữu 3 năm (đồng)", RfxAnswerType.Number, true, 20), I(6, "Hỗ trợ", "Cam kết mức dịch vụ (SLA) và bảo trì", RfxAnswerType.Text, true, 5) } },
    };

    private static RfxTemplateItem I(int order, string section, string text, RfxAnswerType type, bool required, int weight = 0) => new() { SortOrder = order, Section = section, Text = text, AnswerType = type, Required = required, Weight = weight };
}

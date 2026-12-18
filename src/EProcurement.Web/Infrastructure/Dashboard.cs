using System.Text.Json;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Web.Infrastructure;

/// <summary>Một tham số cấu hình của widget (giá trị chọn từ danh sách cho phép)</summary>
public record WidgetParam(string Key, string Label, (string Value, string Label)[] Options, string Default);

/// <summary>Loại widget trong danh mục. Roles = null: mọi người; ngược lại chỉ người có một trong các vai trò được thấy (và thêm)</summary>
public record WidgetType(string Key, string Title, string Description, string Icon, int Width, string[]? Roles, WidgetParam[] Params, bool Multiple = false)
{
    public bool VisibleToRole(string role) => Roles == null || Roles.Contains(role);
}

/// <summary>Một widget đã đặt trên bố cục: loại, độ rộng (cột lưới 12), tiêu đề riêng và tham số</summary>
public class WidgetItem
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "";
    public int Width { get; set; } = 6;
    public string? Title { get; set; }
    public Dictionary<string, string> Params { get; set; } = new();
    public string P(string key) => Params.TryGetValue(key, out var v) ? v : "";
    public int PInt(string key, int fallback) => int.TryParse(P(key), out var v) ? v : fallback;
}

/// <summary>Danh mục widget và quy tắc bố cục (hàm thuần để kiểm thử)</summary>
public static class Dashboards
{
    public const int MaxWidgets = 30;
    public const string ReportKey = "report";
    public static readonly int[] Widths = { 3, 4, 5, 6, 8, 12 };

    private static readonly string[] Big = { AppRoles.Admin, AppRoles.Buyer, AppRoles.Director };
    private static readonly string[] Approvers = { AppRoles.Admin, AppRoles.Director, AppRoles.Approver };
    private static readonly string[] Money = { AppRoles.Admin, AppRoles.Accountant };
    private static readonly string[] Reporters = { AppRoles.Admin, AppRoles.Buyer, AppRoles.Director, AppRoles.Accountant };
    private static readonly string[] Stock = Reporters;

    private static WidgetParam Rows(string def, params int[] options) => new("rows", "Số dòng", options.Select(n => (n.ToString(), n.ToString())).ToArray(), def);

    public static readonly IReadOnlyList<WidgetType> Catalog = new[]
    {
        new WidgetType("tasks", "Việc cần làm của bạn", "Danh sách việc đang chờ theo vai trò: chờ duyệt, quá hạn, chờ xử lý.", "inbox", 12, null, Array.Empty<WidgetParam>()),
        new WidgetType("kpi-approvals", "Chứng từ chờ tôi duyệt", "Số chứng từ đang chờ bạn duyệt.", "inbox", 3, Approvers, Array.Empty<WidgetParam>()),
        new WidgetType("kpi-pr-waiting", "PR đã duyệt chờ mua hàng", "Đề nghị mua hàng đã duyệt, chưa được xử lý.", "file-text", 3, null, Array.Empty<WidgetParam>()),
        new WidgetType("kpi-open-rfq", "RFQ đang nhận báo giá", "Yêu cầu báo giá đang mở.", "send", 3, null, Array.Empty<WidgetParam>()),
        new WidgetType("kpi-late-po", "PO giao hàng trễ hạn", "Đơn hàng quá ngày giao mà chưa nhận đủ.", "cart", 3, null, Array.Empty<WidgetParam>()),
        new WidgetType("kpi-invoice-overdue", "Hóa đơn quá hạn thanh toán", "Tổng tiền hóa đơn đã quá hạn mà chưa thanh toán.", "coins", 3, Money, Array.Empty<WidgetParam>()),
        new WidgetType("kpi-spend-month", "Giá trị mua tháng này (trước VAT)", "Tổng PO đã duyệt trở lên trong tháng.", "wallet", 4, Big, Array.Empty<WidgetParam>()),
        new WidgetType("kpi-spend-ytd", "Giá trị mua từ đầu năm", "Tổng PO đã duyệt trở lên từ đầu năm.", "wallet", 4, Big, Array.Empty<WidgetParam>()),
        new WidgetType("kpi-savings", "Tiết kiệm so với dự toán PR", "Dự toán PR trừ giá trị PO tương ứng.", "coins", 4, Big, Array.Empty<WidgetParam>()),
        new WidgetType("kpi-stock-value", "Giá trị tồn kho", "Giá trị tồn kho hiện tại theo giá vốn bình quân.", "package", 3, Stock, Array.Empty<WidgetParam>()),
        new WidgetType("kpi-stock-shortage", "Kho thiếu hàng", "Số kho × mặt hàng đang dưới điểm đặt hàng lại riêng của kho.", "package", 3, Stock, Array.Empty<WidgetParam>()),
        new WidgetType("kpi-lot-expiry", "Lô sắp hết hạn (30 ngày)", "Số lô còn trong kho hết hạn dùng trong 30 ngày tới hoặc đã hết hạn.", "clock", 3, Stock, Array.Empty<WidgetParam>()),
        new WidgetType("kpi-stock-requests", "Phiếu cấp phát chờ xuất", "Phiếu yêu cầu cấp phát đã duyệt, chưa xuất kho.", "inbox", 3, Stock, Array.Empty<WidgetParam>()),
        new WidgetType("spend-trend", "Giá trị mua theo tháng", "Biểu đồ cột giá trị mua các tháng gần nhất.", "layout", 5, Big,
            new[] { new WidgetParam("months", "Số tháng", new[] { ("3", "3"), ("6", "6"), ("12", "12") }, "6") }),
        new WidgetType("spend-category", "Theo nhóm hàng (năm nay)", "Giá trị mua theo nhóm hàng từ đầu năm.", "package", 3, Big, new[] { Rows("8", 5, 8, 12) }),
        new WidgetType("top-vendors", "Top nhà cung cấp (năm nay)", "Nhà cung cấp có giá trị mua lớn nhất.", "building", 4, Big, new[] { Rows("5", 3, 5, 10) }),
        new WidgetType("my-requests", "Đề nghị mua hàng của tôi", "Các đề nghị bạn lập gần đây.", "file-text", 6, null, new[] { Rows("6", 3, 6, 10, 15) }),
        new WidgetType("open-orders", "Đơn hàng đang chờ giao", "Đơn đã duyệt / phát hành chưa nhận đủ, sắp theo ngày giao.", "cart", 6, Big, new[] { Rows("8", 5, 8, 15) }),
        new WidgetType(ReportKey, "Báo cáo đã lưu", "Một báo cáo động bạn đã lưu hoặc được chia sẻ, dạng bảng hoặc biểu đồ.", "clipboard", 6, Reporters,
            new[] { new WidgetParam("view", "Cách hiển thị", new[] { ("table", "Bảng"), ("bar", "Thanh ngang"), ("column", "Cột đứng") }, "table"), Rows("10", 5, 10, 20, 50) }, Multiple: true),
    };

    public static WidgetType? Type(string key) => Catalog.FirstOrDefault(t => t.Key == key);

    /// <summary>Bố cục mặc định của hệ thống cho một vai trò (giống Dashboard trước đây, chỉ gồm widget vai trò đó được thấy)</summary>
    public static List<WidgetItem> SystemDefault(string role)
    {
        var order = new[] { "tasks", "kpi-approvals", "kpi-pr-waiting", "kpi-open-rfq", "kpi-late-po", "kpi-spend-month", "kpi-spend-ytd", "kpi-savings", "spend-trend", "spend-category", "top-vendors", "my-requests", "open-orders" };
        var list = order.Select(Type).Where(t => t != null && t.VisibleToRole(role)).Select(t => New(t!, t!.Key)).ToList();
        if (list.All(w => w.Type != "open-orders") && list.FirstOrDefault(w => w.Type == "my-requests") is { } mine) mine.Width = 12;
        return list;
    }

    public static WidgetItem New(WidgetType t, string id) => new() { Id = id, Type = t.Key, Width = t.Width, Params = t.Params.ToDictionary(p => p.Key, p => p.Default) };

    /// <summary>Làm sạch bố cục nhận từ trình duyệt / cơ sở dữ liệu: bỏ loại lạ, độ rộng và tham số ngoài danh sách về mặc định,
    /// giới hạn số widget, không cho lặp loại chỉ được một, mã widget không trùng.</summary>
    public static List<WidgetItem> Sanitize(IEnumerable<WidgetItem?>? items)
    {
        var result = new List<WidgetItem>(); var ids = new HashSet<string>(); var types = new HashSet<string>();
        foreach (var w in items ?? Enumerable.Empty<WidgetItem?>())
        {
            if (w == null || Type(w.Type ?? "") is not { } t) continue;
            if (!t.Multiple && !types.Add(t.Key)) continue;
            var id = new string((w.Id ?? "").Where(c => char.IsLetterOrDigit(c) || c == '-').Take(40).ToArray());
            if (id.Length == 0) id = t.Key;
            for (var n = 2; ids.Contains(id); n++) id = $"{t.Key}-{n}";
            ids.Add(id);
            var clean = New(t, id);
            clean.Width = Widths.Contains(w.Width) ? w.Width : t.Width;
            clean.Title = string.IsNullOrWhiteSpace(w.Title) ? null : w.Title.Trim()[..Math.Min(60, w.Title.Trim().Length)];
            foreach (var p in t.Params)
                if (w.Params != null && w.Params.TryGetValue(p.Key, out var v) && p.Options.Any(o => o.Value == v)) clean.Params[p.Key] = v;
            if (t.Key == ReportKey && w.Params != null && w.Params.TryGetValue("report", out var rid) && int.TryParse(rid, out var n2) && n2 > 0) clean.Params["report"] = n2.ToString();
            result.Add(clean);
            if (result.Count == MaxWidgets) break;
        }
        return result;
    }

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    public static string Serialize(IEnumerable<WidgetItem> items) => JsonSerializer.Serialize(items, Json);

    /// <summary>Đọc bố cục từ JSON; null nếu hỏng</summary>
    public static List<WidgetItem>? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > 20_000) return null;
        try { return Sanitize(JsonSerializer.Deserialize<List<WidgetItem?>>(json, Json)); } catch (JsonException) { return null; }
    }
}

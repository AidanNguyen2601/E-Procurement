using System.Security.Claims;
using EProcurement.Web.Infrastructure.Reporting;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace EProcurement.Web.Infrastructure;

/// <summary>Một mục menu: liên kết (có Href) hoặc nhóm (có Children)</summary>
public class NavItem
{
    public string Key { get; init; } = "";
    public string Label { get; init; } = "";
    public string Icon { get; init; } = "dot";
    public string? Href { get; init; }
    /// <summary>Controller của liên kết (khóa chức năng trong Thiết lập phân quyền)</summary>
    public string? Controller { get; init; }
    public bool External { get; init; }
    public bool Active { get; set; }
    public List<NavItem> Children { get; } = new();
    public bool IsGroup => Href == null;
    public bool HasActive => Active || Children.Any(c => c.HasActive);
    /// <summary>Mọi liên kết trong nhóm (kể cả nhóm con)</summary>
    public IEnumerable<NavItem> Links => IsGroup ? Children.SelectMany(c => c.Links) : new[] { this };
}

/// <summary>
/// Menu chính theo vai trò, gom thành 7 nhóm nghiệp vụ. Dùng chung cho menu dọc (trái / phải) và menu ngang (trên / dưới).
/// </summary>
public static class NavMenu
{
    /// <summary>Khóa mục đang xem: theo controller, riêng Đấu thầu / Báo giá / Báo cáo nguồn cung theo action</summary>
    public static string CurrentKey(ViewContext vc)
    {
        var ctrl = vc.RouteData.Values["controller"]?.ToString();
        var act = vc.RouteData.Values["action"]?.ToString();
        var req = vc.HttpContext.Request;
        return (ctrl, act) switch
        {
            ("PriceBank", "Records" or "Record" or "SaveRecord") => "pb-records",
            ("Packages", "Progress") => "pkg-progress",
            ("Packages", "Actuals" or "ActualsSummary") => "pkg-actual",
            ("Tenders", "Steps") => "td-steps",
            ("Rfqs", "Steps") => "rfq-steps",
            ("Tenders", "Evaluations" or "Screen" or "Score") => "td-eval",
            ("Tenders", "Negotiations" or "NegotiationMinutes") => "td-neg",
            ("Tenders", "EvaluationReports" or "Report") => "td-report",
            ("Tenders", "Appraisals" or "AppraisalReport") => "td-appraisal",
            ("Contracts", "Renewals") => "ct-renew",
            ("Tenders", _) => "td",
            ("Quotes", "Direct") => "q-direct",
            ("Quotes", "Competitive") => "q-comp",
            ("Quotes", "Evaluations") or ("Rfqs", "Evaluate" or "Compare") => "q-eval",
            ("Reports", "Index") when req.Query["group"] == "sourcing" => "src-report",
            ("Reports", "Show") when StandardReports.SourcingKeys.Contains(vc.RouteData.Values["id"]?.ToString()) => "src-report",
            ("Settings", _) => "set-" + act,
            ("CriteriaSets", _) when req.Query["group"] == "tender" => "crit-tender",
            _ => ctrl ?? ""
        };
    }

    /// <param name="flowApprover">Vai trò khác nhưng được giao duyệt trong luồng cấu hình</param>
    public static List<NavItem> Build(IUrlHelper url, ClaimsPrincipal user, string currentKey, PermissionSettings? perms = null, bool flowApprover = false)
    {
        var purchasing = user.IsPurchasing();
        var director = user.IsInRole(AppRoles.Director);
        var admin = user.IsAdmin();
        var accountant = user.IsInRole(AppRoles.Accountant);
        var approver = user.IsInRole(AppRoles.Approver) || director || admin;
        var pd = purchasing || director;
        var finance = pd || accountant;

        var role = user.FindFirst(ClaimTypes.Role)?.Value ?? "";
        NavItem? L(string key, string label, string icon, string controller, string action = "Index", object? route = null, bool external = false) =>
            perms != null && perms.IsDenied(controller, role) ? null :
            new() { Key = key, Label = I18n.T(label), Icon = icon, Href = url.Action(action, controller, route), External = external, Controller = controller };
        NavItem G(string key, string label, string icon, params NavItem?[] children)
        {
            var g = new NavItem { Key = key, Label = I18n.T(label), Icon = icon };
            g.Children.AddRange(children.Where(c => c != null && (!c.IsGroup || c.Children.Count > 0))!);
            return g;
        }

        var menu = new List<NavItem?>
        {
            L("Home", "Dashboard", "dashboard", "Home"),
            approver || flowApprover ? L("Approvals", "Chờ tôi duyệt", "inbox", "Approvals") : null,
            L("Watching", "Chứng từ tôi theo dõi", "bell", "Collab", "Watching"),

            G("plan", "Kế hoạch & yêu cầu", "clipboard",
                L("Plans", "Kế hoạch mua sắm năm", "clipboard", "Plans"),
                purchasing || approver ? L("Budgets", "Ngân sách", "wallet", "Budgets") : null,
                L("PurchaseRequests", "Yêu cầu mua sắm", "file-text", "PurchaseRequests"),
                L("StockRequests", "Yêu cầu cấp phát từ kho", "package", "StockRequests"),
                pd ? L("Packages", "Gói mua sắm", "package", "Packages") : null,
                pd ? L("pkg-progress", "Tiến độ gói", "clock", "Packages", "Progress") : null,
                pd ? L("pkg-actual", "Dự toán – thực tế", "bar-chart", "Packages", "ActualsSummary") : null,
                pd ? L("SelectionPlans", "Kế hoạch lựa chọn NCC", "clipboard", "SelectionPlans") : null),

            G("select", "Lựa chọn nhà cung cấp", "trophy",
                pd ? G("select-direct", "Mua sắm trực tiếp", "award",
                    L("DirectAwards", "Hồ sơ chào giá chỉ định", "file-text", "DirectAwards"),
                    L("q-direct", "Báo giá nhà cung cấp", "receipt", "Quotes", "Direct")) : null,
                pd ? G("select-adv", "Nguồn cung nâng cao", "network",
                    L("Sourcing", "RFI / RFP", "clipboard", "Sourcing"),
                    L("Auctions", "Đấu giá ngược", "gavel", "Auctions")) : null,
                pd ? G("select-cq", "Chào giá cạnh tranh", "send",
                    L("Rfqs", "Hồ sơ chào giá cạnh tranh", "file-text", "Rfqs"),
                    L("rfq-steps", "Tiến độ từng bước", "clock", "Rfqs", "Steps"),
                    L("q-comp", "Báo giá chào hàng cạnh tranh", "receipt", "Quotes", "Competitive"),
                    L("q-eval", "Đánh giá hồ sơ chào giá", "scale", "Quotes", "Evaluations")) : null,
                G("select-td", pd ? "Đấu thầu" : "Đấu thầu (tổ chuyên gia)", "gavel",
                    L("td", "Hồ sơ mời thầu / yêu cầu", "file-text", "Tenders"),
                    L("td-steps", "Tiến độ từng bước", "clock", "Tenders", "Steps"),
                    L("td-eval", "Đánh giá HSDT/HSCG", "scale", "Tenders", "Evaluations"),
                    L("td-neg", "Đàm phán hợp đồng", "users", "Tenders", "Negotiations"),
                    L("td-report", "Báo cáo đánh giá LCNT", "bar-chart", "Tenders", "EvaluationReports"),
                    L("td-appraisal", "Thẩm định kết quả LCNT", "shield-check", "Tenders", "Appraisals")),
                L("public-notices", "Thông báo mời thầu", "megaphone", "Tenders", "Public", external: true)),

            G("exec", "Hợp đồng & thanh toán", "file-check",
                finance ? L("Contracts", "Hợp đồng mua sắm", "file-check", "Contracts") : null,
                pd ? L("ct-renew", "Gia hạn hợp đồng", "clock", "Contracts", "Renewals") : null,
                pd ? L("Clauses", "Điều khoản chuẩn", "file-text", "Clauses") : null,
                finance ? L("ExchangeRates", "Tỷ giá ngoại tệ", "coins", "ExchangeRates") : null,
                finance ? L("PurchaseOrders", "Đơn mua hàng", "cart", "PurchaseOrders") : null,
                L("Ordering", "Mua theo hợp đồng khung", "cart", "Ordering"),
                pd ? L("BuyerDesk", "Phân công & tải việc mua hàng", "users", "BuyerDesk") : null,
                pd ? L("GoodsReceipts", "Giao nhận hàng", "truck", "GoodsReceipts") : null,
                pd ? L("QualityInspections", "Kiểm tra chất lượng", "shield-check", "QualityInspections") : null,
                pd ? L("VendorReturns", "Trả hàng cho NCC", "truck", "VendorReturns") : null,
                pd || finance ? L("LandedCosts", "Chi phí mua hàng", "truck", "LandedCosts") : null,
                pd || finance ? L("FixedAssets", "Tài sản & công cụ dụng cụ", "package", "FixedAssets") : null,
                pd ? L("Complaints", "Khiếu nại NCC & bảo hành", "shield-check", "Complaints") : null,
                pd || finance ? L("ServiceEntries", "Nghiệm thu dịch vụ", "file-check", "ServiceEntries") : null,
                pd || finance || approver ? L("CaSignatures", "Chữ ký số CA đã lưu", "file-check", "CaSignatures") : null,
                pd || finance || approver ? L("Egp", "Xuất dữ liệu đấu thầu (e-GP)", "send", "Egp") : null,
                finance ? L("Invoices", "Hóa đơn", "receipt", "Invoices") : null,
                finance ? L("CreditNotes", "Hóa đơn ghi có", "receipt", "CreditNotes") : null,
                finance ? L("WithholdingRules", "Khấu trừ thuế", "coins", "WithholdingRules") : null,
                finance ? L("Payments", "Đề nghị thanh toán", "coins", "Payments") : null,
                finance ? L("Accounting", "Xuất bút toán kế toán", "file-text", "Accounting") : null),

            pd ? G("src", "Nguồn cung", "network",
                L("Vendors", "Nhà cung cấp", "building", "Vendors"),
                L("Prequalifications", "Sơ tuyển nhà cung cấp", "clipboard", "Prequalifications"),
                L("SupplierEvaluations", "Đánh giá nhà cung cấp", "users", "SupplierEvaluations"),
                L("VendorRisk", "Rủi ro nhà cung cấp", "shield-check", "VendorRisk"),
                L("VendorBankChanges", "Đổi tài khoản NCC", "shield-check", "VendorBankChanges"),
                pd || accountant ? L("Inventory", "Tồn kho & đặt hàng lại", "package", "Inventory") : null,
                pd || accountant ? L("Warehouses", "Kho & kiểm kê", "package", "Warehouses") : null,
                L("PriceBank", "Ngân hàng giá", "database", "PriceBank"),
                pd ? L("pb-records", "Lịch sử giá", "clock", "PriceBank", "Records") : null,
                L("StandardPrices", "Bảng giá tiêu chuẩn", "tag", "StandardPrices"),
                L("src-report", "Báo cáo nguồn cung", "bar-chart", "Reports", route: new { group = "sourcing" })) : null,

            finance ? G("rpt", "Báo cáo", "bar-chart",
                L("Reports", "Báo cáo mua sắm", "bar-chart", "Reports"),
                L("ReportSubscriptions", "Báo cáo gửi email", "send", "ReportSubscriptions"),
                L("ReportBuilder", "Báo cáo động", "sliders", "ReportBuilder"),
                L("Grni", "Hàng nhận chưa có hóa đơn (GRNI)", "receipt", "Grni"),
                finance || director ? L("CashFlow", "Dòng tiền chi & chiết khấu sớm", "wallet", "CashFlow") : null,
                pd || accountant ? L("Sla", "SLA xử lý chứng từ", "clock", "Sla") : null,
                pd || accountant ? L("Archive", "Lưu trữ hồ sơ", "database", "Archive") : null,
                pd || accountant ? L("Savings", "Theo dõi tiết kiệm", "coins", "Savings") : null,
                pd || accountant ? L("SpendAnalytics", "Phân tích chi tiêu", "bar-chart", "SpendAnalytics") : null,
                pd || director || approver || accountant ? L("Kraljic", "Ma trận Kraljic nhóm hàng", "network", "Kraljic") : null,
                admin || director ? L("Consolidated", "Báo cáo hợp nhất theo pháp nhân", "bar-chart", "LegalEntities", "Consolidated") : null,
                admin || director ? L("Audit", "Nhật ký thay đổi dữ liệu", "clock", "Audit") : null,
                admin ? L("MobileReports", "Lỗi ứng dụng điện thoại", "alert", "MobileReports") : null,
                admin || director || accountant ? L("Sod", "Phân tách nhiệm vụ (SoD)", "shield-check", "Sod") : null,
                pd || accountant ? L("Anomalies", "Phát hiện bất thường", "alert", "Anomalies") : null) : null,

            G("cat", "Danh mục", "book",
                L("OrgUnits", "Cơ cấu tổ chức", "network", "OrgUnits"),
                L("Items", "Hàng hóa & nhóm hàng", "package", "Items"),
                L("LegalLibrary", "Thư viện văn bản pháp lý", "book", "LegalLibrary"),
                L("ConflictInterests", "Khai báo lợi ích", "shield-check", "ConflictInterests"),
                purchasing ? L("Catalogs", "Danh mục dùng chung", "book", "Catalogs") : null,
                purchasing ? L("DataImport", "Nhập dữ liệu từ Excel", "database", "DataImport") : null,
                !purchasing ? L("FormTemplates", "Biểu mẫu", "file-text", "FormTemplates") : null),

            purchasing ? G("sys", "Thiết lập", "settings",
                L("set-Index", "Tổng quan thiết lập", "layout", "Settings"),
                L("Guide", "Sổ tay hướng dẫn", "book", "Guide"),
                L("Glossary", "Từ viết tắt & quy trình", "book", "Glossary"),
                L("Walkthrough", "Kịch bản nghiệp vụ", "layout", "Walkthrough"),
                admin ? L("Users", "Phân quyền người dùng", "users", "Users") : null,
                admin ? L("Handover", "Bàn giao công việc", "users", "Handover") : null,
                admin ? L("Privacy", "Bảo vệ dữ liệu cá nhân (NĐ 13)", "shield-check", "Privacy") : null,
                admin ? L("CaTrust", "CA tin cậy (chữ ký số)", "shield-check", "CaSignatures", "Trust") : null,
                admin ? L("LegalEntities", "Pháp nhân của tập đoàn", "building", "LegalEntities") : null,
                admin ? L("set-Permissions", "Thiết lập phân quyền", "shield-check", "Settings", "Permissions") : null,
                admin ? L("ApprovalSettings", "Ma trận phê duyệt", "scale", "ApprovalSettings") : null,
                admin ? L("ApprovalFlows", "Luồng duyệt", "shield-check", "ApprovalFlows") : null,
                L("set-PackageAccess", "Quyền theo gói thầu", "package", "Settings", "PackageAccess"),
                admin ? L("set-PackageTiers", "Hạn mức & thời gian gói", "clock", "Settings", "PackageTiers") : null,
                admin ? L("set-ProcessSteps", "Các bước quy trình", "clock", "Settings", "ProcessSteps") : null,
                admin ? L("CustomFields", "Trường tùy biến", "clipboard", "CustomFields") : null,
                L("CriteriaSets", "Bộ tiêu chí đánh giá", "clipboard", "CriteriaSets"),
                pd || director || approver ? L("RfxTemplates", "Mẫu RFx (RFI / RFQ / RFP)", "file-text", "RfxTemplates") : null,
                L("crit-tender", "Tiêu chí đánh giá HSDT", "gavel", "CriteriaSets", route: new { group = "tender" }),
                admin ? L("set-SupplierCriteria", "Tiêu chí đánh giá NCC", "users", "Settings", "SupplierCriteria") : null,
                admin ? L("set-Alerts", "Cảnh báo", "alert", "Settings", "Alerts") : null,
                admin ? L("Channels", "Kênh thông báo ngoài (Teams, Zalo)", "bell", "Channels") : null,
                admin ? L("Webhooks", "Webhook tích hợp", "send", "Webhooks") : null,
                admin ? L("set-Email", "Email, thông báo", "send", "Settings", "Email") : null,
                L("VendorMails", "Email gửi NCC", "send", "VendorMails"),

                admin ? L("set-Templates", "Mẫu thông báo", "bell", "Settings", "Templates") : null,
                admin ? L("set-Numbering", "Mã tự sinh", "tag", "Settings", "Numbering") : null,
                L("Categories", "Phân cấp hàng hóa dịch vụ", "network", "Categories"),
                L("FormTemplates", "Biểu mẫu", "file-text", "FormTemplates"),
                L("Appearance", "Giao diện", "palette", "Appearance"),
                admin ? L("Integrations", "Tích hợp ERP (API)", "network", "Integrations") : null,
                admin ? L("SampleData", "Dữ liệu mẫu", "database", "SampleData") : null) : null,
        };
        var result = menu.Where(m => m != null && (!m.IsGroup || m.Children.Count > 0)).Select(m => m!).ToList();
        foreach (var link in result.SelectMany(m => m.Links)) link.Active = link.Key == currentKey;
        return result;
    }
}

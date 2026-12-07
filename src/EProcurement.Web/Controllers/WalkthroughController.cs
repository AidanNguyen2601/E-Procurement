using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Controllers;

/// <summary>
/// Kịch bản nghiệp vụ: từng luồng mua sắm theo bước, mỗi bước chỉ ra ai làm (tài khoản mẫu) và mở thẳng chứng từ
/// đang ở đúng bước đó (ưu tiên chứng từ mẫu MAU-…). Mọi người dùng nội bộ xem được.
/// </summary>
public class WalkthroughController : Controller
{
    private readonly EProcDbContext _db;
    public WalkthroughController(EProcDbContext db) => _db = db;

    public record DocLink(string Label, string Url, string? Note = null);
    public record Step(string Title, string Who, string Description, List<DocLink> Links);
    public record Flow(string Key, string Title, string Icon, string Intro, List<Step> Steps);
    public record Account(string Username, string Name, string Role, string Department);

    public async Task<IActionResult> Index()
    {
        const string P = SampleDataSeeder.Prefix;
        // Ưu tiên chứng từ mẫu, không có thì lấy chứng từ thật mới nhất
        async Task<List<DocLink>> Docs<T>(IQueryable<T> q, Func<T, string> number, Func<T, string> label, Func<T, string> url, int take = 2) where T : class
        {
            var list = await q.Take(50).ToListAsync();
            return list.OrderByDescending(x => number(x).StartsWith(P)).Take(take).Select(x => new DocLink(number(x), url(x), label(x))).ToList();
        }
        Task<List<DocLink>> Pr(PrStatus s) => Docs(_db.PurchaseRequests.AsNoTracking().Where(x => x.Status == s).OrderByDescending(x => x.Id), x => x.Number, x => x.Title, x => NotificationService.UrlOf(DocType.PR, x.Id));
        Task<List<DocLink>> Rfq(RfqStatus s) => Docs(_db.Rfqs.AsNoTracking().Where(x => x.Status == s).OrderByDescending(x => x.Id), x => x.Number, x => x.Title, x => NotificationService.UrlOf(DocType.RFQ, x.Id));
        Task<List<DocLink>> Da(DirectAwardStatus s) => Docs(_db.DirectAwards.AsNoTracking().Where(x => x.Status == s).OrderByDescending(x => x.Id), x => x.Number, x => x.Title, x => NotificationService.UrlOf(DocType.DirectAward, x.Id));
        Task<List<DocLink>> Td(params TenderStatus[] s) => Docs(_db.Tenders.AsNoTracking().Where(x => s.Contains(x.Status)).OrderByDescending(x => x.Id), x => x.Number, x => x.Title, x => NotificationService.UrlOf(DocType.Tender, x.Id));
        Task<List<DocLink>> Po(PoStatus s) => Docs(_db.PurchaseOrders.AsNoTracking().Include(x => x.Vendor).Where(x => x.Status == s).OrderByDescending(x => x.Id), x => x.Number, x => x.Vendor?.Name ?? "", x => NotificationService.UrlOf(DocType.PO, x.Id));
        Task<List<DocLink>> Pkg(PackageStatus s) => Docs(_db.ProcurementPackages.AsNoTracking().Where(x => x.Status == s).OrderByDescending(x => x.Id), x => x.Number, x => x.Title, x => NotificationService.UrlOf(DocType.Package, x.Id));
        Task<List<DocLink>> Sp(SelectionPlanStatus s) => Docs(_db.SelectionPlans.AsNoTracking().Where(x => x.Status == s).OrderByDescending(x => x.Id), x => x.Number, x => x.Title, x => NotificationService.UrlOf(DocType.SelectionPlan, x.Id));
        Task<List<DocLink>> Pq(PrequalificationStatus s) => Docs(_db.Prequalifications.AsNoTracking().Where(x => x.Status == s).OrderByDescending(x => x.Id), x => x.Number, x => x.Title, x => NotificationService.UrlOf(DocType.Prequalification, x.Id));
        Task<List<DocLink>> Bg(StandardPriceStatus s) => Docs(_db.StandardPriceLists.AsNoTracking().Where(x => x.Status == s).OrderByDescending(x => x.Id), x => x.Number, x => x.Title, x => NotificationService.UrlOf(DocType.StandardPriceList, x.Id));
        Task<List<DocLink>> Inv(InvoiceStatus s) => Docs(_db.Invoices.AsNoTracking().Include(x => x.Vendor).Where(x => x.Status == s).OrderByDescending(x => x.Id), x => x.Number, x => x.Vendor?.Name ?? "", x => NotificationService.UrlOf(DocType.Invoice, x.Id));
        Task<List<DocLink>> Pay(PaymentStatus s) => Docs(_db.Payments.AsNoTracking().Include(x => x.Vendor).Where(x => x.Status == s).OrderByDescending(x => x.Id), x => x.Number, x => x.Vendor?.Name ?? "", x => NotificationService.UrlOf(DocType.Payment, x.Id));
        async Task<List<DocLink>> Plan(PlanStatus s) => (await _db.ProcurementPlans.AsNoTracking().Where(x => x.Status == s).OrderByDescending(x => x.Id).Take(2).ToListAsync())
            .Select(x => new DocLink($"KH {x.Year} – {x.Department}", NotificationService.UrlOf(DocType.Plan, x.Id))).ToList();
        static List<DocLink> L(params (string Label, string Url)[] links) => links.Select(l => new DocLink(l.Label, l.Url)).ToList();
        static List<DocLink> Join(params List<DocLink>[] lists) => lists.SelectMany(x => x).ToList();

        // Chứng từ mẫu cụ thể cho các luồng nâng cao (theo số); không có thì bước hiển thị liên kết chức năng
        var tdx = await _db.Tenders.AsNoTracking().Where(t => t.Number.StartsWith(P + "TD-XD")).Select(t => new { t.Id, t.Number, t.Title }).ToListAsync();
        var hdx = await _db.Contracts.AsNoTracking().Where(c => c.Number.StartsWith(P + "HD-XD")).Select(c => new { c.Id, c.Number, c.Title }).ToListAsync();
        var gmx = await _db.ProcurementPackages.AsNoTracking().Where(c => c.Number.StartsWith(P + "GM-XD")).Select(c => new { c.Id, c.Number, c.Title }).ToListAsync();
        var khx = await _db.SelectionPlans.AsNoTracking().Where(c => c.Number.StartsWith(P + "KH-XD")).Select(c => new { c.Id, c.Number, c.Title }).ToListAsync();
        List<DocLink> TdNo(string no, string? suffix = null, string? action = null) => tdx.Where(t => t.Number == P + no).Select(t => new DocLink(t.Number + (suffix ?? ""), $"/Tenders/{action ?? "Details"}/{t.Id}", t.Title)).ToList();
        List<DocLink> HdNo(string no, string action = "Details", string? suffix = null) => hdx.Where(t => t.Number == P + no).Select(t => new DocLink(t.Number + (suffix ?? ""), $"/Contracts/{action}/{t.Id}", t.Title)).ToList();
        List<DocLink> GmNo(string no, string action = "Details", string controller = "Packages", string? suffix = null, string param = "") =>
            gmx.Where(t => t.Number == P + no).Select(t => new DocLink(t.Number + (suffix ?? ""), param == "" ? $"/{controller}/{action}/{t.Id}" : $"/{controller}/{action}?{param}={t.Id}", t.Title)).ToList();
        List<DocLink> KhNo(string no) => khx.Where(t => t.Number == P + no).Select(t => new DocLink(t.Number, $"/SelectionPlans/Details/{t.Id}", t.Title)).ToList();
        var evalTender = tdx.FirstOrDefault(t => t.Number == P + "TD-XD-002");
        var bidderLinks = evalTender == null ? new List<DocLink>() : (await _db.TenderBidders.AsNoTracking().Include(b => b.Vendor).Where(b => b.TenderId == evalTender.Id).OrderBy(b => b.BidPrice).ToListAsync())
            .Select(b => new DocLink(b.Vendor?.Name ?? "", $"/Tenders/Bidder/{b.Id}", b.DomesticPreferred ? "ưu đãi" : null)).ToList();
        var esgVendors = (await _db.VendorDocuments.AsNoTracking().Include(d => d.Vendor)
                .Where(d => d.Type == VendorDocumentType.Environmental || d.Type == VendorDocumentType.SocialResponsibility).OrderByDescending(d => d.ExpiryDate).Take(10).ToListAsync())
            .DistinctBy(d => d.VendorId).Take(3).Select(d => new DocLink(d.Vendor?.Code ?? "", $"/Vendors/Details/{d.VendorId}", d.Number)).ToList();
        var greenSet = await _db.CriteriaSets.AsNoTracking().Where(s => s.Name == CriteriaSeed.GreenSetName).Select(s => (int?)s.Id).FirstOrDefaultAsync();

        var contracts = await Docs(_db.Contracts.AsNoTracking().Include(x => x.Vendor).Where(x => x.Status == ContractStatus.Active).OrderByDescending(x => x.Id), x => x.Number, x => x.Title, x => NotificationService.UrlOf(DocType.Contract, x.Id));
        var grn = await _db.GoodsReceipts.AsNoTracking().Include(g => g.PurchaseOrder).OrderByDescending(g => g.Id).Take(30).ToListAsync();
        var awardedTender = await _db.Tenders.AsNoTracking().Where(t => t.Status >= TenderStatus.PendingResultApproval && t.Status != TenderStatus.Cancelled && t.Negotiations.Any())
            .OrderByDescending(t => t.Number.StartsWith(P)).ThenByDescending(t => t.Id).FirstOrDefaultAsync();

        // ---- Chứng từ mẫu cho các luồng mới (B: giá trị kinh doanh, C: nguồn cung nâng cao, D: tồn kho & kênh ngoài, thư viện pháp lý)
        var ctClause = await _db.Contracts.AsNoTracking().Where(c => c.Clauses.Any()).OrderByDescending(c => c.Number.StartsWith(P)).ThenBy(c => c.Id).Select(c => new { c.Id, c.Number, c.Title }).FirstOrDefaultAsync();
        var ctKpi = await _db.Contracts.AsNoTracking().Where(c => c.Kpis.Any(k => k.Readings.Any())).OrderByDescending(c => c.Number.StartsWith(P)).ThenBy(c => c.Id).Select(c => new { c.Id, c.Number, c.Title }).FirstOrDefaultAsync();
        var ctFx = await _db.Contracts.AsNoTracking().Where(c => c.ForeignCurrency != null).OrderByDescending(c => c.Number.StartsWith(P)).Select(c => new { c.Id, c.Number, c.Title, c.ForeignCurrency }).FirstOrDefaultAsync();
        var poXml = await _db.PurchaseOrders.AsNoTracking().Include(p => p.Vendor).Where(p => p.Status >= PoStatus.PartiallyReceived && p.Status != PoStatus.Cancelled && !_db.Invoices.Any(i => i.PurchaseOrderId == p.Id) && p.Lines.Any(l => l.ReceivedQuantity > 0))
            .OrderByDescending(p => p.Number.StartsWith(P)).ThenByDescending(p => p.Id).Select(p => new { p.Id, p.Number, Vendor = p.Vendor != null ? p.Vendor.Name : "" }).FirstOrDefaultAsync();
        var bankPay = await Pay(PaymentStatus.Approved);
        var auctions = await _db.Auctions.AsNoTracking().OrderBy(a => a.Number).Select(a => new { a.Id, a.Number, a.Title, a.Status }).ToListAsync();
        var sourcing = await _db.SourcingEvents.AsNoTracking().OrderBy(a => a.Number).Select(a => new { a.Id, a.Number, a.Title, a.Kind }).ToListAsync();
        var riskTop = await _db.VendorRiskSnapshots.AsNoTracking().OrderByDescending(s => s.ComputedAt).ThenByDescending(s => s.Score).Select(s => new { s.VendorId, s.Score, Name = s.Vendor!.Name }).FirstOrDefaultAsync();
        var stock = (await Stock.LoadAsync(_db, DateTime.Today)).Where(r => r.State != StockState.Ok).Take(2).Select(r => new DocLink(r.Item.Name, $"/Inventory/Item/{r.Item.Id}", r.State.GetDisplayName())).ToList();
        var lawDoc = await _db.LegalDocuments.AsNoTracking().OrderBy(d => d.Id).Select(d => new { d.Id, d.Number }).FirstOrDefaultAsync();
        var multiPkg = await _db.ProcurementPackages.AsNoTracking().Where(p => p.ExtraFields.Any()).OrderByDescending(p => p.Number.StartsWith(P)).Select(p => new { p.Id, p.Number, p.Title }).FirstOrDefaultAsync();
        List<DocLink> Doc(string label, string url, string? note = null) => new() { new(label, url, note) };

        var flows = new List<Flow>
        {
            new("pr", "1. Đề nghị mua hàng & phê duyệt", "file-text",
                "Phòng ban lập đề nghị → Trưởng bộ phận duyệt → vượt ngưỡng thì Ban Giám đốc duyệt → chuyển bộ phận mua hàng.",
                new()
                {
                    new("Lập đề nghị", "requester (Người đề nghị)", "Tạo đề nghị, chọn hàng hóa trong danh mục, số lượng, ngày cần. Lưu nháp rồi gửi duyệt.", Join(await Pr(PrStatus.Draft), L(("Tạo đề nghị mới", "/PurchaseRequests/Create")))),
                    new("Trưởng bộ phận duyệt", "approver (Trưởng bộ phận CNTT)", "Vào \"Chờ tôi duyệt\", xem dự toán, ngân sách còn lại, duyệt hoặc trả lại có lý do.", await Pr(PrStatus.Submitted)),
                    new("Ban Giám đốc duyệt", "director", "Đề nghị vượt ngưỡng (mặc định 50 triệu) chuyển Giám đốc. Ký xác nhận bằng mật khẩu khi duyệt.", await Pr(PrStatus.PendingDirector)),
                    new("Đã duyệt – chờ mua", "buyer (Nhân viên mua hàng)", "Mua hàng chọn hình thức lựa chọn NCC, gom vào gói mua sắm.", await Pr(PrStatus.Approved)),
                    new("Đang mua / hoàn tất / từ chối", "—", "Theo dõi tiến độ, nhật ký duyệt, đơn hàng phát sinh từ đề nghị.", Join(await Pr(PrStatus.Processing), await Pr(PrStatus.Rejected))),
                }),
            new("plan", "2. Kế hoạch mua sắm năm & gói mua sắm", "clipboard",
                "Các phòng lập kế hoạch năm → Giám đốc duyệt → đến kỳ tạo đề nghị từ kế hoạch. Mua hàng gom đề nghị thành gói, lập KHLCNT trình duyệt.",
                new()
                {
                    new("Kế hoạch năm của phòng", "kythuat.tp / nhansu.tp", "Lập theo quý; bị trả lại thì sửa và gửi lại.", Join(await Plan(PlanStatus.Draft), await Plan(PlanStatus.Returned))),
                    new("Giám đốc duyệt kế hoạch", "director", "Duyệt hoặc trả lại kế hoạch kèm ý kiến.", Join(await Plan(PlanStatus.Submitted), await Plan(PlanStatus.Approved))),
                    new("Gom gói mua sắm", "buyer", "Chọn các đề nghị đã duyệt, hệ thống gợi ý hình thức theo giá trị gói; chọn lĩnh vực mua sắm chính theo loại hình của luật (quyết định hạn mức thời gian và mốc theo luật), gói hỗn hợp tích thêm lĩnh vực khác.", Join(await Pkg(PackageStatus.Draft), await Pkg(PackageStatus.InPlan))),
                    new("Lập BOQ & phân tích đơn giá theo định mức", "buyer", "Gói xây lắp: BOQ phân cấp, cơ cấu giá vật liệu / nhân công / máy, phiên bản BOQ. Biểu tượng ⓓ trên dòng BOQ mở phân tích đơn giá theo định mức hao phí, lấy giá từ ngân hàng giá và áp dụng vào đơn giá.",
                        GmNo("GM-XD-001", "Index", "Boq", " – BOQ (ⓓ ở dòng bê tông lót, xây tường, đào móng)", "packageId")),
                    new("Đánh giá rủi ro gói", "buyer", "Hệ thống tự chấm: giá sát ngưỡng hình thức, chia nhỏ gói, dự toán thiếu căn cứ / lệch ngân hàng giá, hình thức không cạnh tranh, ít NCC; người lập gói tích thêm các yếu tố thủ công. Gói rủi ro cao (≥ 40 điểm) phải nêu biện pháp kiểm soát.",
                        Join(GmNo("GM-XD-006", "Risk", suffix: " – rủi ro cao"), GmNo("GM-XD-007", "Risk", suffix: " – chia nhỏ gói"), GmNo("GM-XD-005", "Risk", suffix: " – đã có biện pháp"))),
                    new("KHLCNT trình duyệt", "buyer → director", "Đưa gói vào kế hoạch lựa chọn NCC, trình Giám đốc phê duyệt; gói được duyệt mới được tổ chức lựa chọn. Thử trình KHLCNT có gói rủi ro cao chưa có biện pháp kiểm soát: hệ thống chặn.",
                        Join(KhNo("KH-XD-002"), await Sp(SelectionPlanStatus.Submitted), await Sp(SelectionPlanStatus.Approved), await Pkg(PackageStatus.Executing))),
                    new("Quyền theo gói", "buyer", "Phân thành viên / người chỉ xem cho từng gói (Thiết lập → Quyền theo gói thầu).", L(("Quyền theo gói thầu", "/Settings/PackageAccess"))),
                }),
            new("rfq", "3. Chào hàng cạnh tranh", "send",
                "Gói giá trị vừa: mời ≥ 3 NCC báo giá (qua cổng NCC) → mở báo giá khi đến hạn → đánh giá → Giám đốc duyệt kết quả → lập đơn hàng.",
                new()
                {
                    new("Đang nhận báo giá", "buyer; NCC qua cổng", "NCC đăng nhập cổng, nộp báo giá trước hạn; báo giá niêm phong đến giờ mở. Khi phát hành, hệ thống kiểm tra thời gian chuẩn bị báo giá tối thiểu (mặc định 5 ngày làm việc – Thiết lập › Mốc thời gian theo luật).", await Rfq(RfqStatus.Open)),
                    new("Mở & đánh giá báo giá", "buyer2 (tổ đánh giá)", "So sánh giá, đánh giá kỹ thuật, chấm điểm; báo giá không đạt bị loại.", await Rfq(RfqStatus.Opened)),
                    new("Chờ duyệt kết quả", "director", "Duyệt NCC được chọn và giá.", await Rfq(RfqStatus.PendingApproval)),
                    new("Đã chọn NCC → đơn hàng", "buyer", "Lập PO từ kết quả chào giá.", await Rfq(RfqStatus.Awarded)),
                }),
            new("da", "4. Chỉ định / mua sắm trực tiếp", "award",
                "Gói nhỏ hoặc trường hợp đặc biệt (khẩn cấp, độc quyền, tương thích): thương thảo với một NCC → tờ trình → Giám đốc duyệt → đơn hàng.",
                new()
                {
                    new("Thương thảo (nháp)", "buyer", "Nhập báo giá NCC gửi qua cổng, giá thương thảo, lý do chỉ định, file chứng minh.", await Da(DirectAwardStatus.Draft)),
                    new("Chờ Giám đốc duyệt", "director", "Hệ thống cảnh báo nếu nghi chia nhỏ gói để chỉ định.", await Da(DirectAwardStatus.PendingApproval)),
                    new("Đã duyệt → đơn hàng", "buyer", "Lập PO từ tờ trình.", await Da(DirectAwardStatus.Approved)),
                }),
            new("td", "5. Đấu thầu", "gavel",
                "Gói lớn: lập KH & HSMT → duyệt → phát hành, NCC hỏi đáp / nộp HSDT qua cổng → mở thầu → đánh giá (hợp lệ, năng lực, kỹ thuật, giá) → đàm phán → thẩm định → Giám đốc duyệt kết quả → hợp đồng.",
                new()
                {
                    new("Lập KH & HSMT, trình duyệt", "buyer → director", "Chèn tiêu chí từ bộ tiêu chí HSDT; chọn tổ chuyên gia; khai báo đấu thầu quốc tế, cho phép liên danh, thầu phụ tối đa, ưu đãi trong nước.", Join(TdNo("TD-XD-003"), await Td(TenderStatus.Draft, TenderStatus.PendingPlanApproval))),
                    new("Yêu cầu năng lực có cấu trúc", "buyer", "Khi HSMT còn nháp: khai báo hợp đồng tương tự, doanh thu, tài chính, nhân sự chủ chốt, thiết bị với ngưỡng đo được – hệ thống tự đối chiếu với kê khai của nhà thầu.",
                        Join(TdNo("TD-XD-003", " – thiết lập", "Requirements"), TdNo("TD-XD-002", " – 7 yêu cầu", "Requirements"))),
                    new("Kiểm tra mốc thời gian theo luật", "buyer → director", "Khung 'Mốc thời gian theo luật' trên gói thầu: thời gian chuẩn bị HSDT tối thiểu (trong nước / quốc tế, gói quy mô nhỏ), sửa đổi HSMT trước đóng thầu, hiệu lực HSDT. MAU-TD-XD-003 đặt đóng thầu sau 8 ngày → bấm 'Trình duyệt' sẽ bị chặn.",
                        Join(TdNo("TD-XD-003", " – vi phạm"), TdNo("TD-XD-002", " – đạt"), L(("Thiết lập mốc thời gian", "/Settings/LegalTimelines")))),
                    new("Đang mời thầu", "NCC qua cổng; buyer", "NCC tải HSMT, gửi câu hỏi làm rõ, nộp HSDT (niêm phong đến giờ mở thầu). Mua hàng nhập liên danh / thầu phụ, kê khai năng lực, ưu đãi theo HSDT (nút 'Năng lực' từng nhà thầu).", await Td(TenderStatus.Published)),
                    new("Mở thầu & đánh giá", "tổ chuyên gia", "Đánh giá hợp lệ → năng lực (có kết quả đối chiếu kê khai tự động, cảnh báo cơ cấu liên danh / thầu phụ; kết luận khác đề xuất phải giải trình) → chấm kỹ thuật → mở giá. Ưu đãi: nhà thầu không được ưu đãi bị cộng % vào giá xếp hạng.",
                        Join(TdNo("TD-XD-002", " – đánh giá năng lực", "Screen"), bidderLinks, await Td(TenderStatus.Opened), L(("Đánh giá HSDT/HSCG", "/Tenders/Evaluations")))),
                    new("Đàm phán & thẩm định", "buyer; người thẩm định (ketoan.tp)", "Đàm phán với nhà thầu xếp hạng 1, lập biên bản; Giám đốc giao thẩm định, báo cáo thẩm định bắt buộc trước khi duyệt.",
                        Join(awardedTender == null ? new() : L((awardedTender.Number + " – biên bản đàm phán", $"/Tenders/Details/{awardedTender.Id}")), L(("Đàm phán hợp đồng", "/Tenders/Negotiations"), ("Thẩm định kết quả LCNT", "/Tenders/Appraisals")))),
                    new("Duyệt kết quả → hợp đồng", "director → buyer", "Công bố kết quả, thời hạn kiến nghị; ký hợp đồng.", await Td(TenderStatus.PendingResultApproval, TenderStatus.Awarded, TenderStatus.Contracted)),
                }),
            new("exec", "6. Hợp đồng → đơn hàng → giao nhận → hóa đơn → thanh toán", "file-check",
                "Thực hiện hợp đồng: đặt hàng theo đợt, NCC báo giao hàng qua cổng, kho nhận hàng (đạt / không đạt), kế toán đối chiếu 3 bên và thanh toán.",
                new()
                {
                    new("Hợp đồng đang thực hiện", "buyer", "Theo dõi đợt thanh toán, bảo lãnh, phụ lục, cảnh báo hết hạn.", contracts),
                    new("Đơn hàng chờ duyệt / đã gửi NCC", "director; buyer", "PO vượt ngưỡng chờ Giám đốc; vượt giá trần bảng giá tiêu chuẩn phải giải trình.", Join(await Po(PoStatus.PendingApproval), await Po(PoStatus.Issued))),
                    new("Nhận hàng", "buyer / thủ kho", "Lập phiếu nhận hàng; hàng lỗi ghi số lượng không đạt, NCC giao bù.", Join(await Po(PoStatus.PartiallyReceived),
                        grn.OrderByDescending(g => g.Number.StartsWith(P)).Take(1).Select(g => new DocLink(g.Number, $"/GoodsReceipts/Details/{g.Id}", g.PurchaseOrder?.Number)).ToList())),
                    new("Hóa đơn – đối chiếu 3 bên", "ketoan.tt (Kế toán)", "Khớp PO – phiếu nhận – hóa đơn; lệch thì xử lý ngoại lệ.", Join(await Inv(InvoiceStatus.Received), await Inv(InvoiceStatus.Exception), await Inv(InvoiceStatus.Matched))),
                    new("Đề nghị thanh toán & chi", "ketoan.tt → director", "Đề nghị thanh toán theo hóa đơn / đợt hợp đồng / khối lượng nghiệm thu → duyệt → ghi nhận đã chi. Hệ thống tự trừ phạt chậm giao, thu hồi tạm ứng theo lộ trình và giữ lại bảo hành theo điều khoản hợp đồng.", Join(await Pay(PaymentStatus.Requested), await Pay(PaymentStatus.Approved), await Pay(PaymentStatus.Paid))),
                }),
            new("boq", "7. Hợp đồng xây dựng theo BOQ", "ruler",
                "Gói xây lắp: đấu thầu theo BOQ (so sánh giá từng dòng) → hợp đồng có BOQ → nghiệm thu khối lượng từng đợt → thanh toán theo khối lượng → phụ lục phát sinh → điều chỉnh giá theo chỉ số → so sánh dự toán – trúng thầu – thực tế.",
                new()
                {
                    new("So sánh giá dự thầu theo BOQ", "buyer; tổ chuyên gia", "Bảng so sánh đơn giá từng dòng BOQ giữa các nhà thầu, cảnh báo đơn giá thấp / cao bất thường.", TdNo("TD-XD-001", " – so sánh BOQ", "BoqCompare")),
                    new("Hợp đồng & tiến độ khối lượng", "buyer", "Hợp đồng có BOQ: khối lượng hợp đồng, đã nghiệm thu, còn lại theo từng dòng; điều khoản giữ lại 5%, thu hồi tạm ứng đến 80% giá trị lũy kế.", HdNo("HD-XD-001")),
                    new("Nghiệm thu khối lượng", "buyer → director", "Lập biên bản nghiệm thu từng đợt (không vượt khối lượng hợp đồng), Giám đốc xác nhận; biên bản đã xác nhận là căn cứ đề nghị thanh toán.", Join(hdx.Where(h => h.Number == P + "HD-XD-001").Select(h => new DocLink("Biên bản nghiệm thu", $"/Acceptances?contractId={h.Id}")).ToList())),
                    new("Phụ lục khối lượng phát sinh", "buyer → director", "Điều chỉnh khối lượng / thêm dòng phát sinh, giữ khối lượng gốc; áp dụng khi Giám đốc duyệt.", HdNo("HD-XD-001", "Variation", " – phát sinh")),
                    new("Điều chỉnh giá theo chỉ số", "buyer → director → ketoan.tt", "Công thức Pn = P0 × (a + Σbᵢ·Iᵢ/I₀ᵢ); mỗi kỳ theo biên bản nghiệm thu, nhập chỉ số công bố; Giám đốc duyệt; phần tăng đề nghị thanh toán, phần giảm trừ khi quyết toán. Mẫu: 1 kỳ đã duyệt & chi, 1 kỳ chờ duyệt.", HdNo("HD-XD-001", "PriceAdjustment", " – điều chỉnh giá")),
                    new("Dự toán – trúng thầu – thực tế", "buyer; director", "So sánh theo từng dòng BOQ và theo gói cho mọi hình thức.", Join(HdNo("HD-XD-001", "Actuals", " – thực tế"), L(("Dự toán – thực tế theo gói", "/Packages/ActualsSummary")))),
                }),
            new("close", "8. Quyết toán, hoàn trả giữ lại & thanh lý hợp đồng", "file-check",
                "Hoàn thành hợp đồng → quyết toán (giá trị nghiệm thu + điều chỉnh giá − phạt − giảm trừ − đã chi) → Giám đốc duyệt, hệ thống lập đề nghị thanh toán phần còn lại → hết bảo hành (hoặc có bảo lãnh bảo hành) thì hoàn trả tiền giữ lại → giải tỏa bảo lãnh → thanh lý.",
                new()
                {
                    new("Hoàn thành hợp đồng", "buyer", "Nút 'Hoàn thành' trên hợp đồng (nghiệm thu bàn giao), sau đó vào trang Quyết toán & thanh lý.", HdNo("HD-XD-001", "Settlement", " – đang thực hiện")),
                    new("Lập & duyệt quyết toán", "buyer / ketoan.tt → director", "Trang quyết toán tính sẵn số còn phải trả; còn đề nghị thanh toán chờ chi hoặc điều chỉnh giá chờ duyệt thì chưa lập được. Giám đốc duyệt (ký xác nhận).", HdNo("HD-XD-002", "Settlement", " – đã quyết toán")),
                    new("Hoàn trả tiền giữ lại", "ketoan.tt → director", "Chỉ lập được khi hết hạn bảo hành, hoặc nhà thầu nộp bảo lãnh bảo hành đủ giá trị thay thế.", HdNo("HD-XD-002", "Settlement", " – đã hoàn trả")),
                    new("Thanh lý & in biên bản", "buyer", "Danh mục điều kiện: quyết toán đã duyệt, không còn đề nghị chờ chi, đã thu hồi hết tạm ứng, đã hoàn trả giữ lại, đã giải tỏa bảo lãnh. In biên bản quyết toán / thanh lý.", HdNo("HD-XD-002", "Details", " – đã thanh lý")),
                }),
            new("comply", "9. Tuân thủ, báo cáo & lưu trữ hồ sơ", "scale",
                "Thông số pháp lý cấu hình được; báo cáo tình hình lựa chọn nhà thầu theo năm; cảnh báo rủi ro; theo dõi tiến độ gói; sổ lưu trữ hồ sơ và xuất trọn bộ hồ sơ gói.",
                new()
                {
                    new("Mốc thời gian theo luật", "admin", "Số ngày tối thiểu theo Điều 45 Luật Đấu thầu (cấu hình được khi văn bản sửa đổi), chặn hoặc chỉ cảnh báo, thời hạn lưu trữ hồ sơ.", L(("Thiết lập mốc thời gian theo luật", "/Settings/LegalTimelines"))),
                    new("Báo cáo năm về lựa chọn nhà thầu", "director; buyer", "Số gói, giá gói, giá trúng thầu, tiết kiệm theo hình thức / lĩnh vực; đấu thầu: số HSDT, liên danh, kiến nghị, tuân thủ mốc thời gian; gói hủy. Xuất Excel.", L(("Tình hình thực hiện công tác LCNT", "/Reports/Show/bidding"), ("Cảnh báo rủi ro mua sắm", "/Reports/Show/risk"))),
                    new("Tiến độ gói & quá hạn", "buyer; director", "6 giai đoạn từ lập gói đến thanh toán, hạn mức thời gian theo giá trị / lĩnh vực / hình thức, cảnh báo sắp quá hạn và quá hạn.", L(("Tiến độ gói", "/Packages/Progress"), ("Hạn mức & thời gian gói", "/Settings/PackageTiers"))),
                    new("Sổ lưu trữ & xuất hồ sơ", "buyer; ketoan.tt", "Hồ sơ đóng khi gói hoàn tất / hủy và hợp đồng đã thanh lý; theo dõi hạn lưu trữ (đang lưu / sắp hết / hết hạn). Xuất ZIP gồm mục lục, nhật ký từng chứng từ và file đính kèm.",
                        Join(L(("Lưu trữ hồ sơ", "/Archive"), ("Sắp hết thời hạn", "/Archive?state=S%E1%BA%AFp%20h%E1%BA%BFt%20th%E1%BB%9Di%20h%E1%BA%A1n")), GmNo("GM-XD-003", "Dossier", "Archive", " – xuất ZIP"))),
                }),
            new("esg", "10. Mua sắm xanh – ESG", "shield-check",
                "Tiêu chí xanh trong bộ tiêu chí đánh giá, chứng nhận môi trường / an toàn – xã hội của nhà cung cấp và báo cáo tỷ trọng chi tiêu xanh.",
                new()
                {
                    new("Bộ tiêu chí xanh", "buyer", "Đánh dấu tiêu chí 'Xanh / ESG' trong bộ tiêu chí; bộ mẫu 7 tiêu chí (môi trường, năng lượng, chất thải, an toàn lao động, trách nhiệm xã hội, liêm chính) để chèn vào chấm điểm kỹ thuật.",
                        greenSet.HasValue ? L(("Mua sắm xanh – ESG (bộ tiêu chí)", $"/CriteriaSets/Edit/{greenSet}")) : L(("Bộ tiêu chí", "/CriteriaSets?group=tender"))),
                    new("Chứng nhận ESG của NCC", "buyer; NCC qua cổng", "Hồ sơ NCC loại 'Chứng nhận môi trường' / 'An toàn lao động – trách nhiệm xã hội' (ISO 14001, ISO 45001, SA8000, nhãn sinh thái…), xác minh và theo dõi hạn hiệu lực.", esgVendors),
                    new("Báo cáo mua sắm xanh", "director", "Tỷ trọng chi tiêu với NCC có chứng nhận theo nhóm hàng, chứng nhận sắp hết hạn, các bộ tiêu chí có tiêu chí xanh.", L(("Mua sắm xanh – ESG", "/Reports/Show/green"))),
                }),
            new("src", "11. Quản lý nguồn cung", "network",
                "Sơ tuyển để có danh sách NCC đủ năng lực, ngân hàng giá làm căn cứ, bảng giá tiêu chuẩn có giá trần, đánh giá & xếp loại NCC định kỳ.",
                new()
                {
                    new("Sơ tuyển: phát hành & nhận hồ sơ", "buyer; NCC qua cổng", "Chèn tiêu chí từ bộ tiêu chí; NCC đăng ký và đính kèm hồ sơ pháp lý.", Join(await Pq(PrequalificationStatus.Draft), await Pq(PrequalificationStatus.Open))),
                    new("Sơ tuyển: đánh giá & duyệt", "buyer2 → director", "Chấm từng tiêu chí, đạt / không đạt, trình duyệt danh sách.", Join(await Pq(PrequalificationStatus.Evaluating), await Pq(PrequalificationStatus.PendingApproval), await Pq(PrequalificationStatus.Completed))),
                    new("Ngân hàng giá", "buyer", "Giá khảo sát, niêm yết, công bố + giá trúng thầu / PO thực tế; xem biến động theo mặt hàng; lịch sử giá chi tiết (nguồn giá, NCC, tiền tệ, đơn giá vật tư / thi công kèm thuế) thêm, sửa, xóa được.", L(("Ngân hàng giá", "/PriceBank"), ("Lịch sử giá", "/PriceBank/Records"))),
                    new("Bảng giá tiêu chuẩn", "buyer → director", "Lập giá chuẩn + giá trần, trình duyệt; PO vượt trần phải nêu lý do.", Join(await Bg(StandardPriceStatus.Draft), await Bg(StandardPriceStatus.Submitted), await Bg(StandardPriceStatus.Approved))),
                    new("Đánh giá & xếp loại NCC", "buyer", "Đánh giá định kỳ theo tiêu chí có trọng số; xếp loại A/B/C; hồ sơ pháp lý chờ xác minh / sắp hết hạn.", L(("Đánh giá nhà cung cấp", "/SupplierEvaluations"), ("Danh sách nhà cung cấp", "/Vendors"))),
                }),
            new("portal", "12. Cổng nhà cung cấp", "building",
                "NCC tự đăng ký, cập nhật hồ sơ pháp lý, nhận lời mời chào giá / thầu, nộp báo giá và HSDT, xem đơn hàng, báo giao hàng, gửi hóa đơn.",
                new()
                {
                    new("Đăng nhập cổng NCC", $"ncc1{SampleFlows.VendorDomain} … ncc4{SampleFlows.VendorDomain} / {SampleFlows.Password}", "Mở trang cổng NCC ở cửa sổ ẩn danh (phiên đăng nhập riêng với trang nội bộ).", L(("Cổng nhà cung cấp", "/Portal"), ("Thông báo mời thầu công khai", "/PortalPublic/Notices"))),
                    new("Thử nghiệp vụ trên cổng", "NCC", "Nộp báo giá cho RFQ đang mở, gửi câu hỏi làm rõ HSMT, đăng ký sơ tuyển, báo giao hàng cho đơn đã gửi NCC.", L(("Quản lý chào giá", "/PortalQuotes"), ("Quản lý gói thầu", "/PortalTenders"), ("Đăng ký sơ tuyển", "/PortalPrequalifications"), ("Đơn đặt hàng", "/PortalOrders"))),
                }),
            new("value", "13. Giá trị kinh doanh: tiết kiệm & phân tích chi tiêu", "coins",
                "Chứng minh giá trị của mua sắm: tiết kiệm có đường cơ sở, Kế toán xác nhận, ghi nhận thực hiện khi gói hoàn tất; phân tích chi tiêu theo nhóm hàng × nhà cung cấp × đơn vị để chọn nhóm hàng đáng gom mua.",
                new()
                {
                    new("Đồng bộ tiết kiệm từ các gói", "buyer", "Bấm Cập nhật từ các gói: mỗi gói đã chọn nhà thầu sinh một khoản tiết kiệm = dự toán của gói trừ giá chọn. Có thể thêm khoản thủ công (đàm phán, gom nhu cầu) và đặt chỉ tiêu tiết kiệm của năm.", L(("Theo dõi tiết kiệm", "/Savings"), ("Chỉ ghi nhận (chưa xác nhận)", "/Savings?status=Identified"))),
                    new("Kế toán xác nhận đường cơ sở", "ketoan.tt", "Khoản tiết kiệm chỉ được tính vào số liệu lãnh đạo khi Kế toán xác nhận đường cơ sở (dự toán / giá mua kỳ trước). Chỉnh đường cơ sở phải nêu căn cứ; khoản không có căn cứ thì loại bỏ.", L(("Đã xác nhận (Kế toán)", "/Savings?status=Validated"))),
                    new("Ghi nhận thực hiện & chi vượt cơ sở", "buyer; director", "Khi gói hoàn tất hoặc hợp đồng đã thanh lý, tiết kiệm chuyển sang đã thực hiện theo chi thực tế trên cùng khối lượng. Chi vượt cơ sở được tách riêng, không bù vào tiết kiệm. Xuất Excel để báo cáo.", L(("Đã thực hiện", "/Savings?status=Realized"))),
                    new("Phân tích chi tiêu", "buyer; director", "Chi tiêu từ đơn hàng đã duyệt trở lên theo nhóm hàng, nhà cung cấp, đơn vị, hình thức; phân loại ABC, mức tập trung NCC (HHI), đuôi chi tiêu và chi ngoài hợp đồng. Thẻ nhóm hàng cho gợi ý hành động.", L(("Phân tích chi tiêu", "/SpendAnalytics"))),
                }),
            new("post", "14. Quản lý hợp đồng sau ký: điều khoản, nghĩa vụ, KPI, gia hạn, ngoại tệ", "clipboard",
                "Sau khi ký: chèn điều khoản chuẩn từ thư viện (phát hiện điều khoản bị sửa và thiếu điều khoản bắt buộc), theo dõi nghĩa vụ và KPI/SLA, nhắc quyết định gia hạn, theo dõi vị thế ngoại tệ.",
                new()
                {
                    new("Thư viện điều khoản chuẩn", "buyer", "12 điều khoản chuẩn đã được pháp chế duyệt, có mức rủi ro và cờ bắt buộc. Đổi nội dung điều khoản chuẩn thì tăng phiên bản, hợp đồng đã chèn giữ bản cũ.", L(("Thư viện điều khoản chuẩn", "/Clauses"))),
                    new("Điều khoản trong hợp đồng", "buyer", "Chèn điều khoản chuẩn vào hợp đồng; sửa nội dung bị đánh dấu khác bản chuẩn (điều khoản rủi ro cao cần pháp chế xem xét) và phải nêu lý do. Hợp đồng thiếu điều khoản bắt buộc bị cảnh báo.", ctClause == null ? new() : Doc(ctClause.Number, $"/Contracts/Manage/{ctClause.Id}", "điều khoản, nghĩa vụ & KPI")),
                    new("Nghĩa vụ & KPI / SLA", "buyer", "Theo dõi nghĩa vụ hai bên (bảo đảm thực hiện, báo cáo định kỳ, cung cấp mặt bằng…), nghĩa vụ lặp lại tự sinh kỳ kế tiếp. KPI nhập kết quả theo kỳ; kỳ không đạt cho gợi ý phạt hiển thị ở trang quyết toán.", ctKpi == null ? new() : Doc(ctKpi.Number, $"/Contracts/Manage/{ctKpi.Id}", "có KPI kỳ không đạt")),
                    new("Sổ gia hạn", "buyer; director", "Hợp đồng sắp hết hạn vào sổ gia hạn đúng ngày báo trước (đặt riêng từng hợp đồng); người phụ trách và Giám đốc nhận nhắc, ghi quyết định gia hạn / mời thầu lại / kết thúc kèm căn cứ.", L(("Hết hạn & gia hạn", "/Contracts/Renewals"), ("Thiết lập cảnh báo", "/Settings/Alerts"))),
                    new("Ngoại tệ & vị thế tỷ giá", "ketoan.tt; buyer", "Giá trị hợp đồng luôn tính VND; hợp đồng ngoại tệ khai thêm ngoại tệ, giá trị và tỷ giá khi ký. Vị thế = phần chưa thanh toán × (tỷ giá hiện tại − tỷ giá khi ký). Nhập tỷ giá theo ngày.", Join(L(("Tỷ giá & rủi ro ngoại tệ", "/ExchangeRates")), ctFx == null ? new() : Doc(ctFx.Number, $"/Contracts/Manage/{ctFx.Id}", ctFx.ForeignCurrency))),
                }),
            new("pay", "15. Hóa đơn điện tử XML, chi theo lô ngân hàng & webhook", "receipt",
                "Nhập hóa đơn từ file XML (tự điền, kiểm tra MST, chống trùng, đối chiếu 3 bên) → đề nghị thanh toán → xuất file chuyển khoản hàng loạt cho ngân hàng → ghi nhận đã chi theo lô. Webhook báo cho hệ thống ngoài.",
                new()
                {
                    new("Nhập hóa đơn từ XML", "ketoan.tt", "Trong trang tạo hóa đơn của PO, tải file XML hóa đơn điện tử: hệ thống đọc ký hiệu, số, ngày, dòng hàng, thuế, kiểm tra MST người bán (độ dài + chữ số kiểm tra) và trùng hóa đơn, ghép dòng với PO rồi đưa qua đối chiếu 3 bên. Chữ ký số KHÔNG được xác thực – tra cứu trên cổng cơ quan thuế.",
                        poXml == null ? new() : Join(Doc(poXml.Number, $"/Invoices/Create?poId={poXml.Id}", poXml.Vendor), Doc("Tải XML hóa đơn mẫu cho PO này", $"/Walkthrough/SampleInvoiceXml/{poXml.Id}", "dùng để thử nhập"))),
                    new("Chi theo lô", "ketoan.tt", "Các đề nghị đã duyệt chờ chi: chọn đề nghị, xuất CSV / Excel (nội dung chuyển khoản không dấu ≤ 140 ký tự) nạp vào ngân hàng điện tử; NCC thiếu tài khoản bị liệt kê riêng. Sau khi ngân hàng chi, ghi nhận đã chi theo lô với số chứng từ chung.", Join(L(("Chi theo lô", "/Payments/Bank")), bankPay)),
                    new("Webhook gửi ra", "admin", "Đăng ký URL nhận sự kiện (https): mỗi thao tác trên chứng từ gửi một JSON ký HMAC-SHA256; gửi lại khi lỗi, tự tạm ngưng sau 10 lần lỗi liên tiếp. Khóa ký chỉ hiện một lần. Dùng nút Gửi thử để kiểm tra đường truyền.", L(("Webhook tích hợp", "/Webhooks"))),
                }),
            new("adv", "16. Nguồn cung nâng cao: RFI / RFP, đấu giá ngược, rủi ro nhà cung cấp", "network",
                "Khảo sát thị trường (RFI) và mời đề xuất (RFP) có chấm điểm → danh sách rút gọn thành RFQ; đấu giá ngược trực tuyến cho hàng hóa chuẩn; giám sát rủi ro NCC liên tục.",
                new()
                {
                    new("RFI – khảo sát thông tin", "buyer; NCC qua cổng", "Bộ câu hỏi gửi các NCC được mời; NCC trả lời qua cổng (Chào giá → RFI / RFP). Dùng để tìm hiểu giải pháp, năng lực, giá tham khảo trước khi lập gói.", Join(sourcing.Where(s => s.Kind == SourcingKind.Rfi).Select(s => new DocLink(s.Number, $"/Sourcing/Details/{s.Id}", s.Title)).ToList(), L(("Cổng NCC – RFI / RFP", "/PortalSourcing")))),
                    new("RFP – chấm điểm & danh sách rút gọn", "buyer", "Câu hỏi có trọng số, NCC nêu giá đề xuất sơ bộ; người mua chấm từng câu 0–10, điểm tổng quy về 100, chọn danh sách rút gọn rồi chuyển thành RFQ nháp mời đúng các NCC đó.", sourcing.Where(s => s.Kind == SourcingKind.Rfp).Select(s => new DocLink(s.Number, $"/Sourcing/Details/{s.Id}", s.Title)).ToList()),
                    new("Đấu giá ngược", "buyer; NCC qua cổng", "Lập phiên (giá khởi điểm là trần, bước giá, giờ mở / đóng), mời ≥ 2 NCC. Trong phiên NCC chỉ thấy hạng và giá của mình; có giá chào sát giờ đóng thì phiên tự gia hạn. Chọn NCC trúng ghi nhận tiết kiệm = giá khởi điểm − giá trúng.", Join(auctions.Select(a => new DocLink(a.Number, $"/Auctions/Details/{a.Id}", a.Status.GetDisplayName())).ToList(), L(("Cổng NCC – Đấu giá ngược", "/PortalAuctions")))),
                    new("Rủi ro nhà cung cấp", "buyer; ketoan.tt", "Điểm 0–100 từ hồ sơ pháp lý, đánh giá hiệu quả, giao hàng trễ, mức phụ thuộc và tài chính đã xác minh. NCC tự kê khai chỉ tiêu tài chính qua cổng; bộ phận mua hàng / kế toán xác minh mới được tính. NCC lên mức Cao / Nghiêm trọng được báo.", Join(L(("Rủi ro nhà cung cấp", "/VendorRisk"), ("Cổng NCC – Chỉ tiêu tài chính", "/PortalFinancials")), riskTop == null ? new() : Doc(riskTop.Name, $"/VendorRisk/Details/{riskTop.VendorId}", $"điểm cao nhất {riskTop.Score:0.#}"))),
                }),
            new("stock", "17. Tồn kho, dự báo nhu cầu & kênh thông báo ngoài", "package",
                "Theo dõi tồn kho theo điểm đặt hàng lại (nhập từ phiếu nhận hàng), lập đề nghị bổ sung, dự báo nhu cầu theo tháng; đẩy thông báo cần xử lý sang Microsoft Teams và Zalo.",
                new()
                {
                    new("Tồn kho & đặt hàng lại", "buyer", "Bật theo dõi cho mặt hàng, đặt điểm đặt hàng lại, tồn an toàn, lô đặt. Mặt hàng chạm điểm đặt hoặc dưới tồn an toàn được tô màu; chọn rồi bấm Lập đề nghị mua bổ sung để tạo PR nháp. Xuất kho và điều chỉnh kiểm kê ghi riêng.", Join(L(("Tồn kho & đặt hàng lại", "/Inventory")), stock)),
                    new("Dự báo nhu cầu", "buyer", "Dự báo 3 tháng từ xuất kho (hoặc đơn mua hàng), tự chọn phương pháp sai số thấp nhất; điểm đặt lại và tồn an toàn đề xuất, bấm Áp dụng mới đổi chính sách. Không tính mùa vụ hay kế hoạch dự án.", L(("Dự báo nhu cầu", "/Inventory/Forecast"))),
                    new("Teams & Zalo", "admin", "Dán địa chỉ webhook Teams (Workflows) và token Zalo OA, gắn tên đăng nhập với Zalo user id; thông báo Cần xử lý / Cảnh báo được đẩy tiếp. Địa chỉ và token mã hóa khi lưu. Dùng Gửi thử trước khi bật.", L(("Kênh thông báo ngoài", "/Channels"), ("Thiết lập cảnh báo", "/Settings/Alerts"))),
                }),
            new("legal", "18. Thư viện văn bản pháp lý & lĩnh vực mua sắm", "book",
                "Tra cứu văn bản pháp lý đấu thầu có đối chiếu nguồn; lĩnh vực mua sắm theo loại hình của luật, gói hỗn hợp có nhiều lĩnh vực.",
                new()
                {
                    new("Thư viện văn bản pháp lý", "mọi người dùng; buyer cập nhật", "Tìm theo số hiệu, trích yếu, nội dung điều khoản, loại, tình trạng, lĩnh vực. Mỗi văn bản có dấu đã đối chiếu nguồn (sửa nội dung sẽ xóa dấu). Dữ liệu khởi tạo chỉ có 3 văn bản nền tảng, chưa kèm điều khoản – cần bổ sung và đối chiếu với nguồn chính thức.", Join(L(("Thư viện văn bản pháp lý", "/LegalLibrary")), lawDoc == null ? new() : Doc(lawDoc.Number, $"/LegalLibrary/Details/{lawDoc.Id}"))),
                    new("Lĩnh vực mua sắm theo luật", "admin; buyer", "Danh mục chỉ gồm Hàng hóa, Xây lắp, Dịch vụ tư vấn, Dịch vụ phi tư vấn, Hỗn hợp; loại hàng cụ thể thuộc nhóm hàng. Nguồn vốn, loại hợp đồng, tổ triển khai của gói cũng chọn từ danh mục dùng chung.", L(("Danh mục dùng chung", "/Catalogs"), ("Hàng hóa & nhóm hàng", "/Items"))),
                    new("Gói nhiều lĩnh vực", "buyer", "Chọn lĩnh vực chính (quyết định hạn mức) và các lĩnh vực khác; thời gian chuẩn bị HSDT tối thiểu theo luật lấy mức chặt nhất. Lọc gói theo bất kỳ lĩnh vực nào của gói.", multiPkg == null ? L(("Danh sách gói mua sắm", "/Packages")) : Doc(multiPkg.Number, $"/Packages/Details/{multiPkg.Id}", multiPkg.Title)),
                }),

            new("control", "19. Kiểm soát gian lận: đổi tài khoản NCC, lợi ích, phân tách nhiệm vụ, bất thường", "shield-check",
                "Chặn giả mạo tài khoản nhận tiền của NCC, ngăn người có quan hệ lợi ích xử lý chứng từ của NCC, bắt buộc phân tách các khâu xung khắc và tự phát hiện giao dịch bất thường. Cần nạp \"Nạp bổ sung luồng mở rộng\" để có đề nghị đổi tài khoản, khai báo lợi ích và tình huống bất thường mẫu.",
                new()
                {
                    new("NCC đề nghị đổi tài khoản", "NCC qua cổng (ncc1@ncc-mau.vn); buyer lập hộ", "Cổng NCC → Hồ sơ công ty → Đổi tài khoản ngân hàng: nhập ngân hàng, số tài khoản mới, đính kèm giấy xác nhận của ngân hàng. Số tài khoản trên hồ sơ không còn sửa trực tiếp; tài khoản cũ vẫn dùng cho tới khi đề nghị được duyệt.",
                        L(("Cổng NCC – hồ sơ công ty", "/Portal/Profile#bank"), ("Danh sách đề nghị (chờ xác minh)", "/VendorBankChanges?status=Requested"))),
                    new("Gọi lại xác minh", "buyer2 (khác người lập)", "Gọi tới số điện thoại đã có trong hồ sơ NCC (không dùng số trong đề nghị), ghi họ tên người nghe máy và kết quả. Người lập không tự xác minh được. Đề nghị có tài khoản trùng NCC khác được đánh dấu đỏ.",
                        L(("Đề nghị chờ xác minh", "/VendorBankChanges?status=Requested"))),
                    new("Phê duyệt có ký xác nhận", "director hoặc ketoan.tt", "Giám đốc / Kế toán (khác người lập và người xác minh) xem giấy ngân hàng, nhập lại mật khẩu để ký, duyệt hoặc từ chối. Chỉ khi duyệt, tài khoản mới được áp vào hồ sơ NCC.",
                        L(("Đề nghị chờ phê duyệt", "/VendorBankChanges?status=Verified"), ("Đã áp dụng", "/VendorBankChanges?status=Approved"))),
                    new("Tạm giữ chi sau khi đổi", "ketoan.tt", "Ở Chi theo lô, khoản chi cho NCC vừa đổi tài khoản bị tạm giữ vài ngày (cấu hình BankChangeHoldDays). Lý do hiện trong danh sách việc cần xử lý.",
                        L(("Chi theo lô", "/Payments/Bank"))),
                    new("Khai báo quan hệ lợi ích", "mọi người dùng; Quản trị, Giám đốc xem toàn bộ", "Khai báo quan hệ với NCC (người thân, cổ phần, làm việc, lợi ích tài chính). Người có khai báo bị chặn duyệt / chọn / xác minh chứng từ của NCC đó. Khi chấm thầu, thành viên tổ chuyên gia khai báo theo từng nhà thầu và tự bị loại khỏi phiếu chấm hồ sơ đó. Thử: đăng nhập buyer2 (đã khai báo với một NCC mẫu) và thử xử lý chứng từ của NCC đó.",
                        L(("Sổ khai báo lợi ích", "/ConflictInterests"), ("Xem toàn bộ (Quản trị / Giám đốc)", "/ConflictInterests?all=true"))),
                    new("Phân tách nhiệm vụ (SoD)", "admin cấu hình; director, ketoan.tt xem báo cáo", "Chọn Tắt / Cảnh báo / Chặn cho 7 quy tắc. Dữ liệu mẫu có sẵn vi phạm \"người lập PO cũng nhận hàng\". Chuyển một quy tắc sang Chặn rồi thử thao tác để thấy hệ thống từ chối; xuất báo cáo vi phạm ra Excel.",
                        L(("Ma trận & báo cáo SoD", "/Sod"), ("Chỉ quy tắc nhận hàng", "/Sod?rule=po-receive"))),
                    new("Phát hiện bất thường & rà soát", "buyer xem; director, ketoan.tt rà soát", "Hệ thống tự phát hiện: 3 PO chia nhỏ dưới ngưỡng duyệt, 2 NCC dùng chung điện thoại và tài khoản, NCC mới tạo nhận đơn lớn. Giám đốc ghi kết quả rà soát (không vi phạm / có vi phạm); dấu hiệu nghiêm trọng mới còn được báo qua thông báo nếu bật cảnh báo.",
                        L(("Phát hiện bất thường", "/Anomalies"), ("Chỉ dấu hiệu nghiêm trọng", "/Anomalies?severity=High"), ("Bật cảnh báo định kỳ", "/Settings/Alerts"))),
                }),

            new("postreceipt", "20. Sau nhận hàng: kiểm tra chất lượng, trả hàng, ghi có, khiếu nại và bảo hành", "shield-check",
                "Xử lý hàng nhận về có vấn đề: kiểm tra đầu vào, trả hàng, hóa đơn ghi có tự trừ vào thanh toán, khiếu nại NCC có CAPA và theo dõi bảo hành. Cần nạp \"Dữ liệu mẫu\" để có sẵn phiếu kiểm tra, khiếu nại và hàng có hạn bảo hành.",
                new()
                {
                    new("Kiểm tra chất lượng đầu vào", "buyer", "Mở phiếu đang chờ kiểm tra, nhập số kiểm và số lỗi từng dòng; có lỗi phải ghi lý do và đính ảnh. Phiếu Không đạt cộng điểm rủi ro cho NCC.",
                        L(("Phiếu chờ kiểm tra", "/QualityInspections?status=Pending"), ("Phiếu không đạt", "/QualityInspections?status=Failed"))),
                    new("Trả hàng cho NCC", "buyer", "Từ phiếu không đạt bấm Lập phiếu trả hàng (điền sẵn số lỗi); gửi trả và xác nhận khi NCC nhận lại – số đã nhận của PO giảm.",
                        L(("Phiếu trả hàng", "/VendorReturns"))),
                    new("Hóa đơn ghi có", "ketoan.tt", "Ghi nhận hóa đơn ghi có của NCC; kế toán khác xác nhận. Khoản ghi có tự trừ vào đề nghị thanh toán kế tiếp của NCC, kể cả đề nghị đang chờ duyệt.",
                        L(("Hóa đơn ghi có", "/CreditNotes"))),
                    new("Khiếu nại NCC và CAPA", "buyer; NCC qua cổng (ncc1@ncc-mau.vn)", "Lập khiếu nại, gửi NCC (hạn 3 / 7 / 14 ngày theo mức độ). NCC nhập nguyên nhân gốc, khắc phục, phòng ngừa trên cổng; buyer chấp nhận để đóng hoặc yêu cầu bổ sung.",
                        L(("Khiếu nại NCC", "/Complaints"), ("Cổng NCC – khiếu nại", "/PortalComplaints"))),
                    new("Theo dõi bảo hành", "buyer", "Xem hàng còn hạn / sắp hết / hết hạn bảo hành và bấm Yêu cầu bảo hành cho hàng còn hạn.",
                        L(("Theo dõi bảo hành", "/Complaints/Warranty"), ("Cảnh báo định kỳ", "/Settings/Alerts"))),
                }),

            new("finance-close", "21. Kế toán cuối kỳ: GRNI, chuyển ngân sách, khấu trừ thuế", "coins",
                "Dự phòng hàng đã nhận chưa có hóa đơn, điều chỉnh ngân sách có duyệt kèm cam kết hợp đồng, khấu trừ thuế nhà thầu nước ngoài khi duyệt thanh toán. Cần nạp \"Dữ liệu mẫu\" để có sẵn đề nghị chuyển ngân sách và NCC nước ngoài.",
                new()
                {
                    new("Báo cáo GRNI", "ketoan.tt; director xem", "Chọn ngày chốt kỳ, xem giá trị hàng đã nhận chưa có hóa đơn và tuổi nợ theo khoảng ngày; xuất Excel cho kế toán tổng hợp.",
                        L(("Hàng nhận chưa có hóa đơn", "/Grni"))),
                    new("Chuyển ngân sách", "buyer đề nghị; director / admin duyệt", "Đề nghị chuyển giữa hai dòng cùng năm kèm lý do. Người duyệt phải khác người đề nghị (Quản trị được ngoại lệ). Khi duyệt, ngân sách hai dòng được điều chỉnh.",
                        L(("Chuyển ngân sách", "/Budgets/Transfers"))),
                    new("Cam kết hợp đồng", "buyer, director", "Cột Cam kết HĐ ở bảng ngân sách: các đợt thanh toán hợp đồng chưa chi trong năm và ngân sách còn lại sau cam kết.",
                        L(("Ngân sách", "/Budgets"))),
                    new("Cấu hình khấu trừ thuế", "ketoan.tt, admin", "Xác nhận tỷ lệ GTGT / TNDN / TNCN, ngưỡng và tài khoản hạch toán (mặc định chỉ để tham khảo). Đặt diện thuế của NCC ở form NCC.",
                        L(("Khấu trừ thuế", "/WithholdingRules"))),
                    new("Duyệt thanh toán có khấu trừ", "director duyệt; ketoan.tt chi", "Mở đề nghị thanh toán của NCC nước ngoài mẫu: thấy dòng Sẽ khấu trừ khi duyệt. Sau khi duyệt, thuế được trừ khỏi số thực chi.",
                        L(("Đề nghị thanh toán chờ duyệt", "/Payments?status=Requested"))),
                }),

            new("collab-sla", "22. Cộng tác, SLA và nghiệm thu dịch vụ", "bell",
                "Bình luận có @nhắc tên và theo dõi chứng từ, việc cần làm theo vai trò, thống kê SLA duyệt và nghiệm thu dịch vụ theo hợp đồng. Cần nạp \"Dữ liệu mẫu\" và \"Kịch bản nghiệp vụ mẫu\" ở trang Dữ liệu mẫu.",
                new()
                {
                    new("Việc cần làm theo vai trò", "buyer, ketoan.tt, director", "Vào trang chủ: khối Việc cần làm liệt kê số chứng từ cần xử lý theo vai trò, bấm để mở danh sách tương ứng.",
                        L(("Trang chủ", "/"))),
                    new("Thống kê SLA", "director, admin", "Xem chứng từ chờ duyệt quá hạn và thời gian chờ trung bình, trung vị, P90 của từng bước để tìm điểm nghẽn.",
                        L(("SLA xử lý chứng từ", "/Sla"))),
                    new("Nghiệm thu dịch vụ", "buyer lập; director / admin nghiệm thu", "Mở biên bản nháp mẫu, đăng nhập người khác người lập, tích hạng mục đạt và bấm Nghiệm thu (nhập mật khẩu ký). Biên bản đã nghiệm thu cho thấy số tiền đã nghiệm thu của hợp đồng.",
                        L(("Nghiệm thu dịch vụ", "/ServiceEntries"))),
                    new("Bình luận và theo dõi", "mọi người dùng", "Ở biên bản nháp, bình luận @director rồi bấm Theo dõi; đăng nhập director để thấy thông báo, và mở Chứng từ tôi theo dõi.",
                        L(("Chứng từ tôi theo dõi", "/Collab/Watching"))),
                }),

            new("privacy-signature", "23. Dữ liệu cá nhân (NĐ 13), chữ ký số CA và xuất dữ liệu đấu thầu", "shield-check",
                "Ghi sổ và xử lý yêu cầu / sự cố dữ liệu cá nhân trong 72 giờ, xác minh chữ ký số CA trên hợp đồng, xuất gói dữ liệu gói thầu. Cần nạp \"Dữ liệu mẫu\" và \"Kịch bản nghiệp vụ mẫu\" ở trang Dữ liệu mẫu; đăng nhập admin.",
                new()
                {
                    new("Sổ hoạt động xử lý", "admin", "Rà soát các hoạt động xử lý dữ liệu cá nhân mẫu: mục đích, nhóm dữ liệu, căn cứ pháp lý, thời hạn lưu.",
                        L(("Bảo vệ dữ liệu cá nhân", "/Privacy"), ("Sổ xử lý", "/Privacy/Activities"))),
                    new("Yêu cầu của chủ thể", "admin", "Mở yêu cầu truy cập mẫu (còn khoảng 40 giờ), tải gói dữ liệu cá nhân JSON rồi bấm Hoàn thành kèm kết quả. Thử tiếp nhận một yêu cầu Xóa cho tài khoản thử để thấy chủ thể bị ẩn danh.",
                        L(("Yêu cầu của chủ thể", "/Privacy/Requests"), ("Sự đồng ý", "/Privacy/Consents"))),
                    new("Sự cố dữ liệu", "admin", "Sự cố mẫu đang chờ thông báo cơ quan chuyên trách: nhập thời điểm đã thông báo, đánh dấu đã báo chủ thể rồi đóng sự cố.",
                        L(("Sự cố dữ liệu cá nhân", "/Privacy/Breaches"))),
                    new("Chữ ký số CA", "admin cấu hình CA; buyer / director tải chữ ký", "Xem CA tin cậy mẫu và chữ ký hợp lệ trên hợp đồng mẫu đầu tiên. Tải nội dung cần ký của một hợp đồng khác, ký bằng chứng thư của bạn (ví dụ OpenSSL) rồi tải tệp .p7s lên; sửa nội dung rồi mở lại để thấy cảnh báo.",
                        L(("CA tin cậy", "/CaSignatures/Trust"), ("Chữ ký đã lưu", "/CaSignatures"), ("Hợp đồng", "/Contracts"))),
                    new("Xuất dữ liệu đấu thầu", "buyer, director", "Xem cột kiểm tra dữ liệu (khai mã số thuế pháp nhân để đủ điều kiện) và tải gói JSON / XML của một gói thầu.",
                        L(("Xuất dữ liệu e-GP", "/Egp"))),
                }),

            new("cash-kraljic-rfx", "24. Dòng tiền, ma trận Kraljic và mẫu RFx", "wallet",
                "Xem dòng tiền chi và hóa đơn nên trả sớm, phân loại nhóm hàng theo Kraljic, dùng mẫu RFx. Cần nạp \"Dữ liệu mẫu\" và \"Kịch bản nghiệp vụ mẫu\" ở trang Dữ liệu mẫu.",
                new()
                {
                    new("Dòng tiền chi", "ketoan.tt, director", "Xem dự báo chi theo tuần (hóa đơn, đề nghị thanh toán, đợt hợp đồng) và hóa đơn nên trả sớm: nhà cung cấp mẫu có điều khoản như 2/10 net 30, hệ thống tính lợi suất quy năm so với chi phí vốn.",
                        L(("Dòng tiền chi & chiết khấu sớm", "/CashFlow"), ("Hóa đơn", "/Invoices"))),
                    new("Điều khoản chiết khấu", "ketoan.tt", "Mở form nhà cung cấp để đặt chiết khấu mặc định; mở một hóa đơn chưa thanh toán để đặt điều khoản riêng, rồi lập đề nghị thanh toán với ô Hưởng chiết khấu: thực chi giảm và đề nghị phải chi trước hạn hưởng (thử ghi nhận chi sau hạn để thấy bị chặn, hoặc Bỏ chiết khấu).",
                        L(("Nhà cung cấp", "/Vendors"), ("Thiết lập chi phí vốn (admin)", "/Settings/Workflow"))),
                    new("Ma trận Kraljic", "buyer, director", "Xem nhóm hàng rơi vào ô nào và vì sao; điều chỉnh một nhóm sang ô khác kèm lý do rồi bỏ điều chỉnh.",
                        L(("Ma trận Kraljic", "/Kraljic"))),
                    new("Mẫu RFx", "buyer", "Xem 3 mẫu có sẵn (RFI / RFQ / RFP), nhân bản một mẫu và sửa; mở form tạo RFQ và dùng ô Chèn từ mẫu RFx để đưa câu hỏi vào yêu cầu.",
                        L(("Mẫu RFx", "/RfxTemplates"), ("Tạo RFQ", "/Rfqs/Create"))),
                }),

            new("go-live", "25. Đưa vào vận hành: nhập Excel, bàn giao, bút toán, công nợ NCC, mật khẩu", "database",
                "Thử các chức năng đưa hệ thống vào dùng thật. Cần nạp \"Dữ liệu mẫu\" và \"Kịch bản nghiệp vụ mẫu\" ở trang Dữ liệu mẫu. Các bước nhập Excel nên làm trên môi trường thử và xóa bản ghi thử sau đó.",
                new()
                {
                    new("Nhập Excel – nhà cung cấp, hàng hóa", "buyer", "Mở Nhập dữ liệu từ Excel, tải file mẫu nhà cung cấp, điền thêm vài dòng (cố ý để sai mã số thuế một dòng và trùng một mã số thuế có sẵn), bấm Kiểm tra và đọc kết quả từng dòng; thử Nhập khi còn lỗi (không ghi gì) rồi chọn Bỏ qua dòng lỗi. Làm tương tự với hàng hóa và tồn kho đầu kỳ.",
                        L(("Nhập dữ liệu từ Excel", "/DataImport"), ("Nhà cung cấp", "/Vendors"), ("Tồn kho", "/Inventory"))),
                    new("Nhập Excel – chuỗi hợp đồng", "admin hoặc director", "Theo thứ tự: hợp đồng (thử thêm cột phạt chậm giao, thu hồi tạm ứng, trạng thái Đã thanh lý cho một hợp đồng cũ) → mốc thanh toán (cố ý để tổng vượt 100%) → bảo lãnh tạm ứng → điều khoản phạt → công thức điều chỉnh giá → kỳ điều chỉnh giá (xem hệ số và tiền tính tự động) → nghĩa vụ → KPI và kết quả đo → nghiệm thu dịch vụ → đơn hàng đang mở. Mở màn hình Quản lý hợp đồng kiểm tra từng phần; người mua hàng (buyer) không thấy các ô hợp đồng, đơn hàng, kỳ điều chỉnh giá, nghiệm thu.",
                        L(("Nhập dữ liệu từ Excel", "/DataImport"), ("Hợp đồng", "/Contracts"), ("Nghiệm thu dịch vụ", "/ServiceEntries"), ("Đơn mua hàng", "/PurchaseOrders"))),
                    new("Danh sách nhiều trang và xuất Excel", "mọi vai trò", "Mở danh sách có nhiều dòng (Nhà cung cấp, PO, Hóa đơn…), đổi số dòng / trang, lọc rồi bấm Xuất toàn bộ kết quả lọc: trang tự tải file Excel đủ mọi dòng khớp (tối đa 5.000) rồi quay lại đúng trang.",
                        L(("Nhà cung cấp", "/Vendors"), ("Đơn mua hàng", "/PurchaseOrders"), ("Hóa đơn", "/Invoices"))),
                    new("Bàn giao công việc", "admin", "Mở Bàn giao công việc, chọn buyer2: xem số gói, PO còn mở; chuyển một nhóm sang buyer rồi xem thông báo của buyer. Khóa một tài khoản thử trong Phân quyền người dùng để thấy phiên bị ngắt.",
                        L(("Bàn giao công việc", "/Handover"), ("Phân quyền người dùng", "/Users"))),
                    new("Mật khẩu: chính sách, hết hạn, buộc đổi", "mọi vai trò; admin", "Thử đổi mật khẩu thành Password2027, rồi thành một chuỗi ngắn, rồi thành tên đăng nhập kèm vài số: xem từng lỗi của chính sách; cuối cùng đặt một mật khẩu mạnh. Với admin: ở Bảo mật đăng nhập đặt số ngày hết hạn mật khẩu và thử Bắt mọi người dùng khác đổi mật khẩu ngay (người dùng khác sẽ bị chuyển tới trang đổi mật khẩu); khi đặt mật khẩu cho một người ở form người dùng, người đó cũng bị buộc đổi ở lần đăng nhập tới.",
                        L(("Đổi mật khẩu", "/Account/ChangePassword"), ("Bảo mật đăng nhập (admin)", "/Settings/Security"), ("Phân quyền người dùng (admin)", "/Users"))),
                    new("Xuất bút toán", "ketoan.tt", "Chọn kỳ có dữ liệu mẫu, Xem trước, mở khối Tài khoản kế toán để ánh xạ nhóm hàng VPP sang 6422, Chốt & tải CSV; bấm Xuất lần nữa để thấy chứng từ không bị xuất trùng; tải lại đợt cũ.",
                        L(("Xuất bút toán kế toán", "/Accounting"))),
                    new("Công nợ nhà cung cấp và đặt lại mật khẩu NCC", "NCC mẫu (ncc1@ncc-mau.vn, mật khẩu Abc@123); buyer", "Đăng nhập cổng nhà cung cấp, mở Công nợ & thanh toán: xem hóa đơn quá hạn, khoản đã chi và hóa đơn ghi có. Với buyer: mở chi tiết một nhà cung cấp → Tài khoản cổng → Đặt lại mật khẩu cho một tài khoản thử, ghi lại mật khẩu tạm (chỉ hiện một lần), đăng nhập cổng bằng mật khẩu đó và đổi mật khẩu theo yêu cầu. Chỉ làm với tài khoản thử, không dùng ncc1 nếu còn cần mật khẩu mẫu.",
                        L(("Cổng nhà cung cấp", "/PortalAccount/Login"), ("Nhà cung cấp", "/Vendors"))),
                }),

            new("glossary", "26. Từ viết tắt & quy trình: tra cứu và tự chỉnh nội dung", "book",
                "Tra cứu nghĩa các từ viết tắt dùng trong hệ thống và các bước dùng; quản trị bổ sung thuật ngữ riêng của công ty, xem lịch sử thay đổi và khôi phục.",
                new()
                {
                    new("Tra cứu", "mọi vai trò", "Mở Từ viết tắt & quy trình (menu tài khoản hoặc Thiết lập): gõ \"bao gia\" vào ô tìm kiếm (không cần gõ dấu), lọc theo nhóm, mở Cách dùng trong hệ thống của một thuật ngữ rồi bấm nút mở thẳng chức năng. Sang tab Quy trình, bấm mã màu xanh ở một bước để nhảy tới giải thích của thuật ngữ đó.",
                        L(("Từ viết tắt & quy trình", "/Glossary"))),
                    new("Thêm thuật ngữ riêng", "admin", "Bấm Chỉnh nội dung trang này → Thêm thuật ngữ: nhập từ viết tắt riêng của công ty, nhóm mới, các bước và liên kết (thử nhập //evil.com sẽ bị từ chối, chỉ nhận đường dẫn nội bộ dạng /PurchaseOrders). Đăng nhập vai trò khác để xem thuật ngữ vừa thêm.",
                        L(("Thiết lập từ viết tắt", "/Glossary/Manage"), ("Từ viết tắt & quy trình", "/Glossary"))),
                    new("Sửa, ẩn và khôi phục", "admin", "Sửa ý nghĩa của PO, ẩn PR, thêm một quy trình riêng với bước dạng «Nội dung | MÃ»; rồi dùng Khôi phục để đưa mục có sẵn về bản gốc.",
                        L(("Thiết lập từ viết tắt", "/Glossary/Manage"))),
                    new("Lịch sử thay đổi", "admin", "Mở Lịch sử thay đổi: xem ai sửa gì lúc nào, bấm Xem chi tiết để đọc bảng Trước – Sau, rồi Khôi phục về trước một thay đổi (kể cả hoàn tác việc ẩn hoặc xóa). Việc khôi phục cũng được ghi vào lịch sử.",
                        L(("Lịch sử thay đổi", "/Glossary/History"))),
                }),
            new("dashboard", "27. Dashboard widget: tự sắp xếp trang chủ", "layout",
                "Mỗi người chọn số liệu cần theo dõi ở trang chủ; quản trị đặt bố cục mặc định cho từng vai trò.",
                new()
                {
                    new("Tùy chỉnh của cá nhân", "buyer", "Bấm Tùy chỉnh Dashboard: xóa Top nhà cung cấp, đặt biểu đồ chi tiêu 12 tháng rộng 12/12, kéo Đơn hàng đang chờ giao lên đầu, rồi Lưu bố cục.",
                        L(("Tùy chỉnh Dashboard", "/?edit=true"))),
                    new("Lưu một báo cáo chia sẻ", "buyer", "Ở Báo cáo động chọn nguồn dữ liệu, đặt tên, tick Chia sẻ và lưu.",
                        L(("Báo cáo động", "/ReportBuilder/Designer"))),
                    new("Đưa báo cáo lên Dashboard", "buyer", "Thêm widget Báo cáo đã lưu, chọn báo cáo vừa lưu, dạng thanh ngang, đặt tiêu đề rồi Lưu bố cục.",
                        L(("Tùy chỉnh Dashboard", "/?edit=true"))),
                    new("Mặc định theo vai trò", "admin", "Ở chế độ tùy chỉnh bấm vai trò Người đề nghị, bỏ ô RFQ đang nhận báo giá và lưu; đăng nhập requester để thấy bố cục mới. Người đã tự tùy chỉnh chỉ đổi theo khi tick Áp dụng cả cho người đã tự tùy chỉnh. Xong thì Về mặc định.",
                        L(("Mặc định cho Người đề nghị", "/?role=Requester"))),
                }),
            new("mobile", "28. Duyệt trên điện thoại", "layout",
                "Đề nghị lập trên web được trưởng bộ phận duyệt từ ứng dụng điện thoại, có ký bằng mật khẩu.",
                new()
                {
                    new("Lập đề nghị trên web", "requester", "Lập một đề nghị mua hàng và gửi duyệt.", L(("Tạo đề nghị", "/PurchaseRequests/Create"))),
                    new("Duyệt trên điện thoại", "approver", "Mở ứng dụng (thư mục mobile/, chạy theo mobile/README.md), đăng nhập approver, vào Chờ duyệt, mở đề nghị, bấm Duyệt và nhập mật khẩu.", L(("Chờ tôi duyệt (đối chiếu trên web)", "/Approvals"))),
                    new("Theo dõi kết quả", "requester", "Trên web hoặc ứng dụng: đề nghị đã đổi trạng thái, lịch sử có ý kiến duyệt và chữ ký; có thông báo.", L(("Đề nghị mua hàng", "/PurchaseRequests"))),
                }),
        };

        var accounts = await _db.Users.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Role).ThenBy(x => x.Username)
            .Select(x => new Account(x.Username, x.FullName, x.Role, x.Department)).ToListAsync();
        ViewBag.Accounts = accounts;
        ViewBag.SampleLoaded = await _db.PurchaseRequests.AnyAsync(x => x.Number.StartsWith(P));
        ViewData["Title"] = "Kịch bản nghiệp vụ";
        return View(flows);
    }
    /// <summary>File XML hóa đơn điện tử mẫu (cấu trúc HDon/DLHDon) cho một PO đã nhận hàng – để thử chức năng nhập hóa đơn từ XML. Không có chữ ký số.</summary>
    public async Task<IActionResult> SampleInvoiceXml(int id)
    {
        var po = await _db.PurchaseOrders.AsNoTracking().Include(p => p.Vendor).Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == id);
        if (po == null || po.Vendor == null) return NotFound();
        var lines = po.Lines.Where(l => l.ReceivedQuantity > 0).OrderBy(l => l.SortOrder).ToList();
        if (lines.Count == 0) return NotFound();
        decimal sub = lines.Sum(l => Math.Round(l.ReceivedQuantity * l.UnitPrice)), vat = Math.Round(sub * 0.1m);
        string N(decimal v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        var doc = new System.Xml.Linq.XDocument(new System.Xml.Linq.XDeclaration("1.0", "UTF-8", null),
            new System.Xml.Linq.XElement("HDon", new System.Xml.Linq.XElement("DLHDon",
                new System.Xml.Linq.XElement("TTChung", new System.Xml.Linq.XElement("PBan", "2.0.0"), new System.Xml.Linq.XElement("THDon", "Hóa đơn giá trị gia tăng"), new System.Xml.Linq.XElement("KHMSHDon", "1"),
                    new System.Xml.Linq.XElement("KHHDon", "C26TMT"), new System.Xml.Linq.XElement("SHDon", (9_000_000 + po.Id).ToString()), new System.Xml.Linq.XElement("NLap", DateTime.Today.ToString("yyyy-MM-dd")), new System.Xml.Linq.XElement("DVTTe", "VND")),
                new System.Xml.Linq.XElement("NDHDon",
                    new System.Xml.Linq.XElement("NBan", new System.Xml.Linq.XElement("Ten", po.Vendor.Name), new System.Xml.Linq.XElement("MST", TaxCode.Normalize(po.Vendor.TaxCode))),
                    new System.Xml.Linq.XElement("NMua", new System.Xml.Linq.XElement("Ten", "Công ty mua hàng"), new System.Xml.Linq.XElement("MST", "0100109106")),
                    new System.Xml.Linq.XElement("DSHHDVu", lines.Select(l => new System.Xml.Linq.XElement("HHDVu", new System.Xml.Linq.XElement("TChat", "1"), new System.Xml.Linq.XElement("THHDVu", l.Description),
                        new System.Xml.Linq.XElement("DVTinh", l.Unit ?? ""), new System.Xml.Linq.XElement("SLuong", N(l.ReceivedQuantity)), new System.Xml.Linq.XElement("DGia", N(l.UnitPrice)),
                        new System.Xml.Linq.XElement("ThTien", N(Math.Round(l.ReceivedQuantity * l.UnitPrice))), new System.Xml.Linq.XElement("TSuat", "10%")))),
                    new System.Xml.Linq.XElement("TToan", new System.Xml.Linq.XElement("TgTCThue", N(sub)), new System.Xml.Linq.XElement("TgTThue", N(vat)), new System.Xml.Linq.XElement("TgTTTBSo", N(sub + vat)))))));
        var bytes = System.Text.Encoding.UTF8.GetBytes(doc.Declaration + "\n" + doc.ToString());
        return File(bytes, "application/xml", $"hoa-don-mau-{po.Number}.xml");
    }
}

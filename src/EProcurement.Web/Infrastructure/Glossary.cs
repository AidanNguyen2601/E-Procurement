namespace EProcurement.Web.Infrastructure;

/// <summary>Một từ viết tắt / thuật ngữ: nghĩa đầy đủ, ý nghĩa và các bước dùng trong hệ thống</summary>
public record GlossaryTerm(string Abbr, string Group, string Full, string English, string Meaning, string[] Steps, string? Url = null, string? UrlLabel = null)
{
    /// <summary>Mã dùng làm neo (#pr, #po…)</summary>
    public string Key => Slug(Abbr);
    public static string Slug(string s) => new string(s.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
}

/// <summary>Một quy trình nối các thuật ngữ thành chuỗi bước (mỗi bước có mã thuật ngữ để bấm xem giải thích)</summary>
public record GlossaryProcess(string Key, string Title, string When, (string Step, string? Term)[] Steps, string? Note = null);

/// <summary>Từ điển từ viết tắt và quy trình sử dụng, hiển thị ở trang «Từ viết tắt &amp; quy trình»</summary>
public static class Glossary
{
    public const string G1 = "Chứng từ mua sắm", G2 = "Chọn nhà cung cấp & đấu thầu", G3 = "Hợp đồng & nghiệm thu", G4 = "Tài chính & thuế",
        G5 = "Nhà cung cấp & rủi ro", G6 = "Kiểm soát & tuân thủ", G7 = "Báo cáo & phân tích", G8 = "Hệ thống & bảo mật";
    public static readonly string[] Groups = { G1, G2, G3, G4, G5, G6, G7, G8 };

    private static string[] S(params string[] s) => s;

    public static readonly IReadOnlyList<GlossaryTerm> Terms = new GlossaryTerm[]
    {
        // ---- Chứng từ mua sắm
        new("PR", G1, "Đề nghị mua hàng", "Purchase Request", "Phiếu người dùng lập để xin mua hàng hóa / dịch vụ; là điểm bắt đầu của hầu hết các quy trình mua.",
            S("Người đề nghị mở **Yêu cầu mua sắm → Tạo**, nhập nội dung, ngày cần, các dòng hàng và bấm **Lưu & gửi duyệt**.", "Trưởng bộ phận duyệt cấp 1; vượt ngưỡng thì lên Ban Giám đốc duyệt cấp 2.", "Khi đã duyệt, bộ phận Mua hàng mở PR để lập RFQ, chỉ định thầu hoặc PO."), "/PurchaseRequests", "Mở đề nghị mua hàng"),
        new("RFQ", G1, "Yêu cầu báo giá", "Request For Quotation", "Gửi yêu cầu cho nhiều nhà cung cấp báo giá cùng một danh mục hàng để so sánh và chọn.",
            S("Mua hàng lập RFQ từ PR đã duyệt, chọn các NCC được mời và hạn nộp.", "NCC nộp báo giá qua cổng (hoặc mua hàng nhập hộ); đến hạn thì **mở báo giá**.", "So sánh, đề xuất NCC trúng, Giám đốc duyệt, rồi chuyển thành PO."), "/Rfqs", "Mở RFQ"),
        new("PO", G1, "Đơn mua hàng", "Purchase Order", "Cam kết mua chính thức gửi cho nhà cung cấp: hàng, số lượng, giá, ngày giao, điều khoản thanh toán.",
            S("Mua hàng lập PO (từ PR, RFQ trúng, hợp đồng hoặc chỉ định thầu) rồi gửi duyệt.", "Sau khi duyệt, **phát hành** cho NCC; NCC xác nhận hoặc từ chối trên cổng.", "Theo dõi giao nhận bằng GRN; PO chuyển sang Đã nhận khi nhận đủ."), "/PurchaseOrders", "Mở PO"),
        new("GRN", G1, "Phiếu nhận hàng", "Goods Receipt Note", "Chứng từ ghi số lượng hàng thực nhận theo PO (còn gọi là GR); là căn cứ để đối chiếu hóa đơn và thanh toán.",
            S("Kho / người nhận mở PO đã phát hành, bấm lập phiếu nhận và nhập số lượng thực nhận.", "Hàng bắt buộc kiểm tra chất lượng sẽ chờ QC trước khi nhập kho.", "Hàng nhận thiếu hoặc hỏng thì lập phiếu trả hàng hoặc khiếu nại."), "/GoodsReceipts", "Mở giao nhận hàng"),
        new("QC", G1, "Kiểm tra chất lượng", "Quality Control / Inspection", "Kiểm hàng khi nhận theo tiêu chí; hàng không đạt không được nhập kho / thanh toán đủ.",
            S("Mặt hàng được đánh dấu **kiểm tra chất lượng khi nhận** trong danh mục hàng hóa.", "Người kiểm ghi kết quả đạt / không đạt từng dòng.", "Không đạt: trả hàng cho NCC hoặc mở khiếu nại / CAPA."), "/QualityInspections", "Mở kiểm tra chất lượng"),
        new("GRNI", G1, "Hàng nhận chưa có hóa đơn", "Goods Received Not Invoiced", "Giá trị hàng đã nhận nhưng NCC chưa gửi hóa đơn; kế toán dùng để trích trước công nợ cuối kỳ.",
            S("Mở **Báo cáo → Hàng nhận chưa có hóa đơn (GRNI)**.", "Xem theo NCC / PO và số ngày tồn.", "Nhắc NCC gửi hóa đơn hoặc trích trước chi phí khi khóa sổ."), "/Grni", "Mở báo cáo GRNI"),
        new("HĐ", G1, "Hợp đồng / Hóa đơn", "Contract / Invoice", "Tùy ngữ cảnh: **hợp đồng** (ở mục Hợp đồng) hoặc **hóa đơn** (ở mục Hóa đơn, kèm số hóa đơn và ký hiệu của NCC).",
            S("Hợp đồng: mở **Hợp đồng mua sắm**.", "Hóa đơn: mở **Hóa đơn** và nhập từ XML hoặc nhập tay theo PO."), "/Invoices", "Mở hóa đơn"),
        new("BOQ", G1, "Bảng khối lượng", "Bill Of Quantities", "Bảng hạng mục – khối lượng – đơn giá dùng cho gói xây lắp / dịch vụ nhiều hạng mục; nền để nghiệm thu theo khối lượng.",
            S("Trong gói, mở **BOQ**, nhập từng hạng mục hoặc nhập từ Excel (có phiên bản).", "NCC chào đơn giá theo BOQ khi dự thầu.", "Nghiệm thu theo khối lượng thực hiện rồi lập đề nghị thanh toán."), "/Packages", "Mở gói mua sắm"),
        new("ĐVT", G1, "Đơn vị tính", "Unit of measure", "Đơn vị đếm của hàng: cái, ram, bộ, tháng… Có trong danh mục dùng chung.", S("Chọn ĐVT khi tạo mặt hàng hoặc nhập dòng PR / PO.", "Khi nhập Excel, cột Đơn vị tính là bắt buộc."), "/Catalogs", "Mở danh mục dùng chung"),

        // ---- Chọn NCC & đấu thầu
        new("RFI", G2, "Yêu cầu cung cấp thông tin", "Request For Information", "Hỏi thị trường để biết ai cung cấp được gì trước khi mua; chưa phải báo giá.",
            S("Mua hàng tạo đợt RFI ở **Nguồn cung nâng cao**, soạn câu hỏi (có thể chèn từ mẫu RFx).", "NCC trả lời qua cổng.", "Từ kết quả, chuyển thành RFQ hoặc RFP."), "/Sourcing", "Mở RFI / RFP"),
        new("RFP", G2, "Yêu cầu đề xuất", "Request For Proposal", "Mời NCC đề xuất giải pháp và giá khi chưa xác định rõ cấu hình; chấm điểm theo tiêu chí có trọng số.",
            S("Tạo đợt RFP, đặt tiêu chí và trọng số (tổng 100).", "NCC nộp đề xuất; hội đồng chấm điểm.", "Chọn đề xuất tốt nhất rồi lập hợp đồng / PO."), "/Sourcing", "Mở RFI / RFP"),
        new("RFx", G2, "Nhóm RFI / RFQ / RFP", "RFx", "Cách gọi chung ba loại yêu cầu; thư viện **Mẫu RFx** giúp soạn một lần dùng nhiều lần.",
            S("Mở **Mẫu RFx**, thêm mẫu có sẵn hoặc tạo mẫu.", "Ở form RFQ / gói thầu, dùng ô **Chèn từ mẫu RFx**."), "/RfxTemplates", "Mở mẫu RFx"),
        new("LCNT", G2, "Lựa chọn nhà thầu", "Contractor selection", "Toàn bộ quá trình chọn nhà thầu theo Luật Đấu thầu: lập kế hoạch, mời thầu, đánh giá, thẩm định, phê duyệt kết quả.",
            S("Lập **Kế hoạch lựa chọn NCC** gồm các gói.", "Với từng gói thực hiện theo hình thức phù hợp (đấu thầu, chào giá cạnh tranh, chỉ định thầu…).", "Thẩm định và duyệt kết quả rồi ký hợp đồng."), "/SelectionPlans", "Mở kế hoạch lựa chọn NCC"),
        new("KHLCNT", G2, "Kế hoạch lựa chọn nhà thầu", "Procurement plan", "Văn bản tập hợp các gói thầu sẽ thực hiện, hình thức và thời gian; được duyệt trước khi tổ chức lựa chọn.",
            S("Mua hàng tạo kế hoạch, thêm gói, **gửi duyệt**.", "Ban Giám đốc duyệt; gói trong kế hoạch mới được tổ chức đấu thầu."), "/SelectionPlans", "Mở kế hoạch"),
        new("HSMT", G2, "Hồ sơ mời thầu", "Bidding documents", "Bộ hồ sơ nêu yêu cầu kỹ thuật, tài chính, tiêu chí đánh giá để nhà thầu lập hồ sơ dự thầu. (Với chào giá cạnh tranh gọi là HSYC – hồ sơ yêu cầu.)",
            S("Trong gói thầu, soạn yêu cầu, tiêu chí đánh giá, thời điểm đóng thầu.", "Gói được duyệt kế hoạch rồi **đăng thông báo mời thầu**."), "/Tenders", "Mở gói thầu"),
        new("HSDT", G2, "Hồ sơ dự thầu", "Bid", "Hồ sơ nhà thầu nộp để tham gia gói thầu (kỹ thuật + giá). Với chào giá gọi là HSCG – hồ sơ chào giá.",
            S("NCC nộp qua cổng trước thời điểm đóng thầu; có thể rút trước hạn.", "Đến hạn, hội đồng **mở thầu**, đánh giá theo tiêu chí và xếp hạng."), "/Tenders", "Mở gói thầu"),
        new("HSCG", G2, "Hồ sơ chào giá", "Quotation file", "Hồ sơ báo giá trong hình thức chào giá cạnh tranh hoặc chỉ định thầu rút gọn.", S("Mua hàng gửi yêu cầu chào giá.", "NCC nộp HSCG; hệ thống đánh giá theo bộ tiêu chí rồi đề xuất."), "/DirectAwards", "Mở chỉ định thầu"),
        new("TBMT", G2, "Thông báo mời thầu", "Invitation notice", "Thông báo công khai gói thầu để nhà thầu biết và đăng ký tham gia.", S("Sau khi kế hoạch / HSMT được duyệt, bấm đăng thông báo.", "NCC xem ở mục thông báo trên cổng và nộp HSDT."), "/Tenders", "Mở gói thầu"),
        new("e-GP", G2, "Hệ thống mạng đấu thầu quốc gia", "e-Government Procurement", "Cổng đấu thầu điện tử quốc gia. Hệ thống xuất dữ liệu gói thầu dạng JSON / XML **nội bộ** để đối chiếu, chưa phải định dạng chính thức.",
            S("Khai mã số thuế pháp nhân đủ điều kiện.", "Mở **Xuất dữ liệu đấu thầu**, xem cột kiểm tra rồi tải gói dữ liệu."), "/Egp", "Mở xuất e-GP"),
        new("Đấu giá ngược", G2, "Đấu giá ngược", "Reverse auction", "Các NCC hạ giá liên tiếp trong khung giờ; giá thấp nhất dẫn đầu.", S("Mua hàng tạo phiên, đặt giá khởi điểm, bước giá, thời gian.", "NCC trả giá trên cổng; kết thúc thì chọn NCC thắng."), "/Auctions", "Mở đấu giá"),
        new("Kraljic", G2, "Ma trận Kraljic", "Kraljic matrix", "Phân nhóm hàng theo tác động chi tiêu và rủi ro nguồn cung thành Chiến lược, Đòn bẩy, Nút thắt, Thường quy để chọn chiến lược mua.",
            S("Mở **Ma trận Kraljic**, chọn kỳ.", "Xem ô của từng nhóm; điều chỉnh kèm lý do nếu cần."), "/Kraljic", "Mở ma trận Kraljic"),

        // ---- Hợp đồng & nghiệm thu
        new("HĐ khung", G3, "Hợp đồng khung", "Framework agreement", "Hợp đồng nguyên tắc với giá / điều khoản cố định, mỗi lần mua phát hành một PO theo hợp đồng.", S("Ký hợp đồng khung với hạn mức.", "Mở **Mua theo hợp đồng khung** để tạo PO theo giá đã chốt."), "/Ordering", "Mở mua theo hợp đồng khung"),
        new("Phụ lục", G3, "Phụ lục / điều chỉnh hợp đồng", "Amendment", "Văn bản sửa giá, thời hạn, khối lượng của hợp đồng đang hiệu lực; có duyệt và lưu lịch sử.", S("Mở hợp đồng → **Điều chỉnh**.", "Gửi duyệt; sau duyệt giá trị hợp đồng cập nhật."), "/Contracts", "Mở hợp đồng"),
        new("Nghiệm thu", G3, "Biên bản nghiệm thu", "Acceptance", "Xác nhận khối lượng / dịch vụ đã hoàn thành đạt yêu cầu; căn cứ để thanh toán theo đợt hoặc theo khối lượng.", S("Dịch vụ: lập **Nghiệm thu dịch vụ**; xây lắp: nghiệm thu theo BOQ.", "Người có thẩm quyền xác nhận.", "Chỉ sau đó mới đề nghị thanh toán đợt (nếu bật yêu cầu nghiệm thu)."), "/ServiceEntries", "Mở nghiệm thu dịch vụ"),
        new("Tạm ứng", G3, "Tạm ứng hợp đồng", "Advance payment", "Khoản trả trước cho NCC; được **khấu trừ dần** vào các lần thanh toán sau.", S("Đề nghị thanh toán loại Tạm ứng theo hợp đồng.", "Các đợt sau hệ thống tự trừ phần tạm ứng theo tỷ lệ."), "/Payments", "Mở thanh toán"),
        new("Giữ lại bảo hành", G3, "Giữ lại bảo hành", "Retention", "Một tỷ lệ tiền chưa trả cho tới hết thời gian bảo hành, tránh rủi ro chất lượng.", S("Đặt tỷ lệ giữ lại trong hợp đồng.", "Khi hết bảo hành, lập đề nghị **Hoàn trả tiền giữ lại**."), "/Contracts", "Mở hợp đồng"),
        new("CAPA", G3, "Hành động khắc phục & phòng ngừa", "Corrective And Preventive Action", "Yêu cầu NCC nêu nguyên nhân và cách khắc phục khi giao hàng lỗi; theo dõi đến khi đóng.", S("Từ khiếu nại / QC không đạt, tạo yêu cầu CAPA.", "NCC phản hồi trên cổng; bên mua xác nhận và đóng."), "/Complaints", "Mở khiếu nại & bảo hành"),

        // ---- Tài chính & thuế
        new("UNC", G4, "Ủy nhiệm chi", "Payment order", "Lệnh chuyển tiền qua ngân hàng; số UNC ghi vào đề nghị thanh toán khi đánh dấu **Đã chi**.", S("Kế toán đánh dấu đề nghị Đã chi và nhập số UNC, ngày chi.", "Có thể xuất file lô chuyển tiền cho ngân hàng."), "/Payments", "Mở thanh toán"),
        new("3-way match", G4, "Đối chiếu ba bên", "Three-way matching", "So khớp **PO – phiếu nhận hàng (GRN) – hóa đơn** về số lượng và giá trước khi trả tiền.", S("Nhập hóa đơn theo PO.", "Hệ thống tự đối chiếu: **Khớp** thì được đề nghị thanh toán; **Ngoại lệ** thì xử lý (chấp nhận có lý do hoặc từ chối)."), "/Invoices", "Mở hóa đơn"),
        new("GTGT / VAT", G4, "Thuế giá trị gia tăng", "Value-added tax", "Thuế trên hóa đơn mua hàng (thường 8–10%); phần tiền hàng và thuế được tách riêng trên hóa đơn và bút toán.", S("Thuế suất theo PO / hóa đơn.", "Bút toán xuất: Nợ hàng + Nợ GTGT đầu vào / Có phải trả."), "/Accounting", "Mở xuất bút toán"),
        new("FCT", G4, "Thuế nhà thầu nước ngoài", "Foreign Contractor Tax", "Bên mua khấu trừ GTGT và TNDN của nhà thầu nước ngoài khi thanh toán.", S("Kế toán đặt **diện thuế** của NCC là Nhà thầu nước ngoài.", "Khi duyệt đề nghị thanh toán hệ thống tự khấu trừ theo bảng tỷ lệ."), "/WithholdingRules", "Mở khấu trừ thuế"),
        new("TNDN / CIT", G4, "Thuế thu nhập doanh nghiệp", "Corporate Income Tax", "Một phần của thuế nhà thầu khấu trừ khi trả cho nhà thầu nước ngoài.", S("Tỷ lệ cấu hình ở **Khấu trừ thuế**; kế toán thuế xác nhận."), "/WithholdingRules", "Mở khấu trừ thuế"),
        new("TNCN / PIT", G4, "Thuế thu nhập cá nhân", "Personal Income Tax", "Khấu trừ khi trả cho cá nhân kinh doanh theo quy định.", S("Đặt diện thuế NCC là cá nhân.", "Hệ thống khấu trừ khi duyệt đề nghị thanh toán."), "/WithholdingRules", "Mở khấu trừ thuế"),
        new("MST", G4, "Mã số thuế", "Tax code", "10 số (hoặc 13 số cho đơn vị phụ thuộc); định danh duy nhất của NCC trong hệ thống.", S("Nhập ở form NCC; hệ thống kiểm tra định dạng và không cho trùng.", "Nhập Excel: MST bị Excel bỏ số 0 đầu sẽ tự bù."), "/Vendors", "Mở nhà cung cấp"),
        new("Hóa đơn ghi có", G4, "Hóa đơn điều chỉnh giảm", "Credit note", "Hóa đơn NCC phát hành để giảm trừ (trả hàng, giảm giá); trừ vào lần thanh toán tiếp theo.", S("Lập khi trả hàng hoặc NCC giảm giá.", "Xác nhận rồi khi lập đề nghị thanh toán hệ thống trừ phần ghi có."), "/CreditNotes", "Mở hóa đơn ghi có"),
        new("Chiết khấu TT sớm", G4, "Chiết khấu thanh toán sớm", "Early-payment discount", "Giảm giá nếu trả trước hạn, ví dụ **2/10 net 30**: giảm 2% nếu trả trong 10 ngày, hạn thường 30 ngày.", S("Kế toán đặt điều khoản ở NCC hoặc từng hóa đơn.", "Xem **Dòng tiền chi** để biết hóa đơn nào nên trả sớm (so lợi suất năm với chi phí vốn).", "Khi lập đề nghị thanh toán, chọn Hưởng chiết khấu."), "/CashFlow", "Mở dòng tiền chi"),
        new("TK Nợ / TK Có", G4, "Tài khoản kế toán Nợ / Có", "Debit / Credit account", "Hai vế của bút toán. Xuất bút toán lập dạng cặp Nợ – Có, tài khoản mặc định theo Thông tư 200 (do kế toán trưởng xác nhận).", S("Mở **Xuất bút toán kế toán**, kiểm tra tài khoản ở khối bên phải.", "Chốt đợt để tải Excel / CSV."), "/Accounting", "Mở xuất bút toán"),
        new("Ngân sách", G4, "Ngân sách năm", "Budget", "Hạn mức chi của phòng ban theo nhóm hàng trong năm; PR / PO bị kiểm tra so với ngân sách còn lại.", S("Quản trị / Giám đốc nhập ngân sách (có thể nhập Excel).", "Cần chuyển giữa các dòng thì lập **chuyển ngân sách** để duyệt."), "/Budgets", "Mở ngân sách"),

        // ---- NCC & rủi ro
        new("NCC", G5, "Nhà cung cấp", "Vendor / Supplier", "Doanh nghiệp bán hàng / dịch vụ cho công ty. Có hồ sơ pháp lý, nhóm hàng, điều khoản thanh toán, điểm đánh giá.", S("Mua hàng tạo NCC hoặc NCC tự đăng ký trên cổng.", "Thẩm định hồ sơ rồi **Phê duyệt** để NCC được tham gia báo giá / nhận PO."), "/Vendors", "Mở nhà cung cấp"),
        new("Sơ tuyển", G5, "Sơ tuyển nhà cung cấp", "Prequalification", "Đợt xét năng lực NCC theo nhóm hàng trước khi cho phép tham gia chào giá.", S("Tạo đợt sơ tuyển theo nhóm hàng và tiêu chí.", "NCC nộp hồ sơ; hội đồng chấm; Giám đốc duyệt danh sách đạt."), "/Prequalifications", "Mở sơ tuyển"),
        new("Rủi ro NCC", G5, "Điểm rủi ro nhà cung cấp", "Vendor risk score", "Điểm tổng hợp từ tài chính, giao hàng, chất lượng, hồ sơ pháp lý; cảnh báo NCC có vấn đề.", S("Mở **Rủi ro nhà cung cấp** xem điểm và lịch sử.", "NCC kê khai chỉ tiêu tài chính trên cổng; mua hàng xác minh."), "/VendorRisk", "Mở rủi ro NCC"),
        new("KPI", G5, "Chỉ tiêu hiệu quả", "Key Performance Indicator", "Chỉ tiêu đo kết quả, ví dụ tỷ lệ giao đúng hạn của NCC hoặc thời gian xử lý duyệt.", S("Đánh giá NCC sau mỗi PO theo tiêu chí.", "Xem KPI hợp đồng ở chi tiết hợp đồng."), "/SupplierEvaluations", "Mở đánh giá NCC"),
        new("Cổng NCC", G5, "Cổng nhà cung cấp", "Vendor portal", "Trang riêng để NCC tự đăng ký, cập nhật hồ sơ, báo giá, dự thầu, xác nhận PO, gửi hóa đơn, xem công nợ.", S("NCC đăng ký tại trang đăng nhập cổng.", "Mua hàng xác nhận tài khoản mới (với NCC đã có).", "NCC dùng menu: đơn hàng, công nợ, chào giá, gói thầu…"), "/PortalAccount/Login", "Mở cổng NCC"),

        // ---- Kiểm soát & tuân thủ
        new("SoD", G6, "Phân tách nhiệm vụ", "Segregation of Duties", "Một người không được làm hai bước xung khắc (ví dụ vừa tạo vừa duyệt cùng PO).", S("Quản trị đặt chế độ Cảnh báo hoặc Chặn.", "Xem **Phân tách nhiệm vụ (SoD)** để biết vi phạm."), "/Sod", "Mở SoD"),
        new("COI", G6, "Xung đột lợi ích", "Conflict of interest", "Người dùng khai báo quan hệ với NCC; hệ thống chặn họ xử lý chứng từ của NCC đó.", S("Mở **Khai báo lợi ích** và khai NCC liên quan.", "Quản trị / mua hàng xem danh sách khai báo."), "/ConflictInterests", "Mở khai báo lợi ích"),
        new("SLA", G6, "Thời hạn xử lý theo cam kết", "Service Level Agreement", "Số giờ tối đa mỗi bước duyệt; chứng từ chờ quá hạn bị tính quá SLA. Mặc định 48 giờ, đổi ở Thiết lập → Quy trình.", S("Mở **SLA xử lý chứng từ** xem bước nào chậm.", "Quản trị chỉnh số giờ ở thiết lập quy trình."), "/Sla", "Mở SLA"),
        new("NĐ 13", G6, "Nghị định 13 về bảo vệ dữ liệu cá nhân", "Personal data protection decree", "Quy định xử lý dữ liệu cá nhân; hệ thống có sổ xử lý, sự đồng ý, yêu cầu của chủ thể trong 72 giờ, sự cố, ẩn danh.", S("Quản trị ghi nhận hoạt động xử lý và đồng ý.", "Yêu cầu của chủ thể được theo dõi hạn 72 giờ."), "/Privacy", "Mở bảo vệ dữ liệu"),
        new("CA", G6, "Chứng thực chữ ký số", "Certificate Authority", "Tổ chức cấp chứng thư số; hệ thống xác minh chữ ký CMS trên tài liệu theo danh sách **CA tin cậy** (chưa kiểm tra CRL / OCSP).", S("Quản trị nhập chứng thư CA tin cậy.", "Đính kèm tài liệu đã ký; hệ thống xác minh và lưu."), "/CaSignatures/Trust", "Mở CA tin cậy"),
        new("Nhật ký", G6, "Nhật ký thay đổi dữ liệu", "Audit trail", "Ghi ai đổi gì, khi nào trên các bản ghi; dùng để truy vết.", S("Mở **Nhật ký thay đổi dữ liệu**, lọc theo đối tượng, người, ngày."), "/Audit", "Mở nhật ký"),

        // ---- Báo cáo & phân tích
        new("ABC", G7, "Phân loại ABC (Pareto)", "ABC / Pareto analysis", "Chia nhóm hàng / NCC thành A (chi nhiều nhất, ~80% tổng chi), B, C để tập trung quản lý.", S("Mở **Phân tích chi tiêu**.", "Nhóm A là ứng viên đàm phán hợp đồng khung."), "/SpendAnalytics", "Mở phân tích chi tiêu"),
        new("Savings", G7, "Tiết kiệm", "Cost savings", "Chênh lệch giữa dự toán / giá tham chiếu và giá mua thực tế.", S("Mở **Theo dõi tiết kiệm** xem theo gói / người / kỳ."), "/Savings", "Mở theo dõi tiết kiệm"),
        new("Dòng tiền", G7, "Dòng tiền chi", "Cash outflow forecast", "Dự báo tiền sẽ phải chi theo tuần từ hóa đơn, đề nghị thanh toán, đợt hợp đồng.", S("Mở **Dòng tiền chi & chiết khấu sớm**."), "/CashFlow", "Mở dòng tiền chi"),

        // ---- Hệ thống & bảo mật
        new("ERP", G8, "Phần mềm quản trị nguồn lực", "Enterprise Resource Planning", "Phần mềm kế toán / quản trị của công ty. E-Procurement trao đổi dữ liệu bằng API và webhook.", S("Quản trị tạo API key ở **Tích hợp ERP (API)**.", "Hệ thống ERP gọi API đọc chứng từ hoặc nhận webhook."), "/Integrations", "Mở tích hợp ERP"),
        new("API", G8, "Giao diện lập trình ứng dụng", "Application Programming Interface", "Cổng để phần mềm khác đọc dữ liệu mua sắm có xác thực bằng khóa.", S("Tạo khóa, xem tài liệu endpoint và thử gọi."), "/Integrations", "Mở tích hợp ERP"),
        new("2FA", G8, "Xác thực hai lớp", "Two-factor authentication", "Ngoài mật khẩu cần mã từ ứng dụng xác thực trên điện thoại.", S("Mở **Bảo mật** của tài khoản, quét mã QR bằng ứng dụng xác thực.", "Lưu mã dự phòng; lần đăng nhập sau nhập mã 6 số."), "/Account/Security", "Mở bảo mật tài khoản"),
        new("SSO", G8, "Đăng nhập một lần", "Single Sign-On", "Đăng nhập bằng tài khoản của công ty (OpenID Connect) thay vì mật khẩu riêng; bật bằng cấu hình.", S("Quản trị cấu hình SSO trong thiết lập máy chủ.", "Người dùng bấm nút đăng nhập SSO ở trang đăng nhập."), "/Account/Login", "Mở đăng nhập"),
        new("Pháp nhân", G8, "Pháp nhân của tập đoàn", "Legal entity / Company", "Mỗi công ty thành viên có dữ liệu riêng; người dùng chọn pháp nhân đang làm việc, tài khoản cấp tập đoàn xem hợp nhất.", S("Quản trị tạo pháp nhân và gán người dùng.", "Chuyển pháp nhân ở thanh trên cùng."), "/LegalEntities", "Mở pháp nhân"),
        new("Webhook", G8, "Thông báo sự kiện tự động", "Webhook", "Hệ thống gửi một yêu cầu HTTP tới địa chỉ bạn đặt mỗi khi có sự kiện (PO phát hành, thanh toán…).", S("Quản trị khai báo địa chỉ và sự kiện ở **Webhook tích hợp**."), "/Webhooks", "Mở webhook"),
    };

    public static readonly IReadOnlyList<GlossaryProcess> Processes = new GlossaryProcess[]
    {
        new("p2p", "Mua sắm thông thường: từ nhu cầu đến thanh toán", "Mua hàng hóa / dịch vụ giá trị vừa và nhỏ, không phải đấu thầu.",
            new (string, string?)[] { ("Người đề nghị lập PR và gửi duyệt", "PR"), ("Trưởng bộ phận (và Giám đốc nếu vượt ngưỡng) duyệt", "PR"), ("Mua hàng lập RFQ gửi nhiều NCC", "RFQ"), ("So sánh báo giá, duyệt NCC trúng", "RFQ"),
                ("Lập và phát hành PO", "PO"), ("Nhận hàng, lập GRN", "GRN"), ("Kiểm tra chất lượng nếu bắt buộc", "QC"), ("NCC gửi hóa đơn; đối chiếu PO – GRN – hóa đơn", "3-way match"),
                ("Kế toán đề nghị thanh toán, khấu trừ thuế, trừ chiết khấu / ghi có", "FCT"), ("Chi tiền theo UNC", "UNC"), ("Xuất bút toán sang phần mềm kế toán", "TK Nợ / TK Có") },
            "Hàng nhận chưa có hóa đơn xem ở báo cáo GRNI."),
        new("tender", "Đấu thầu theo kế hoạch lựa chọn nhà thầu", "Gói giá trị lớn hoặc bắt buộc đấu thầu.",
            new (string, string?)[] { ("Lập kế hoạch LCNT và duyệt", "KHLCNT"), ("Soạn HSMT, tiêu chí đánh giá", "HSMT"), ("Đăng thông báo mời thầu", "TBMT"), ("NCC nộp HSDT trước hạn", "HSDT"), ("Mở thầu, đánh giá, xếp hạng", "HSDT"),
                ("Thẩm định kết quả và duyệt", "LCNT"), ("Ký hợp đồng", "HĐ"), ("Xuất dữ liệu đối chiếu e-GP nếu cần", "e-GP") },
            "Với giá trị nhỏ có thể dùng chào giá cạnh tranh (HSYC / HSCG) hoặc chỉ định thầu."),
        new("contract", "Thực hiện hợp đồng: tạm ứng, nghiệm thu, thanh toán, bảo hành", "Hợp đồng có nhiều đợt hoặc dịch vụ kéo dài.",
            new (string, string?)[] { ("Ký hợp đồng, đặt các đợt thanh toán", "HĐ"), ("Thanh toán tạm ứng", "Tạm ứng"), ("Nghiệm thu từng đợt / khối lượng", "Nghiệm thu"), ("Đề nghị thanh toán: tự trừ tạm ứng, giữ lại bảo hành", "Giữ lại bảo hành"),
                ("Phụ lục khi đổi giá, thời hạn", "Phụ lục"), ("Hết bảo hành: hoàn trả tiền giữ lại", "Giữ lại bảo hành") }),
        new("vendor", "Đưa một nhà cung cấp mới vào làm việc", "Có NCC mới hoặc nhập danh sách NCC có sẵn.",
            new (string, string?)[] { ("NCC tự đăng ký trên cổng hoặc mua hàng nhập / nhập từ Excel", "Cổng NCC"), ("Kiểm tra MST và hồ sơ pháp lý", "MST"), ("Sơ tuyển theo nhóm hàng", "Sơ tuyển"), ("Phê duyệt NCC", "NCC"),
                ("Sau mỗi PO đánh giá theo KPI", "KPI"), ("Theo dõi điểm rủi ro", "Rủi ro NCC") }),
        new("payment", "Thanh toán an toàn và đúng hạn", "Kế toán xử lý hóa đơn đến khi chi tiền.",
            new (string, string?)[] { ("Hóa đơn khớp ba bên", "3-way match"), ("Đặt điều khoản chiết khấu nếu có", "Chiết khấu TT sớm"), ("Lập đề nghị thanh toán; hệ thống trừ phạt, tạm ứng, ghi có, giữ lại", "Hóa đơn ghi có"),
                ("Khấu trừ thuế theo diện thuế NCC", "FCT"), ("Giám đốc duyệt; chi theo UNC", "UNC"), ("Chốt đợt bút toán", "TK Nợ / TK Có") }),
    };

    /// <summary>Mã hóa HTML rồi đổi **chữ** thành chữ đậm (an toàn: nội dung đã được mã hóa trước)</summary>
    public static string Rich(string s)
    {
        var enc = (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&#39;");
        var parts = enc.Split("**");
        var sb = new System.Text.StringBuilder();
        for (var i = 0; i < parts.Length; i++) sb.Append(i % 2 == 1 && i < parts.Length - 1 ? "<b>" + parts[i] + "</b>" : (i % 2 == 1 ? "**" + parts[i] : parts[i]));
        return sb.ToString();
    }

    /// <summary>Lỗi dữ liệu từ điển (để kiểm thử): trùng mã, thiếu nội dung, liên kết sai</summary>
    public static List<string> Validate()
    {
        var errs = new List<string>();
        foreach (var d in Terms.GroupBy(t => t.Key).Where(g => g.Count() > 1)) errs.Add("Trùng mã: " + d.Key);
        foreach (var t in Terms)
        {
            if (!Groups.Contains(t.Group)) errs.Add(t.Abbr + ": nhóm lạ");
            if (string.IsNullOrWhiteSpace(t.Meaning) || t.Steps.Length == 0 || string.IsNullOrWhiteSpace(t.Full)) errs.Add(t.Abbr + ": thiếu nội dung");
            if (t.Url != null && !t.Url.StartsWith('/')) errs.Add(t.Abbr + ": liên kết phải bắt đầu bằng /");
        }
        var keys = Terms.Select(t => t.Abbr).ToHashSet();
        foreach (var p in Processes) foreach (var (step, term) in p.Steps) if (term != null && !keys.Contains(term)) errs.Add($"{p.Key}: bước «{step}» trỏ tới thuật ngữ không có: {term}");
        return errs;
    }
}

namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch: chi phí mua hàng, sổ tài sản, hóa đơn thay thế / điều chỉnh, đọc hóa đơn PDF / ảnh, báo cáo tồn kho theo kho</summary>
    private static Dictionary<string, string> Ext32() => new(StringComparer.Ordinal)
    {
        // chi phí mua hàng
        ["Chi phí mua hàng"] = "Landed costs", ["Chi phí mua hàng & tài sản"] = "Landed costs & assets", ["Chi phí mua hàng {0}"] = "Landed cost {0}", ["Chi phí mua hàng – {0}"] = "Landed cost – {0}",
        ["Chi phí phân bổ"] = "Allocated cost", ["Cách phân bổ"] = "Allocation method", ["Loại chi phí"] = "Cost type", ["Ngày chứng từ"] = "Document date", ["Số hóa đơn chi phí"] = "Cost invoice number",
        ["Số tiền (trước VAT)"] = "Amount (before VAT)", ["Đơn vị cung cấp dịch vụ"] = "Service provider", ["Nhà cung cấp dịch vụ (trong danh mục)"] = "Service provider (in vendor list)",
        ["Không có trong danh mục, ghi tên bên cạnh"] = "Not in the list, type the name alongside", ["Ví dụ: Công ty vận tải ABC"] = "E.g. ABC Transport Co.",
        ["Ghi nhận & phân bổ"] = "Record & allocate", ["Phân bổ vào giá vốn"] = "Allocation to cost", ["Giá trị hàng"] = "Goods value", ["Đơn giá nhập"] = "Receipt unit cost",
        ["Đơn giá sau phân bổ"] = "Unit cost after allocation", ["Hủy chi phí"] = "Cancel cost", ["Hủy chi phí này? Giá vốn hàng sẽ tính lại không có khoản này."] = "Cancel this cost? Stock cost will be recalculated without it.",
        ["Xem phiếu nhận"] = "View receipt", ["Chưa có chi phí mua hàng."] = "No landed costs yet.", ["Chưa xuất"] = "Not exported", ["Đã xuất"] = "Exported", ["Đã xuất bút toán"] = "Journal exported",
        ["ĐÃ HỦY"] = "CANCELLED", ["Phiếu nhận:"] = "Receipt:", ["Ngày nhận:"] = "Received on:",
        ["Chi phí vận chuyển, bảo hiểm, thuế nhập khẩu… của một lô hàng được phân bổ vào giá vốn các dòng của phiếu nhận (theo giá trị hoặc số lượng). Lập từ nút \"Chi phí mua hàng\" ở chi tiết phiếu nhận."] =
            "Freight, insurance, import duty… of a shipment are allocated to the cost of the receipt's lines (by value or quantity). Create one from the \"Landed costs\" button on the receipt.",
        ["Số tiền trước VAT được chia cho các dòng trên và cộng vào giá trị tồn kho tại ngày chứng từ (giá vốn bình quân tăng). Hàng đã xuất hết trước ngày đó thì phần chi phí không vào tồn – kế toán đưa vào chi phí."] =
            "The amount before VAT is split across the lines above and added to stock value on the document date (the moving average cost rises). If the goods were all issued before that date the cost does not go into stock – the accountant expenses it.",
        ["Chứng từ đã xuất bút toán kế toán – không hủy được; lập bút toán điều chỉnh ở phần mềm kế toán."] = "The document was exported to accounting – it cannot be cancelled; post an adjusting entry in the accounting software.",
        ["Đã ghi nhận {0} và phân bổ vào {1} dòng hàng."] = "Recorded {0} and allocated it to {1} lines.",
        ["Đã có chi phí mua hàng phân bổ vào phiếu nhận này – hủy chi phí trước."] = "Landed costs are allocated to this receipt – cancel them first.",
        ["Vận chuyển"] = "Freight", ["Bảo hiểm"] = "Insurance", ["Thuế nhập khẩu"] = "Import duty", ["Phí hải quan / bốc xếp"] = "Customs / handling fees",
        ["Theo giá trị hàng"] = "By goods value", ["Theo số lượng"] = "By quantity",
        ["Nhập số tiền chi phí lớn hơn 0."] = "Enter a cost amount greater than 0.", ["Thuế GTGT không được âm."] = "VAT cannot be negative.",
        ["Thuế GTGT lớn hơn số tiền chi phí – kiểm tra lại."] = "VAT is larger than the cost amount – check again.", ["Ngày chứng từ không được ở tương lai."] = "The document date cannot be in the future.",
        ["Ngày chứng từ chi phí không được trước ngày nhận hàng."] = "The cost date cannot be before the receipt date.",
        ["Chọn nhà cung cấp dịch vụ hoặc ghi tên đơn vị cung cấp."] = "Choose a service vendor or type the provider's name.", ["Phiếu nhận không có dòng hàng đạt để phân bổ."] = "The receipt has no accepted lines to allocate to.",

        // sổ tài sản
        ["Tài sản & công cụ dụng cụ"] = "Assets & tools", ["Tài sản {0}"] = "Asset {0}", ["Tài sản & khấu hao"] = "Assets & depreciation", ["Tài sản cố định"] = "Fixed asset", ["Công cụ dụng cụ"] = "Tool / small equipment",
        ["Ghi tăng tài sản"] = "Record asset", ["Ghi tăng tài sản từ phiếu nhận"] = "Record assets from a receipt", ["Ghi tăng"] = "Record", ["Ghi tăng từ phiếu nhận hàng"] = "Recorded from a goods receipt",
        ["Đã ghi tăng"] = "Recorded", ["tài sản"] = "assets", ["Mã tài sản"] = "Asset code", ["Tên tài sản"] = "Asset name", ["Số serial"] = "Serial number", ["Phòng ban sử dụng"] = "Using department",
        ["Người giữ"] = "Holder", ["Vị trí"] = "Location", ["Nguyên giá"] = "Cost", ["Nguyên giá (mỗi tài sản)"] = "Cost (each asset)", ["Giá trị còn lại"] = "Net book value", ["Hao mòn lũy kế"] = "Accumulated depreciation",
        ["Khấu hao"] = "Depreciation", ["Mỗi tháng"] = "Per month", ["Bắt đầu khấu hao"] = "Depreciation start", ["Thời gian sử dụng (tháng)"] = "Useful life (months)", ["Ngày ghi tăng"] = "Acquired on",
        ["Số lượng tạo"] = "Number to create", ["Số serial (mỗi dòng một số, gán lần lượt)"] = "Serial numbers (one per line, assigned in order)", ["Còn chưa ghi tăng:"] = "Not yet recorded:",
        ["Nguyên giá một đơn vị = đơn giá nhập + chi phí mua hàng đã phân bổ."] = "Cost per unit = receipt unit cost + allocated landed cost.",
        ["Tài sản mới ở tình trạng \"Trong kho / chưa giao\"; bàn giao cho người dùng ở trang chi tiết. Khấu hao tính đủ tháng từ tháng bắt đầu khấu hao."] =
            "New assets start as \"In storage / not handed over\"; hand them over on the detail page. Depreciation counts whole months from the start month.",
        ["Ghi tăng tài sản từ nút \"Ghi tăng tài sản\" trên dòng hàng của phiếu nhận (nguyên giá gồm cả chi phí mua hàng đã phân bổ) hoặc nhập tay. Khấu hao / phân bổ đường thẳng theo tháng."] =
            "Record assets with the \"Record asset\" button on a receipt line (cost includes allocated landed costs) or by hand. Straight-line monthly depreciation.",
        ["Mọi loại"] = "All types", ["Mã, tên, serial"] = "Code, name, serial", ["Chưa có tài sản."] = "No assets yet.", ["Bàn giao / thu hồi"] = "Hand over / take back", ["Sửa thông tin"] = "Edit details",
        ["Thu hồi về kho"] = "Take back to storage", ["Báo hỏng"] = "Report broken", ["Sửa xong"] = "Repaired", ["Ngày thanh lý"] = "Disposal date", ["Giá trị thu hồi"] = "Proceeds",
        ["Lý do / quyết định thanh lý"] = "Reason / disposal decision", ["Thanh lý tài sản này? Không hoàn tác được."] = "Dispose of this asset? This cannot be undone.", ["Thao tác"] = "Action",
        ["Ghi chú (biên bản bàn giao số…)"] = "Note (handover record no.…)", ["Đã khấu hao {0}/{1} tháng (tính đến hết tháng này)."] = "Depreciated {0}/{1} months (through the end of this month).",
        ["Đã ghi tăng {0}."] = "Recorded {0}.", ["Đã ghi tăng {0} tài sản ({1} → {2})."] = "Recorded {0} assets ({1} → {2}).", ["Đã ghi nhận: {0}."] = "Recorded: {0}.",
        ["Dòng hàng này đã ghi tăng đủ tài sản."] = "All units of this line are already recorded as assets.", ["Đã ghi tăng tài sản từ phiếu nhận này."] = "Assets were recorded from this receipt.",
        ["Trong kho / chưa giao"] = "In storage / not handed over", ["Hỏng / chờ sửa"] = "Broken / awaiting repair",
        ["Nhập tên tài sản."] = "Enter the asset name.", ["Nguyên giá phải lớn hơn 0."] = "Cost must be greater than 0.", ["Thời gian sử dụng từ 1 đến 600 tháng."] = "Useful life must be 1 to 600 months.",
        ["Ngày ghi tăng không được ở tương lai."] = "The acquisition date cannot be in the future.", ["Ngày bắt đầu khấu hao không được trước ngày ghi tăng."] = "Depreciation cannot start before the acquisition date.",
        ["Số tài sản tạo mỗi lần từ 1 đến {0}."] = "Create 1 to {0} assets at a time.", ["Dòng hàng chỉ còn {0} đơn vị chưa ghi tăng."] = "Only {0} units of this line are not yet recorded.",
        ["Tài sản đã thanh lý – không sửa được."] = "The asset is disposed – it cannot be edited.", ["Nhập tên và thời gian sử dụng từ 1 đến 600 tháng."] = "Enter a name and a useful life of 1 to 600 months.",
        ["Ngày không được trước ngày ghi tăng."] = "The date cannot be before the acquisition date.", ["Giá trị thu hồi không được âm."] = "Proceeds cannot be negative.",
        ["Tài sản đã thanh lý."] = "The asset is disposed.", ["Tài sản đang hỏng – ghi nhận sửa xong trước khi bàn giao."] = "The asset is broken – record the repair before handing it over.",
        ["Chọn người nhận hoặc phòng ban nhận."] = "Choose the receiving person or department.", ["Tài sản đang ở kho."] = "The asset is already in storage.",
        ["Tài sản đã được báo hỏng."] = "The asset is already reported broken.", ["Tài sản không ở tình trạng hỏng."] = "The asset is not broken.", ["Thao tác không hợp lệ."] = "Invalid action.",
        ["Số tài sản"] = "Assets", ["đang sử dụng"] = "in use", ["Khấu hao trong kỳ"] = "Depreciation in period", ["đến cuối kỳ"] = "at period end",
        ["Khấu hao theo phòng ban"] = "Depreciation by department", ["Theo loại"] = "By type", ["Danh sách tài sản"] = "Asset list", ["(chưa giao phòng ban)"] = "(no department)",
        ["Kế toán hạch toán khấu hao trong kỳ vào chi phí của phòng ban sử dụng (TSCĐ: Có 214; công cụ dụng cụ: Có 242)."] = "Post the period's depreciation to the using department's expense (fixed assets: credit 214; tools: credit 242).",
        ["Nguyên giá, khấu hao trong kỳ, hao mòn lũy kế và giá trị còn lại của tài sản cố định / công cụ dụng cụ theo phòng ban."] = "Cost, period depreciation, accumulated depreciation and net book value of fixed assets / tools by department.",

        // hóa đơn thay thế / điều chỉnh
        ["Bị thay thế bởi hóa đơn {0} {1} ({2})."] = "Replaced by invoice {0} {1} ({2}).", ["Thay thế hóa đơn {0} {1} ({2})."] = "Replaces invoice {0} {1} ({2}).",
        ["Hóa đơn gốc {0} {1} thuộc đơn hàng khác."] = "Original invoice {0} {1} belongs to another order.",
        ["Hóa đơn gốc {0} {1} đã đề nghị thanh toán – không tự thay thế được; hủy đề nghị thanh toán hoặc xử lý tay."] = "Original invoice {0} {1} already has a payment request – it cannot be replaced automatically; cancel the payment request or handle it by hand.",
        ["Không tìm thấy hóa đơn gốc {0} {1} của nhà cung cấp – ghi nhận hóa đơn gốc trước."] = "Original invoice {0} {1} of this vendor was not found – record the original first.",
        ["Hóa đơn {0} cho hóa đơn {1} {2} – không tìm thấy hóa đơn gốc của nhà cung cấp; ghi nhận hóa đơn gốc trước."] = "{0} invoice for {1} {2} – the vendor's original invoice was not found; record the original first.",
        ["Hóa đơn thay thế cho {0} {1} – không thấy hóa đơn gốc trong hệ thống, ghi nhận như hóa đơn thường."] = "Replacement for {0} {1} – the original is not in the system, recorded as a normal invoice.",
        ["Hóa đơn thay thế {0} ({1} {2}): xác nhận sẽ chuyển hóa đơn cũ sang Từ chối."] = "Replacement for {0} ({1} {2}): confirming will mark the old invoice Rejected.",
        ["Hóa đơn điều chỉnh giảm cho {0}: xác nhận sẽ mở phiếu ghi nhận hóa đơn ghi có đã điền sẵn."] = "Decrease adjustment for {0}: confirming opens a prefilled credit note.",
        ["Hóa đơn điều chỉnh tăng cho {0}: lập hóa đơn điều chỉnh tăng theo chênh lệch giá của đơn hàng."] = "Increase adjustment for {0}: creates a price increase invoice against the order's price difference.",
        ["Hóa đơn điều chỉnh giảm (đọc từ XML)"] = "Decrease adjustment invoice (read from XML)", ["thay thế"] = "replacement", ["điều chỉnh giảm"] = "decrease adjustment", ["điều chỉnh tăng"] = "increase adjustment",
        ["Tạo hóa đơn điều chỉnh tăng"] = "Create increase adjustment invoice",
        ["Tệp là hóa đơn điều chỉnh giảm cho hóa đơn {0} {1}: kế toán ghi nhận thành hóa đơn ghi có (Hóa đơn → Nhận hóa đơn → Nhập từ file XML)."] = "The file is a decrease adjustment for invoice {0} {1}: the accountant records it as a credit note (Invoices → Receive invoice → Import from XML file).",
        ["Tệp là hóa đơn điều chỉnh tăng – nhập ở mục hóa đơn điều chỉnh tăng của đơn hàng hoặc để trống số hóa đơn."] = "The file is an increase adjustment – enter it under the order's price increase invoice or leave the invoice number blank.",
        ["Tệp không phải hóa đơn điều chỉnh (thiếu thông tin hóa đơn liên quan)."] = "The file is not an adjustment invoice (no related invoice information).",

        // đọc hóa đơn PDF / ảnh
        ["Đọc hóa đơn PDF / ảnh"] = "Read PDF / image invoice", ["Đọc tự động"] = "Read automatically", ["Đính kèm sẵn: {0}"] = "Already attached: {0}",
        ["Dùng cho hóa đơn không có tệp XML. Tệp được gửi tới dịch vụ AI (Anthropic) để đọc; số liệu chỉ điền sẵn, người dùng kiểm tra rồi mới lưu."] = "For invoices without an XML file. The file is sent to an AI service (Anthropic) to read; figures are only prefilled and you check them before saving.",
        ["Số liệu dưới đây được đọc tự động từ tệp {0} – kiểm tra kỹ với hóa đơn trước khi lưu."] = "The figures below were read automatically from {0} – check them carefully against the invoice before saving.",
        ["Chưa bật đọc hóa đơn tự động."] = "Automatic invoice reading is not enabled.", ["Chọn tệp hóa đơn PDF hoặc ảnh."] = "Choose a PDF or image invoice file.", ["Tệp quá lớn."] = "The file is too large.",
        ["Chỉ đọc được tệp PDF, JPG hoặc PNG."] = "Only PDF, JPG or PNG files can be read.", ["Tệp rỗng hoặc lớn hơn 20 MB."] = "The file is empty or larger than 20 MB.",
        ["Dịch vụ AI từ chối đọc tệp này."] = "The AI service declined to read this file.", ["Hóa đơn quá dài để đọc tự động – nhập tay."] = "The invoice is too long to read automatically – enter it by hand.",
        ["Dịch vụ AI đang quá tải – thử lại sau ít phút."] = "The AI service is busy – try again in a few minutes.", ["Khóa API của dịch vụ AI không hợp lệ – báo quản trị hệ thống."] = "The AI service API key is invalid – tell the system administrator.",
        ["Dịch vụ AI báo lỗi – nhập hóa đơn bằng tay."] = "The AI service returned an error – enter the invoice by hand.", ["Không kết nối được dịch vụ AI – nhập hóa đơn bằng tay."] = "Could not reach the AI service – enter the invoice by hand.",
        ["Dịch vụ AI không trả lời kịp – nhập hóa đơn bằng tay."] = "The AI service did not answer in time – enter the invoice by hand.", ["Không đọc được kết quả của dịch vụ AI."] = "Could not read the AI service's result.",
        ["Tệp không phải hóa đơn."] = "The file is not an invoice.", ["Không đọc được số liệu nào trên tệp – nhập tay."] = "No figures could be read from the file – enter them by hand.",
        ["Dòng \"{0}\" trên hóa đơn chưa ghép được với dòng đơn hàng – nhập tay."] = "Invoice line \"{0}\" could not be matched to an order line – enter it by hand.",
        ["Không đọc được số hóa đơn."] = "Could not read the invoice number.", ["Không đọc được ngày hóa đơn – đang để ngày hôm nay."] = "Could not read the invoice date – today's date is used.",
        ["MST người bán đọc được ({0}) khác MST của nhà cung cấp ({1}) – kiểm tra đúng hóa đơn của NCC này."] = "The seller tax code read ({0}) differs from the vendor's ({1}) – check it is this vendor's invoice.",
        ["Tổng các dòng ({0}) khác cộng tiền hàng đọc được ({1})."] = "The line total ({0}) differs from the goods amount read ({1}).",

        // báo cáo tồn kho theo kho, nhập liệu khác
        ["Tính cả kiểm kê thiếu và trả NCC"] = "Count stocktake shortages and vendor returns", ["Tiêu hao gồm cả kiểm kê thiếu và trả nhà cung cấp"] = "Consumption includes stocktake shortages and vendor returns",
        ["Hóa đơn điều chỉnh {0} của NCC này đã được ghi nhận."] = "Adjustment invoice {0} of this vendor is already recorded.", ["Nhập số hóa đơn điều chỉnh của NCC."] = "Enter the vendor's adjustment invoice number.",
        ["Loại khác: ghi rõ lý do."] = "Type Other: state the reason.", ["Phiếu trả hàng chưa được NCC xác nhận hoặc không thuộc PO này."] = "The return is not confirmed by the vendor or does not belong to this PO.",
        ["Đã ghi nhận {0} – chờ xác nhận."] = "Recorded {0} – awaiting confirmation.", ["Kiểm tra chất lượng:"] = "Quality inspection:", ["Bảo hành đến"] = "Warranty until",
        ["Chứng từ không lập được bút toán (bị bỏ qua, xử lý rồi xuất đợt sau):"] = "Documents that could not be journalised (skipped – fix them and export in a later batch):",
        ["Ghi chú đợt (tùy chọn)"] = "Batch note (optional)", ["GTGT nhà thầu"] = "Contractor VAT", ["TNDN nhà thầu"] = "Contractor CIT", ["TNCN"] = "PIT",
        ["Chỉ xem trước 300 dòng đầu; file xuất có đủ {0} dòng."] = "Previewing the first 300 lines only; the export file has all {0} lines.",
        ["Mặc định theo hệ thống tài khoản Thông tư 200; kế toán trưởng cần xác nhận lại các tài khoản này trước khi dùng."] = "Defaults follow the Circular 200 chart of accounts; the chief accountant should confirm these accounts before use.",
        ["Tài khoản theo nhóm hàng (mỗi dòng: MÃ NHÓM=TÀI KHOẢN, ví dụ VPP=6422)"] = "Accounts by item category (one per line: CATEGORY CODE=ACCOUNT, e.g. VPP=6422)",
        ["Đã trừ {0} vào {1}: thực chi còn {2} đ."] = "Deducted {0} from {1}: net payment {2} đ.", ["Đã xác nhận {0}. Khoản này tự trừ vào đề nghị thanh toán hóa đơn kế tiếp của NCC."] = "Confirmed {0}. It is deducted automatically from the vendor's next invoice payment request.",
        ["Lập bút toán dạng cặp Nợ / Có từ chứng từ chưa xuất: hóa đơn mua vào (đã khớp), chi tiền (đã chi), hóa đơn ghi có (đã xác nhận). Mỗi đợt chốt sẽ đánh dấu chứng từ nên không bị xuất trùng; có thể tải lại đợt cũ. File cần ánh xạ cột khi nhập vào phần mềm kế toán – hệ thống chưa kiểm thử với MISA, Fast hay SAP cụ thể."] =
            "Builds debit / credit pairs from documents not yet exported: purchase invoices (matched), payments (paid), credit notes (confirmed). Each committed batch marks its documents so they are not exported twice; past batches can be downloaded again. Map the columns when importing into your accounting software – not tested against MISA, Fast or SAP specifically.",
        ["-- bỏ qua dòng này --"] = "-- skip this line --", ["PO"] = "PO", ["SL"] = "Qty"
    };
}

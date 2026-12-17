namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch: điểm đặt theo kho, xuất theo lô, cấp phát trên điện thoại, chữ ký số hóa đơn XML</summary>
    private static Dictionary<string, string> Ext28() => new(StringComparer.Ordinal)
    {
        ["2 lần điểm đặt"] = "2 × reorder point", ["Bù tới mức"] = "Refill to", ["Chuyển từ kho khác"] = "Transfer from", ["Cần bù"] = "Needed", ["Cần mua"] = "To buy",
        ["Kho thiếu hàng"] = "Warehouse shortages", ["Lưu mức theo kho"] = "Save warehouse levels", ["Điểm đặt hàng lại theo kho"] = "Reorder points by warehouse",
        ["Lập đề nghị mua cho phần cần mua"] = "Create a purchase request for what must be bought",
        ["Mức bù tới phải lớn hơn điểm đặt hàng lại của kho."] = "The refill level must be higher than the warehouse reorder point.",
        ["Đã lưu điểm đặt hàng lại theo kho."] = "Warehouse reorder points saved.",
        ["Để trống hoặc 0: kho không có mức riêng. Kho có tồn ≤ điểm đặt sẽ hiện ở «Kho thiếu hàng»."] = "Blank or 0: no level for this warehouse. Warehouses at or below their reorder point appear under “Warehouse shortages”.",
        ["Kho có tồn ≤ điểm đặt hàng lại riêng của kho. Gợi ý chuyển từ kho đang dư trước, trừ hàng đang về của toàn công ty, phần còn lại mới đề xuất mua."] = "Warehouses at or below their own reorder point. Surplus in other warehouses is suggested first, then company-wide incoming orders are deducted; only the rest is proposed for purchase.",
        ["Không có kho nào thiếu hàng theo mức riêng. Đặt mức ở trang từng mặt hàng → «Điểm đặt hàng lại theo kho»."] = "No warehouse is short. Set levels on each item page → “Reorder points by warehouse”.",
        ["Tồn từng mặt hàng được tính theo kho. Điểm đặt hàng lại chung xét trên tổng tồn của các kho; mức riêng từng kho đặt ở trang mặt hàng và theo dõi ở «Kho thiếu hàng»."] = "Stock is kept per warehouse. The general reorder point uses the total of all warehouses; warehouse-specific levels are set on the item page and tracked under “Warehouse shortages”.",
        // lô
        ["Lô"] = "Lot", ["Lô xuất"] = "Lot issued", ["Tồn theo lô"] = "Stock by lot", ["Không ghi lô"] = "Do not record a lot", ["Tự chọn theo hạn dùng"] = "Automatic, by expiry date",
        ["Lô: tự chọn theo hạn dùng (hết hạn trước xuất trước)"] = "Lot: automatic by expiry date (first expired, first out)",
        ["Lô {0} chỉ còn {1}."] = "Lot {0} has only {1} left.", ["Lô đã chọn không còn trong kho này."] = "The chosen lot is no longer in this warehouse.",
        ["Kho có {0} đã hết hạn dùng, chỉ còn {1} dùng được. Chọn đích danh lô nếu vẫn muốn xuất."] = "{0} in this warehouse has expired; only {1} is usable. Choose the lot explicitly to issue it anyway.",
        ["Hàng xuất và chuyển có ghi lô được trừ đúng lô. Phần ra không ghi lô (chứng từ cũ, trả NCC, điều chỉnh kiểm kê) được ước tính là lấy từ lô hết hạn trước."] = "Issues and transfers with a recorded lot reduce that lot exactly. Anything leaving without a lot (older documents, supplier returns, stocktake adjustments) is estimated to come from the earliest-expiring lot.",
        // cấp phát trên điện thoại
        ["Xin {0} {1}, kho còn {2}"] = "Requested {0} {1}, in stock {2}", ["Xin {0} {1}, đã xuất {2}"] = "Requested {0} {1}, issued {2}", ["Đã hủy yêu cầu."] = "Request cancelled.", ["Đã lập {0}."] = "{0} created.",
        // chữ ký số hóa đơn
        ["Chưa cấu hình CA tin cậy nên chưa xác nhận được nơi cấp chứng thư ({0})."] = "No trusted CA is configured, so the certificate issuer ({0}) could not be confirmed.",
        ["Chứng thư không dẫn tới CA tin cậy đã cấu hình ({0})."] = "The certificate does not chain to a configured trusted CA ({0}).",
        ["Chứng thư số của người bán ngoài thời hạn hiệu lực lúc ký."] = "The seller's certificate was not valid at signing time.",
        ["Chữ ký dùng phép biến đổi chưa hỗ trợ: {0}."] = "The signature uses an unsupported transform: {0}.", ["Chữ ký không kèm chứng thư số của người bán."] = "The signature does not include the seller's certificate.",
        ["Chữ ký số không hợp lệ: {0} Yêu cầu nhà cung cấp gửi lại tệp gốc."] = "Invalid digital signature: {0} Ask the supplier for the original file.",
        ["Chữ ký số không phủ phần dữ liệu hóa đơn (DLHDon)."] = "The digital signature does not cover the invoice data (DLHDon).", ["Chữ ký số người bán hợp lệ."] = "The seller's digital signature is valid.",
        ["Có chữ ký số nhưng hệ thống không kiểm được: {0} Tra cứu hóa đơn trên cổng của cơ quan thuế."] = "The file is signed but could not be checked: {0} Look the invoice up on the tax authority portal.",
        ["Hệ thống không tra cứu chứng thư bị thu hồi."] = "Certificate revocation is not checked.", ["Không thấy MST {0} trong chứng thư số của người ký ({1})."] = "Tax code {0} does not appear in the signer's certificate ({1}).",
        ["Không đọc được chữ ký số: {0}"] = "The digital signature could not be read: {0}", ["Người ký:"] = "Signer:", ["Nơi cấp:"] = "Issuer:",
        ["Nội dung hóa đơn không khớp chữ ký số – tệp đã bị sửa sau khi ký."] = "The invoice content does not match the digital signature – the file was changed after signing.",
        ["Nội dung hóa đơn nguyên vẹn so với lúc ký, nhưng chưa xác nhận đủ chứng thư số."] = "The invoice is unchanged since signing, but the certificate could not be fully confirmed.",
        ["Tệp có nhiều hơn một phần dữ liệu hóa đơn (DLHDon)."] = "The file contains more than one invoice data section (DLHDon).",
        [" giá gói"] = " of package price", ["Cao"] = "High", ["Duyệt bước"] = "Step approved", ["Khung"] = "Framework", ["giá thấp nhất"] = "lowest price",
        ["Tệp không có chữ ký số của người bán – hóa đơn điện tử hợp lệ phải có. Tra cứu hóa đơn trên cổng của cơ quan thuế trước khi thanh toán."] = "The file has no seller signature, which a valid e-invoice must have. Look the invoice up on the tax authority portal before paying."
    };
}

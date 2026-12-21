namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch: chào giá cuối (BAFO), rủi ro / xếp loại NCC khi chọn kết quả, NCC gia hạn báo giá trên cổng</summary>
    private static Dictionary<string, string> Ext36() => new(StringComparer.Ordinal)
    {
        // chào giá cuối – người mua
        ["Mời chào giá cuối (thương thảo giá)"] = "Request best and final offers (price negotiation)",
        ["Mời các NCC có báo giá hợp lệ gửi giá chào cuối trên cổng (niêm phong, không cao hơn giá đã chào). NCC không chào lại giữ giá lần đầu. Chỉ một vòng."] =
            "Invite vendors with valid quotes to send a final offer on the portal (sealed, not above their quote). Vendors that do not respond keep their first price. One round only.",
        ["hạng"] = "rank", ["Hạn chào giá cuối"] = "Final offer deadline", ["Nội dung gửi NCC (tùy chọn)"] = "Message to vendors (optional)", ["Gửi lời mời"] = "Send invitation",
        ["Đang chờ chào giá cuối đến {0}: {1}/{2} NCC đã chào lại. Chưa đề xuất được kết quả cho đến khi mở giá chào cuối."] = "Waiting for final offers until {0}: {1}/{2} vendors responded. No award can be proposed until final offers are opened.",
        ["Mở giá chào cuối"] = "Open final offers", ["Đã mở giá chào cuối lúc {0}. Giá gạch ngang là giá chào lần đầu."] = "Final offers opened at {0}. Struck-through prices are the first quotes.",
        ["Đã chào giá cuối"] = "Final offer sent", ["Chờ chào giá cuối"] = "Awaiting final offer", ["Không chào lại"] = "No final offer", ["Giá lần đầu (gồm VAT)"] = "First quote (incl. VAT)",
        ["Giá chào cuối nhận ngoài cổng"] = "Final offer received off-portal", ["Ghi nhận giá chào cuối"] = "Record final offer",
        ["Giá chào cuối – {0}"] = "Final offer – {0}", ["Giá lần đầu"] = "First quote", ["Giá chào cuối"] = "Final offer",
        ["Dùng khi NCC gửi giá chào cuối qua email / văn bản, không qua cổng. Giá chào cuối không được cao hơn giá lần đầu; ghi căn cứ để lưu nhật ký."] =
            "Use when the vendor sent its final offer by email / letter rather than the portal. The final offer cannot exceed the first quote; record the basis for the log.",
        ["Căn cứ (email / văn bản chào giá cuối của NCC)"] = "Basis (vendor's final offer email / letter)", ["Ghi căn cứ (email / văn bản chào giá cuối của NCC)."] = "Record the basis (vendor's final offer email / letter).",
        ["Chỉ mời chào giá cuối khi RFQ đã mở báo giá và chưa có kết quả."] = "Final offers can only be requested after quotes are opened and before an award.",
        ["RFQ đã có một vòng chào giá cuối."] = "This RFQ already had a final offer round.", ["Đánh giá kỹ thuật tất cả báo giá trước khi mời chào giá cuối."] = "Evaluate all quotes technically before requesting final offers.",
        ["Chọn ít nhất một nhà cung cấp."] = "Choose at least one vendor.", ["Chỉ mời được nhà cung cấp có báo giá hợp lệ."] = "Only vendors with valid quotes can be invited.",
        ["Hạn chào giá cuối phải sau thời điểm hiện tại."] = "The final offer deadline must be in the future.", ["Hạn chào giá cuối tối đa 30 ngày."] = "The final offer deadline is at most 30 days away.",
        ["Nhập giá chào cuối cho mọi dòng đã chào lần đầu."] = "Enter a final price for every line quoted the first time.", ["Giá chào cuối không được cao hơn giá lần đầu ({0} đ)."] = "The final offer cannot exceed the first quote ({0} đ).",
        ["Không chào thêm dòng chưa chào lần đầu."] = "Lines not quoted the first time cannot be added.", ["Hạn {0}: {1}"] = "Deadline {0}: {1}",
        ["Đã mời {0} nhà cung cấp chào giá cuối, hạn {1}."] = "Invited {0} vendors to send final offers by {1}.",
        ["Chưa mở được: hạn chào giá cuối là {0} và vẫn còn NCC chưa chào lại."] = "Cannot open yet: the final offer deadline is {0} and some vendors have not responded.",
        ["Chào giá cuối {0}: {1}"] = "Final offers {0}: {1}", ["Giá chào lần đầu thấp nhất (gồm VAT)"] = "Lowest first quote (incl. VAT)", ["Tự ghi nhận khi mở giá chào cuối"] = "Recorded automatically when final offers were opened",
        ["Đã mở giá chào cuối: giá tốt nhất giảm từ {0} đ xuống {1} đ (đã ghi vào Theo dõi tiết kiệm)."] = "Final offers opened: the best price fell from {0} đ to {1} đ (recorded in Savings tracking).",
        ["Đã mở giá chào cuối – giá tốt nhất không đổi."] = "Final offers opened – the best price did not change.",
        ["Chỉ ghi nhận sau khi đã mở giá chào cuối và chưa chọn kết quả."] = "Can only be recorded after final offers are opened and before an award.",
        ["Nhà cung cấp này không được mời chào giá cuối."] = "This vendor was not invited to send a final offer.", ["Nhà cung cấp đã có giá chào cuối."] = "This vendor already has a final offer.",
        ["Đã ghi nhận giá chào cuối của {0}."] = "Recorded {0}'s final offer.", ["Đang chờ chào giá cuối – mở giá chào cuối trước khi đề xuất kết quả."] = "Waiting for final offers – open them before proposing an award.",
        // chào giá cuối – cổng NCC
        ["Mời chào giá cuối – hạn {0}"] = "Final offer request – deadline {0}", ["Giá đã chào"] = "Quoted price", ["Gửi giá chào cuối"] = "Send final offer", ["Ghi chú (tùy chọn)"] = "Note (optional)",
        ["Giá chào cuối không được cao hơn giá đã chào; niêm phong đến khi bên mua mở. Không gửi thì giữ báo giá lần đầu."] = "The final offer cannot exceed your quote and stays sealed until the buyer opens it. If you do not send one, your first quote stands.",
        ["Quý công ty đã gửi giá chào cuối; gửi lại sẽ thay bản trước."] = "You have sent a final offer; sending again replaces it.", ["Đã hết hạn chào giá cuối."] = "The final offer deadline has passed.",
        ["Quý công ty không có lời mời chào giá cuối đang mở."] = "You have no open final offer request.",
        ["Đã gửi giá chào cuối lúc {0:dd/MM/yyyy HH:mm:ss}. Mã biên nhận: {1}."] = "Final offer sent at {0:dd/MM/yyyy HH:mm:ss}. Receipt code: {1}.",
        // rủi ro / xếp loại
        ["Rủi ro: {0}"] = "Risk: {0}", ["Rủi ro: chưa tính"] = "Risk: not assessed", ["Xếp loại: {0}"] = "Grade: {0}", ["đúng hạn {0}%"] = "{0}% on time", ["Cần lưu ý:"] = "Attention:",
        ["Chọn NCC này phải trình Giám đốc duyệt"] = "Choosing this vendor needs Director approval", ["rủi ro {0}"] = "{0} risk", ["xếp loại {0}"] = "grade {0}",
        ["Rủi ro và xếp loại NCC khi chọn kết quả"] = "Vendor risk and grade when awarding", ["Chọn NCC cần lưu ý phải trình Giám đốc duyệt kết quả"] = "Choosing a flagged vendor needs Director approval of the result",
        ["Rủi ro từ mức"] = "Risk from level", ["Xếp loại cần lưu ý (cách nhau dấu phẩy)"] = "Grades to flag (comma separated)",
        // gia hạn báo giá
        ["Đề nghị NCC gia hạn"] = "Ask vendor to extend", ["Đã đề nghị gia hạn đến {0}"] = "Extension requested until {0}", ["Đã gửi đề nghị gia hạn cho {0}."] = "Extension request sent to {0}.",
        ["Chỉ đề nghị gia hạn khi RFQ đã mở và chưa có kết quả."] = "Extensions can only be requested while the RFQ is opened and before the result.",
        ["Ngày đề nghị gia hạn phải sau hôm nay và sau ngày hiệu lực hiện tại."] = "The requested date must be after today and after the current validity.",
        ["Bên mua đề nghị gia hạn hiệu lực báo giá đến {0}"] = "The buyer asks you to extend your quote until {0}", ["Hiệu lực hiện tại:"] = "Current validity:",
        ["Đồng ý gia hạn"] = "Agree to extend", ["Không gia hạn"] = "Do not extend", ["Không có đề nghị gia hạn đang chờ trả lời."] = "There is no pending extension request.",
        ["Ngày hiệu lực mới phải sau hôm nay và sau ngày hiệu lực hiện tại."] = "The new validity date must be after today and after the current validity.",
        ["Đã gia hạn hiệu lực báo giá đến {0}."] = "Quote extended until {0}.", ["Đã báo bên mua: không gia hạn."] = "The buyer was told you will not extend.",
        // email NCC
        ["[{0}] Mời chào giá cuối {1}"] = "[{0}] Best and final offer request {1}", ["Mời chào giá cuối: {0}"] = "Best and final offer request: {0}",
        ["Báo giá của Quý công ty cho hồ sơ {0} hợp lệ. Chúng tôi trân trọng mời Quý công ty gửi giá chào cuối (không cao hơn giá đã chào) trước {1}."] =
            "Your quote for {0} is valid. We kindly invite you to send your best and final offer (not above your quote) before {1}.",
        ["Nếu không gửi giá chào cuối, báo giá lần đầu được giữ nguyên."] = "If you do not send a final offer, your first quote stands.",
        ["[{0}] Đề nghị gia hạn hiệu lực báo giá {1}"] = "[{0}] Request to extend quote validity {1}", ["Đề nghị gia hạn báo giá: {0}"] = "Quote extension request: {0}",
        ["Báo giá của Quý công ty cho hồ sơ {0} có hiệu lực đến {1}. Đề nghị Quý công ty gia hạn hiệu lực đến {2} để chúng tôi hoàn tất việc lựa chọn."] =
            "Your quote for {0} is valid until {1}. Please extend it until {2} so that we can complete the selection.",
        ["Trả lời đề nghị gia hạn"] = "Reply to the extension request",
        ["Mời chào giá cuối"] = "Best and final offer request", ["Chào giá cuối"] = "Final offer", ["Đề nghị gia hạn báo giá"] = "Quote extension request"
    };
}

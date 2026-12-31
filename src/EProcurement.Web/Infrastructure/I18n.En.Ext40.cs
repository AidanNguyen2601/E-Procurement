namespace EProcurement.Web.Infrastructure;

public static partial class I18n
{
    /// <summary>Bản dịch: luồng duyệt cấu hình cho tờ trình chỉ định thầu, kế hoạch mua sắm, kế hoạch lựa chọn NCC</summary>
    private static Dictionary<string, string> Ext40() => new(StringComparer.Ordinal)
    {
        ["+ Luồng chứng từ khác"] = "+ Flow for another document",
        ["Loại chứng từ này chưa áp dụng được luồng duyệt."] = "Approval flows are not available for this document type yet.",
        ["Đề nghị thanh toán, tờ trình chỉ định thầu, kế hoạch mua sắm và kế hoạch lựa chọn NCC không khớp luồng nào thì Giám đốc duyệt."] =
            "Payment requests, direct award proposals, procurement plans and supplier selection plans that match no flow are approved by the Director.",
        ["Kế hoạch"] = "Plan", ["trình"] = "submitted", ["Nội dung trình"] = "Submission details",
        ["Kế hoạch mua sắm chờ duyệt"] = "Procurement plans awaiting approval",
        ["Người trình giữ cấp duyệt này"] = "The submitter holds this approval level",
        ["Đã duyệt bước của bạn – kế hoạch chuyển bước duyệt tiếp theo."] = "Your step is approved – the plan moves to the next approval step.",
        ["Đã trình kế hoạch theo luồng \"{0}\"."] = "Plan submitted through the \"{0}\" flow.",
        ["Đã trình {0} theo luồng \"{1}\"."] = "{0} submitted through the \"{1}\" flow.",
    };
}

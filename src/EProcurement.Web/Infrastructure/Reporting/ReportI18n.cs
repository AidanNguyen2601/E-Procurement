namespace EProcurement.Web.Infrastructure.Reporting;

/// <summary>
/// Dịch một báo cáo đã dựng sang ngôn ngữ đang chọn: tiêu đề, mô tả, nhãn và gợi ý chỉ số, tiêu đề bảng, ghi chú, tên cột,
/// và các ô chữ trùng khớp một câu trong từ điển (trạng thái, «Tổng», «Khung»…). Tên NCC, số chứng từ… không có trong từ điển nên giữ nguyên.
/// Câu ghép có số (vd. «12 theo phiếu cấp phát») chưa được dịch.
/// </summary>
public static class ReportI18n
{
    public static ReportResult Localize(ReportResult r)
    {
        if (!I18n.IsEn) return r;
        r.Title = I18n.T(r.Title); r.Description = I18n.T(r.Description);
        r.Kpis = r.Kpis.Select(k => k with { Label = I18n.T(k.Label), Hint = k.Hint == null ? null : I18n.T(k.Hint) }).ToList();
        foreach (var t in r.Tables)
        {
            t.Title = I18n.T(t.Title); t.Note = t.Note == null ? null : I18n.T(t.Note);
            t.Columns = t.Columns.Select(c => c with { Title = I18n.T(c.Title) }).ToList();
            foreach (var row in t.Rows) Cells(row);
            if (t.Totals != null) Cells(t.Totals);
        }
        return r;

        static void Cells(object?[] row) { for (var i = 0; i < row.Length; i++) if (row[i] is string s) row[i] = I18n.T(s); }
    }
}

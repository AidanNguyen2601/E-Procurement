using EProcurement.Web.Models.Entities;

namespace EProcurement.Web.Infrastructure.Reporting;

public partial class StandardReports
{
    /// <summary>Thời gian chu kỳ mua sắm: từng khâu từ gửi đề nghị đến nhận đủ hàng, tỷ lệ kịp ngày cần hàng, điểm nghẽn theo nhóm hàng / người mua / hình thức, NCC giao trễ</summary>
    private async Task<ReportResult> CycleTimeAsync(ReportFilter f)
    {
        static decimal? M(double? d) => d is double x ? Math.Round((decimal)x, 1) : null;
        var r = New("cycle-time");
        var rows = await CycleTimes.LoadAsync(_db, f.From, f.To);
        if (f.VendorId is int vid) rows = rows.Where(x => x.VendorId == vid).ToList();
        if (f.CategoryId is int cid) rows = rows.Where(x => x.CategoryId == cid).ToList();
        var done = rows.Where(x => x.FullyReceived).ToList();
        string Days(double? d) => d is double x ? x.ToString("0.#") + " " + I18n.T("ngày") : "–";
        var total = CycleTimes.Stat(rows.Select(x => x.Total));
        // kịp ngày cần hàng tính theo từng đề nghị (đơn gom nhiều đề nghị: mỗi đề nghị một lần)
        var need = done.SelectMany(x => x.Requests.Select(p => (p.Id, Met: x.LastReceipt!.Value.Date <= p.Needed.Date))).DistinctBy(x => x.Id).ToList();
        var promise = done.Where(x => x.MetPromise != null).ToList();
        r.Kpis.Add(new("Đơn hàng trong kỳ", rows.Count.ToString("N0"), I18n.T("{0} đã nhận đủ", done.Count)));
        r.Kpis.Add(new("Từ đề nghị đến nhận hàng (trung vị)", Days(total.Median), I18n.T("P90: {0}", Days(total.P90))));
        r.Kpis.Add(new("Kịp ngày cần hàng", need.Count == 0 ? "–" : Math.Round(need.Count(x => x.Met) * 100.0 / need.Count).ToString("0") + "%", I18n.T("{0} đề nghị đã nhận đủ hàng", need.Count), need.Count > 0 && need.Count(x => x.Met) * 100 < need.Count * 80));
        r.Kpis.Add(new("NCC giao đúng hẹn", promise.Count == 0 ? "–" : Math.Round(promise.Count(x => x.MetPromise == true) * 100.0 / promise.Count).ToString("0") + "%"));

        object?[] StageRow(string name, IEnumerable<double?> v) { var s = CycleTimes.Stat(v); return new object?[] { name, s.Count, M(s.Average), M(s.Median), M(s.P90) }; }
        r.Tables.Add(new ReportTable
        {
            Title = "Thời gian từng khâu (ngày)", Width = 7, Chart = ChartKind.Bar, ChartLabel = 0, ChartValue = 3,
            Note = I18n.T("Duyệt đề nghị: gửi duyệt → duyệt xong (tính từng đề nghị). Chờ mua: đề nghị cuối cùng được duyệt → phát hành RFQ (hoặc lập PO khi không chào giá). Chào giá: phát hành RFQ → lập PO. Duyệt & gửi PO: lập PO → gửi NCC. NCC xác nhận: gửi NCC → NCC xác nhận đơn. Giao hàng: gửi NCC → nhận đủ.")
                + (rows.Count(x => x.UsesEstimate) is int est and > 0 ? " " + I18n.T("{0} đơn dùng thời điểm duyệt ước tính từ nhật ký (đề nghị duyệt trước khi hệ thống ghi mốc này).", est) : ""),
            Columns = { new("Khâu"), new("Số đơn", ColumnKind.Number), new("Trung bình", ColumnKind.Number), new("Trung vị", ColumnKind.Number), new("P90", ColumnKind.Number) },
            Rows =
            {
                StageRow("Duyệt đề nghị", rows.SelectMany(x => x.Requests).DistinctBy(p => p.Id).Select(p => p.Approval)), StageRow("Chờ mua", rows.Select(x => x.Waiting)), StageRow("Chào giá", rows.Select(x => x.Sourcing)),
                StageRow("Duyệt & gửi PO", rows.Select(x => x.PoApproval)), StageRow("NCC xác nhận", rows.Select(x => x.VendorConfirmation)), StageRow("Giao lần đầu", rows.Select(x => x.FirstDelivery)),
                StageRow("Giao hàng", rows.Select(x => x.Delivery)), StageRow("Tổng (đề nghị → nhận hàng)", rows.Select(x => x.Total))
            }
        });
        object?[] Group(string key, List<PoCycle> g) => new object?[] { key, g.Count, M(CycleTimes.Stat(g.Select(x => x.Waiting)).Median), M(CycleTimes.Stat(g.Select(x => x.Sourcing)).Median),
            M(CycleTimes.Stat(g.Select(x => x.Delivery)).Median), M(CycleTimes.Stat(g.Select(x => x.Total)).Median),
            g.SelectMany(x => x.NeedDateByRequest).ToList() is { Count: > 0 } met ? Math.Round(met.Count(m => m) * 100m / met.Count, 1) : null };
        ReportTable By(string title, string col, Func<PoCycle, string> key, int width = 12) => new()
        {
            Title = title, Width = width,
            Columns = { new(col), new("Số đơn", ColumnKind.Number), new("Chờ mua", ColumnKind.Number), new("Chào giá", ColumnKind.Number), new("Giao hàng", ColumnKind.Number), new("Tổng", ColumnKind.Number), new("Kịp ngày cần", ColumnKind.Percent) },
            Rows = rows.GroupBy(key).Select(g => Group(g.Key, g.ToList())).OrderByDescending(x => (decimal?)x[5] ?? -1).ToList()
        };
        r.Tables.Add(By("Theo nhóm hàng (trung vị, ngày)", "Nhóm hàng", x => x.Category));
        r.Tables.Add(By("Theo người mua (trung vị, ngày)", "Người mua", x => x.Buyer, 6));
        r.Tables.Add(By("Theo hình thức (trung vị, ngày)", "Hình thức", x => x.Method?.GetDisplayName() ?? "—", 6));
        r.Tables.Add(new ReportTable
        {
            Title = "Nhà cung cấp giao trễ", Note = "Đơn đặt trong kỳ; trễ = nhận đủ sau ngày giao hẹn, hoặc đã quá ngày giao hẹn mà chưa nhận đủ.",
            Columns = { new("Nhà cung cấp"), new("Đơn đã nhận đủ", ColumnKind.Number), new("Quá hạn chưa nhận đủ", ColumnKind.Number), new("Giao lần đầu TB (ngày)", ColumnKind.Number),
                new("Giao thực tế TB (ngày)", ColumnKind.Number), new("Tỷ lệ trễ", ColumnKind.Percent), new("Trễ TB (ngày)", ColumnKind.Number) },
            Rows = rows.Where(x => x.VendorId != null && (x.FullyReceived || x.OverdueOpen)).GroupBy(x => x.Vendor).Select(g => (g.Key, L: VendorLead.From(g.ToList())))
                .Where(x => x.L.LatePercent > 0).OrderByDescending(x => x.L.LatePercent).ThenByDescending(x => x.L.Orders).Take(50)
                .Select(x => new object?[] { x.Key, x.L.Orders, x.L.OpenOverdue, M(x.L.FirstDeliveryDays), M(x.L.AverageDays), M(x.L.LatePercent), M(x.L.AverageLateDays) }).ToList()
        });
        r.Tables.Add(new ReportTable
        {
            Title = "Đơn có chu kỳ dài nhất",
            Columns = { new("PO"), new("PR"), new("Nhóm hàng"), new("Người mua"), new("Nhà cung cấp"), new("Gửi duyệt", ColumnKind.Date), new("Nhận đủ", ColumnKind.Date), new("Tổng (ngày)", ColumnKind.Number), new("Ngày cần hàng", ColumnKind.Date) },
            Rows = rows.Where(x => x.Total != null).OrderByDescending(x => x.Total).Take(30)
                .Select(x => new object?[] { x.PoNumber, x.PrNumber, x.Category, x.Buyer, x.Vendor, x.Submitted, x.LastReceipt, M(x.Total), x.Needed }).ToList()
        });
        return r;
    }
}

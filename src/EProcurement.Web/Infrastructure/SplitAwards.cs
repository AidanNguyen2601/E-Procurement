using EProcurement.Web.Models.Entities;

namespace EProcurement.Web.Infrastructure;

/// <summary>Một phần phân bổ: mặt hàng nào, giao NCC nào, bao nhiêu</summary>
public record SplitPart(int LineId, int VendorId, decimal Quantity);

/// <summary>Báo giá của một NCC cho một mặt hàng; hạng 1 = tốt nhất theo phương pháp đánh giá của RFQ (bằng nhau thì cùng hạng)</summary>
public record LineOffer(RfqVendor Quote, decimal UnitPrice, decimal GrossPrice, decimal Score, int Rank);

/// <summary>Phần giao cho một NCC. Tiền tính như khi lập đơn hàng: làm tròn từng dòng, VAT trên tổng</summary>
public record VendorShare(RfqVendor Quote, int Lines, decimal SubTotal, decimal Total);

/// <summary>Phương án chia tính sẵn</summary>
public record SplitScenario(string Key, string Name, List<SplitPart> Parts, List<VendorShare> Shares)
{
    public decimal Total => Shares.Sum(s => s.Total);
    /// <summary>Ngày giao chậm nhất trong các NCC; null nếu có NCC không ghi thời gian giao</summary>
    public int? LeadTimeDays => Shares.Any(s => s.Quote.LeadTimeDays == null) ? null : Shares.Max(s => s.Quote.LeadTimeDays);
}

/// <summary>
/// Chia kết quả chào hàng cạnh tranh cho nhiều NCC, theo mặt hàng hoặc theo số lượng (thuần tính toán để kiểm thử).
/// Giá so sánh là giá sau VAT, giống khi xếp hạng cả gói.
/// </summary>
public static class SplitAwards
{
    /// <summary>
    /// NCC được nhận từng phần: đạt kỹ thuật và không yêu cầu trọn gói. Chào thiếu dòng chỉ được xét khi thư mời đã nêu
    /// kết quả có thể chia; nếu chưa nêu thì giữ quy định chào đủ mọi dòng.
    /// </summary>
    public static List<RfqVendor> Candidates(Rfq r) => r.Vendors
        .Where(v => v.Responded && v.TechnicalPass == true && !v.FullAwardOnly && v.QuoteLines.Any(q => q.UnitPrice > 0)
                    && (r.AllowSplitAward || r.Lines.All(l => PriceOf(v, l.Id) > 0)))
        .OrderBy(v => v.Vendor?.Name).ToList();

    public static decimal PriceOf(RfqVendor v, int lineId) => v.QuoteLines.FirstOrDefault(q => q.RfqLineId == lineId)?.UnitPrice ?? 0;

    /// <summary>Xếp hạng các báo giá của một mặt hàng</summary>
    public static List<LineOffer> Offers(Rfq r, int lineId, IReadOnlyCollection<RfqVendor>? candidates = null)
    {
        var list = (candidates ?? Candidates(r)).Select(v => (V: v, Net: PriceOf(v, lineId))).Where(x => x.Net > 0)
            .Select(x => (x.V, x.Net, Gross: x.Net * (1 + x.V.VatPercent / 100m))).ToList();
        if (list.Count == 0) return new();
        var weighted = r.EvaluationMethod == EvaluationMethod.WeightedScore;
        var minPrice = list.Min(x => x.Gross);
        var leads = list.Where(x => x.V.LeadTimeDays.HasValue).Select(x => x.V.LeadTimeDays!.Value).ToList();
        decimal Score((RfqVendor V, decimal Net, decimal Gross) x)
        {
            var price = minPrice * 100m / x.Gross;
            if (!weighted) return Math.Round(price, 4);
            var delivery = x.V.LeadTimeDays is int d ? (leads.Min() + 1) * 100m / (d + 1) : 0;
            return Math.Round((price * r.PriceWeight + (x.V.TechnicalScore ?? 0) * r.TechnicalWeight + delivery * r.DeliveryWeight) / 100m, 2);
        }
        var scored = list.Select(x => (x.V, x.Net, x.Gross, S: Score(x))).ToList();
        int Rank((RfqVendor V, decimal Net, decimal Gross, decimal S) x) => 1 + (weighted
            ? scored.Count(y => y.S > x.S || (y.S == x.S && y.Gross < x.Gross))
            : scored.Count(y => y.Gross < x.Gross));
        return scored.Select(x => new LineOffer(x.V, x.Net, x.Gross, x.S, Rank(x)))
            .OrderBy(o => o.Rank).ThenBy(o => o.Quote.LeadTimeDays ?? int.MaxValue).ThenByDescending(o => o.Quote.Vendor?.Rating ?? 0).ThenBy(o => o.Quote.VendorId).ToList();
    }

    /// <summary>Gộp các phần trùng mặt hàng + NCC, bỏ phần bằng 0</summary>
    public static List<SplitPart> Normalize(IEnumerable<SplitPart> parts) =>
        parts.Where(p => p.Quantity != 0).GroupBy(p => (p.LineId, p.VendorId)).Select(g => new SplitPart(g.Key.LineId, g.Key.VendorId, g.Sum(x => x.Quantity))).ToList();

    public static List<VendorShare> Shares(Rfq r, IEnumerable<SplitPart> parts) => parts.GroupBy(p => p.VendorId).Select(g =>
    {
        var v = r.Vendors.First(x => x.VendorId == g.Key);
        var sub = g.Sum(p => Math.Round(p.Quantity * PriceOf(v, p.LineId), 0));
        return new VendorShare(v, g.Select(p => p.LineId).Distinct().Count(), sub, sub + Math.Round(sub * v.VatPercent / 100m, 0));
    }).OrderByDescending(s => s.Total).ThenBy(s => s.Quote.VendorId).ToList();

    /// <summary>Lỗi khiến phương án không trình được; rỗng = hợp lệ</summary>
    public static List<string> Validate(Rfq r, IReadOnlyCollection<SplitPart> parts)
    {
        var errors = new List<string>();
        var candidates = Candidates(r);
        var lines = r.Lines.ToDictionary(l => l.Id);
        if (parts.Any(p => p.Quantity < 0 || Math.Round(p.Quantity, 2) != p.Quantity)) errors.Add(I18n.T("Số lượng phải từ 0 trở lên và tối đa hai chữ số thập phân."));
        if (parts.Any(p => !lines.ContainsKey(p.LineId) || candidates.All(c => c.VendorId != p.VendorId)))
            errors.Add(I18n.T("Phương án có nhà cung cấp hoặc mặt hàng không hợp lệ."));
        if (errors.Count > 0) return errors;
        foreach (var p in parts)
        {
            var v = candidates.First(c => c.VendorId == p.VendorId);
            if (PriceOf(v, p.LineId) <= 0) errors.Add(I18n.T("{0} không chào giá \"{1}\".", v.Vendor?.Name, lines[p.LineId].Description));
        }
        foreach (var l in r.Lines.OrderBy(l => l.SortOrder))
        {
            var sum = parts.Where(p => p.LineId == l.Id).Sum(p => p.Quantity);
            if (sum != l.Quantity) errors.Add(I18n.T("\"{0}\": đã phân bổ {1}, cần đúng {2}.", l.Description, sum.ToQty(), l.Quantity.ToQty()));
        }
        if (errors.Count == 0 && parts.Select(p => p.VendorId).Distinct().Count() < 2)
            errors.Add(I18n.T("Phương án chỉ có một nhà cung cấp. Dùng nút Đề xuất NCC này ở bảng so sánh."));
        return errors;
    }

    /// <summary>Lý do phải trình Giám đốc duyệt kết quả (ghi vào hồ sơ, giữ tiếng Việt); rỗng = được duyệt ngay</summary>
    public static List<string> ApprovalReasons(Rfq r, IReadOnlyCollection<SplitPart> parts, int minValidQuotes)
    {
        var reasons = new List<string>();
        var candidates = Candidates(r);
        if (!r.AllowSplitAward) reasons.Add("Thư mời không nêu trước việc chia kết quả cho nhiều NCC");
        foreach (var l in r.Lines.OrderBy(l => l.SortOrder))
        {
            var offers = Offers(r, l.Id, candidates);
            foreach (var p in parts.Where(p => p.LineId == l.Id))
                if (offers.FirstOrDefault(o => o.Quote.VendorId == p.VendorId) is { Rank: > 1 } o)
                    reasons.Add($"{l.Description}: không chọn báo giá tốt nhất ({o.Quote.Vendor?.Name} hạng {o.Rank})");
        }
        // đếm mọi báo giá đạt kỹ thuật có chào mặt hàng, kể cả NCC chỉ nhận trọn gói, vì họ vẫn tạo cạnh tranh về giá
        var thin = r.Lines.OrderBy(l => l.SortOrder).Select(l => (l.Description, N: r.Vendors.Count(v => v.Responded && v.TechnicalPass == true && PriceOf(v, l.Id) > 0)))
            .Where(x => x.N < minValidQuotes).Select(x => $"{x.Description} ({x.N}/{minValidQuotes})").ToList();
        if (thin.Count > 0) reasons.Add("Không đủ báo giá hợp lệ: " + string.Join(", ", thin));
        var total = Shares(r, parts).Sum(s => s.Total);
        var single = RfqEvaluation.Evaluate(r).Where(s => s.Valid).Select(s => (decimal?)s.Quote.GrandTotal).Min();
        if (single < total) reasons.Add($"Tổng giá trị {total.ToMoney()} đ cao hơn phương án một NCC thấp nhất {single.Value.ToMoney()} đ");
        return reasons;
    }

    /// <summary>Các phương án để so sánh. Phương án trùng phân bổ với phương án trước thì bỏ.</summary>
    public static List<SplitScenario> Scenarios(Rfq r)
    {
        var res = new List<SplitScenario>();
        var candidates = Candidates(r);
        var lines = r.Lines.OrderBy(l => l.SortOrder).ToList();
        if (lines.Count == 0) return res;
        static string Sign(IEnumerable<SplitPart> p) => string.Join("|", p.OrderBy(x => x.LineId).ThenBy(x => x.VendorId).Select(x => $"{x.LineId}:{x.VendorId}:{x.Quantity:0.##}"));
        void Add(string key, string name, List<SplitPart>? parts)
        {
            if (parts == null || res.Any(s => Sign(s.Parts) == Sign(parts))) return;
            res.Add(new SplitScenario(key, name, parts, Shares(r, parts)));
        }

        if (RfqEvaluation.Evaluate(r).FirstOrDefault(s => s.Rank == 1) is { } top)
            Add("single", "Một nhà cung cấp (hạng 1)", lines.Select(l => new SplitPart(l.Id, top.Quote.VendorId, l.Quantity)).ToList());

        var offers = lines.ToDictionary(l => l.Id, l => Offers(r, l.Id, candidates));
        if (offers.Values.Any(o => o.Count == 0)) return res;   // có mặt hàng không ai chào: không chia đủ được
        var best = lines.Select(l => new SplitPart(l.Id, offers[l.Id][0].Quote.VendorId, l.Quantity)).ToList();
        Add("best", "Tốt nhất từng mặt hàng", best);

        // giới hạn số NCC: duyệt mọi tổ hợp, lấy tổng sau VAT thấp nhất
        var used = best.Select(p => p.VendorId).Distinct().Count();
        for (var n = 2; n <= 3 && n < used; n++)
        {
            List<SplitPart>? pick = null; decimal? min = null;
            foreach (var combo in Combos(candidates.Select(c => c.VendorId).ToList(), n))
            {
                decimal sum = 0; var parts = new List<SplitPart>();
                foreach (var l in lines)
                {
                    var o = offers[l.Id].Where(x => combo.Contains(x.Quote.VendorId)).MinBy(x => x.GrossPrice);
                    if (o == null) { parts.Clear(); break; }
                    sum += o.GrossPrice * l.Quantity; parts.Add(new SplitPart(l.Id, o.Quote.VendorId, l.Quantity));
                }
                if (parts.Count == lines.Count && (min == null || sum < min)) { min = sum; pick = parts; }
            }
            Add("max" + n, n == 2 ? "Tối đa 2 nhà cung cấp, giá thấp nhất" : "Tối đa 3 nhà cung cấp, giá thấp nhất", pick);
        }

        if (candidates.Any(c => c.LeadTimeDays.HasValue))
            Add("fast", "Giao nhanh nhất từng mặt hàng", lines.Select(l => new SplitPart(l.Id,
                offers[l.Id].OrderBy(o => o.Quote.LeadTimeDays ?? int.MaxValue).ThenBy(o => o.GrossPrice).First().Quote.VendorId, l.Quantity)).ToList());
        return res;
    }

    private static IEnumerable<List<int>> Combos(List<int> ids, int n, int from = 0)
    {
        if (n == 0) { yield return new(); yield break; }
        for (var i = from; i <= ids.Count - n; i++)
            foreach (var rest in Combos(ids, n - 1, i + 1)) { rest.Insert(0, ids[i]); yield return rest; }
    }

    /// <summary>Tóm tắt phân bổ để ghi nhật ký (tối đa 1000 ký tự)</summary>
    public static string Describe(Rfq r, IReadOnlyCollection<SplitPart> parts)
    {
        var lines = r.Lines.ToDictionary(l => l.Id);
        return Clip(string.Join("; ", Shares(r, parts).Select(s => $"{s.Quote.Vendor?.Name} ({s.Total.ToMoney()} đ gồm VAT): "
            + string.Join(", ", parts.Where(p => p.VendorId == s.Quote.VendorId).OrderBy(p => lines[p.LineId].SortOrder).Select(p => $"{lines[p.LineId].Description} × {p.Quantity.ToQty()}")))));
    }

    public static string Clip(string s, int max = 1000) => s.Length <= max ? s : s[..(max - 1)] + "…";
}

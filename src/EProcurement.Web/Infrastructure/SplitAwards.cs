using EProcurement.Web.Models.Entities;

namespace EProcurement.Web.Infrastructure;

/// <summary>Một phần phân bổ: mặt hàng nào, giao NCC nào, bao nhiêu</summary>
public record SplitPart(int LineId, int VendorId, decimal Quantity);

/// <summary>Báo giá của một NCC cho số lượng cần của một mặt hàng; hạng 1 = tốt nhất theo phương pháp đánh giá của RFQ (bằng nhau thì cùng hạng)</summary>
public record LineOffer(RfqVendor Quote, decimal UnitPrice, decimal GrossPrice, decimal Score, int Rank);

/// <summary>Phần giao cho một NCC. Tiền tính như khi lập đơn hàng: làm tròn từng dòng, VAT trên tổng</summary>
public record VendorShare(RfqVendor Quote, int Lines, decimal SubTotal, decimal Total);

/// <summary>Phương án chia tính sẵn. Missing: mặt hàng không ai nhận nên phải để lại</summary>
public record SplitScenario(string Key, string Name, List<SplitPart> Parts, List<VendorShare> Shares, List<string> Missing)
{
    public decimal Total => Shares.Sum(s => s.Total);
    /// <summary>Ngày giao chậm nhất trong các NCC; null nếu có NCC không ghi thời gian giao</summary>
    public int? LeadTimeDays => Shares.Any(s => s.Quote.LeadTimeDays == null) ? null : Shares.Max(s => s.Quote.LeadTimeDays);
}

/// <summary>
/// Chia kết quả chào hàng cạnh tranh cho nhiều NCC, theo mặt hàng hoặc theo số lượng (thuần tính toán để kiểm thử).
/// Dùng cho lần chọn đầu (RFQ đang đánh giá) và cho việc chuyển phần chưa có người nhận sau khi đã có kết quả.
/// Giá so sánh là giá sau VAT, giống khi xếp hạng cả gói.
/// </summary>
public static class SplitAwards
{
    /// <summary>Lần chọn kết quả đầu tiên, hay chuyển phần còn lại sau khi đã duyệt kết quả</summary>
    public static bool IsFirst(Rfq r) => r.Status != RfqStatus.Awarded;

    /// <summary>Số lượng chưa có NCC nhận của từng mặt hàng (chỉ gồm mặt hàng còn thiếu). Kết quả một NCC, đơn chưa hủy: không thiếu gì.</summary>
    public static Dictionary<int, decimal> Need(Rfq r)
    {
        if (r.Status == RfqStatus.Awarded && !r.IsSplitAward) return new();
        return r.Lines.Select(l => (l.Id, Q: l.Quantity - r.Awards.Where(a => a.RfqLineId == l.Id && a.State != RfqAwardState.Voided).Sum(a => a.Quantity)
                - r.Remainders.Where(x => x.RfqLineId == l.Id).Sum(x => x.Quantity)))
            .Where(x => x.Q > 0).ToDictionary(x => x.Id, x => x.Q);
    }

    private static bool IsWhole(Rfq r, IReadOnlyDictionary<int, decimal> need) => r.Lines.All(l => need.GetValueOrDefault(l.Id) == l.Quantity);
    /// <summary>NCC đã có đơn bị hủy (từ chối hoặc không thực hiện được) thì không xét lại</summary>
    public static bool Declined(Rfq r, int vendorId) => r.Awards.Any(a => a.VendorId == vendorId && a.State == RfqAwardState.Voided);

    /// <summary>
    /// NCC được nhận phần cần giao: đạt kỹ thuật, chưa từng bỏ đơn của RFQ này. Chào thiếu dòng chỉ được xét khi thư mời đã nêu
    /// kết quả có thể chia. NCC chỉ nhận trọn gói chỉ được xét khi phải chuyển nguyên cả gói.
    /// </summary>
    public static List<RfqVendor> Candidates(Rfq r)
    {
        var whole = !IsFirst(r) && IsWhole(r, Need(r));
        return r.Vendors.Where(v => v.Responded && v.TechnicalPass == true && !Declined(r, v.VendorId) && v.QuoteLines.Any(q => q.UnitPrice > 0)
                && (r.AllowSplitAward || r.Lines.All(l => PriceOf(v, l.Id) > 0))
                && (!v.FullAwardOnly || (whole && r.Lines.All(l => PriceOf(v, l.Id) > 0))))
            .OrderBy(v => v.Vendor?.Name).ToList();
    }

    /// <summary>Đơn giá khi mua đủ số lượng của mặt hàng</summary>
    public static decimal PriceOf(RfqVendor v, int lineId) => v.QuoteLines.FirstOrDefault(q => q.RfqLineId == lineId)?.UnitPrice ?? 0;

    /// <summary>Đơn giá theo số lượng giao: có khai giá theo số lượng thì lấy mức cao nhất đạt được; 0 = không chào hoặc dưới số lượng tối thiểu</summary>
    public static decimal PriceOf(RfqVendor v, RfqLine l, decimal quantity)
    {
        var q = v.QuoteLines.FirstOrDefault(x => x.RfqLineId == l.Id);
        if (q == null || q.UnitPrice <= 0) return 0;
        if (quantity >= l.Quantity || q.Tiers.Count == 0) return q.UnitPrice;
        return q.Tiers.Where(t => t.MinQuantity <= quantity).OrderByDescending(t => t.MinQuantity).Select(t => t.UnitPrice).FirstOrDefault();
    }

    public static decimal? MinQuantityOf(RfqVendor v, int lineId) => v.QuoteLines.FirstOrDefault(x => x.RfqLineId == lineId)?.Tiers.Select(t => (decimal?)t.MinQuantity).Min();

    /// <summary>Kiểm tra bảng giá theo số lượng của một báo giá; null = hợp lệ. <paramref name="basePrice"/>: đơn giá khi mua đủ.</summary>
    public static string? TierProblem(IEnumerable<RfqLine> lines, Func<int, decimal> basePrice, IReadOnlyCollection<QuoteTierPayload> tiers)
    {
        var byId = lines.ToDictionary(l => l.Id);
        if (tiers.Any(t => !byId.ContainsKey(t.RfqLineId))) return I18n.T("Giá theo số lượng có mặt hàng không hợp lệ.");
        foreach (var g in tiers.GroupBy(t => t.RfqLineId))
        {
            var l = byId[g.Key];
            if (basePrice(l.Id) <= 0) return I18n.T("\"{0}\": nhập đơn giá khi mua đủ trước khi khai giá theo số lượng.", l.Description);
            if (g.Any(t => t.MinQuantity <= 0 || t.MinQuantity >= l.Quantity || Math.Round(t.MinQuantity, 2) != t.MinQuantity || t.UnitPrice <= 0))
                return I18n.T("\"{0}\": mức số lượng phải lớn hơn 0, nhỏ hơn {1} và có đơn giá.", l.Description, l.Quantity.ToQty());
            if (g.Select(t => t.MinQuantity).Distinct().Count() != g.Count()) return I18n.T("\"{0}\": mức số lượng bị trùng.", l.Description);
            var prices = g.OrderBy(t => t.MinQuantity).Select(t => t.UnitPrice).Append(basePrice(l.Id)).ToList();
            if (prices.Zip(prices.Skip(1)).Any(p => p.Second > p.First)) return I18n.T("\"{0}\": mua nhiều hơn thì đơn giá không được cao hơn.", l.Description);
        }
        return null;
    }

    /// <summary>Xếp hạng các báo giá của một mặt hàng theo đơn giá áp dụng cho <paramref name="quantity"/> (mặc định: đủ số lượng)</summary>
    public static List<LineOffer> Offers(Rfq r, int lineId, IReadOnlyCollection<RfqVendor>? candidates = null, decimal? quantity = null)
    {
        var line = r.Lines.First(l => l.Id == lineId);
        var list = (candidates ?? Candidates(r)).Select(v => (V: v, Net: PriceOf(v, line, quantity ?? line.Quantity))).Where(x => x.Net > 0)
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
        var sub = g.Sum(p => Math.Round(p.Quantity * PriceOf(v, r.Lines.First(l => l.Id == p.LineId), p.Quantity), 0));
        return new VendorShare(v, g.Select(p => p.LineId).Distinct().Count(), sub, sub + Math.Round(sub * v.VatPercent / 100m, 0));
    }).OrderByDescending(s => s.Total).ThenBy(s => s.Quote.VendorId).ToList();

    /// <summary>Phần vẫn chưa có người nhận nếu chốt theo <paramref name="parts"/></summary>
    public static List<(RfqLine Line, decimal Quantity)> Left(Rfq r, IReadOnlyCollection<SplitPart> parts)
    {
        var need = Need(r);
        return r.Lines.OrderBy(l => l.SortOrder).Select(l => (l, Q: need.GetValueOrDefault(l.Id) - parts.Where(p => p.LineId == l.Id).Sum(p => p.Quantity))).Where(x => x.Q > 0).Select(x => (x.l, x.Q)).ToList();
    }

    /// <summary>Lỗi khiến phương án không trình được; rỗng = hợp lệ. <paramref name="allowRemainder"/>: người mua chủ động để lại phần chưa phân bổ.</summary>
    public static List<string> Validate(Rfq r, IReadOnlyCollection<SplitPart> parts, bool allowRemainder = false)
    {
        var errors = new List<string>();
        var candidates = Candidates(r);
        var need = Need(r);
        var lines = r.Lines.ToDictionary(l => l.Id);
        if (parts.Count == 0) { errors.Add(I18n.T("Chưa phân bổ mặt hàng nào.")); return errors; }
        if (parts.Any(p => p.Quantity < 0 || Math.Round(p.Quantity, 2) != p.Quantity)) errors.Add(I18n.T("Số lượng phải từ 0 trở lên và tối đa hai chữ số thập phân."));
        if (parts.Any(p => !lines.ContainsKey(p.LineId) || candidates.All(c => c.VendorId != p.VendorId)))
            errors.Add(I18n.T("Phương án có nhà cung cấp hoặc mặt hàng không hợp lệ."));
        if (errors.Count > 0) return errors;
        foreach (var p in parts)
        {
            var v = candidates.First(c => c.VendorId == p.VendorId);
            if (PriceOf(v, lines[p.LineId], p.Quantity) > 0) continue;
            errors.Add(PriceOf(v, p.LineId) <= 0 ? I18n.T("{0} không chào giá \"{1}\".", v.Vendor?.Name, lines[p.LineId].Description)
                : I18n.T("{0} chỉ nhận giao \"{1}\" từ {2}.", v.Vendor?.Name, lines[p.LineId].Description, MinQuantityOf(v, p.LineId).GetValueOrDefault().ToQty()));
        }
        var left = false;
        foreach (var l in r.Lines.OrderBy(l => l.SortOrder))
        {
            var sum = parts.Where(p => p.LineId == l.Id).Sum(p => p.Quantity); var want = need.GetValueOrDefault(l.Id);
            if (sum < want) left = true;
            if (sum > want || (sum < want && !allowRemainder)) errors.Add(I18n.T("\"{0}\": đã phân bổ {1}, cần đúng {2}.", l.Description, sum.ToQty(), want.ToQty()));
        }
        var vendors = parts.Select(p => p.VendorId).Distinct().ToList();
        if (errors.Count == 0 && candidates.FirstOrDefault(c => c.FullAwardOnly && vendors.Contains(c.VendorId)) is { } full && (vendors.Count > 1 || left))
            errors.Add(I18n.T("{0} chỉ nhận trọn gói, không nhận giao từng phần.", full.Vendor?.Name));
        if (errors.Count == 0 && IsFirst(r) && !left && vendors.Count < 2)
            errors.Add(I18n.T("Phương án chỉ có một nhà cung cấp. Dùng nút Đề xuất NCC này ở bảng so sánh."));
        return errors;
    }

    /// <summary>Lý do phải trình Giám đốc duyệt kết quả (ghi vào hồ sơ, giữ tiếng Việt); rỗng = được duyệt ngay</summary>
    public static List<string> ApprovalReasons(Rfq r, IReadOnlyCollection<SplitPart> parts, int minValidQuotes)
    {
        var reasons = new List<string>();
        var candidates = Candidates(r);
        var need = Need(r); var first = IsFirst(r);
        if (!first)
        {
            var gone = r.Awards.Where(a => a.State == RfqAwardState.Voided).Select(a => a.Vendor?.Name).Where(n => n != null).Distinct().ToList();
            reasons.Add("Chuyển phần chưa có NCC sau khi đã duyệt kết quả" + (gone.Count > 0 ? $" (đơn đã hủy: {string.Join(", ", gone)})" : ""));
        }
        else if (!r.AllowSplitAward) reasons.Add("Thư mời không nêu trước việc chia kết quả cho nhiều NCC");
        var left = Left(r, parts);
        if (left.Count > 0) reasons.Add("Để lại chưa chọn NCC: " + string.Join(", ", left.Select(x => $"{x.Line.Description} ({x.Quantity.ToQty()})")));
        foreach (var l in r.Lines.OrderBy(l => l.SortOrder).Where(l => need.ContainsKey(l.Id)))
        {
            var offers = Offers(r, l.Id, candidates, need[l.Id]);
            foreach (var p in parts.Where(p => p.LineId == l.Id))
                // không có trong bảng hạng: NCC chỉ có giá ở mức số lượng nhỏ hơn, cũng không phải báo giá tốt nhất
                if (offers.FirstOrDefault(o => o.Quote.VendorId == p.VendorId) is not { Rank: 1 })
                    reasons.Add($"{l.Description}: không chọn báo giá tốt nhất ({candidates.FirstOrDefault(c => c.VendorId == p.VendorId)?.Vendor?.Name}"
                        + (offers.FirstOrDefault(o => o.Quote.VendorId == p.VendorId) is { } o2 ? $" hạng {o2.Rank})" : ")"));
        }
        // đếm mọi báo giá đạt kỹ thuật có chào mặt hàng, kể cả NCC chỉ nhận trọn gói, vì họ vẫn tạo cạnh tranh về giá
        var thin = r.Lines.OrderBy(l => l.SortOrder).Where(l => parts.Any(p => p.LineId == l.Id)).Select(l => (l.Description, N: r.Vendors.Count(v => v.Responded && v.TechnicalPass == true && PriceOf(v, l.Id) > 0)))
            .Where(x => x.N < minValidQuotes).Select(x => $"{x.Description} ({x.N}/{minValidQuotes})").ToList();
        if (thin.Count > 0) reasons.Add("Không đủ báo giá hợp lệ: " + string.Join(", ", thin));
        if (first && left.Count == 0)
        {
            var total = Shares(r, parts).Sum(s => s.Total);
            var single = RfqEvaluation.Evaluate(r).Where(s => s.Valid).Select(s => (decimal?)s.Quote.GrandTotal).Min();
            if (single < total) reasons.Add($"Tổng giá trị {total.ToMoney()} đ cao hơn phương án một NCC thấp nhất {single.Value.ToMoney()} đ");
        }
        return reasons;
    }

    /// <summary>Các phương án để so sánh. Phương án trùng phân bổ với phương án trước thì bỏ.</summary>
    public static List<SplitScenario> Scenarios(Rfq r)
    {
        var res = new List<SplitScenario>();
        var need = Need(r);
        var all = Candidates(r);
        var candidates = all.Where(c => !c.FullAwardOnly).ToList();
        var wanted = r.Lines.OrderBy(l => l.SortOrder).Where(l => need.ContainsKey(l.Id)).ToList();
        if (wanted.Count == 0) return res;
        static string Sign(IEnumerable<SplitPart> p) => string.Join("|", p.OrderBy(x => x.LineId).ThenBy(x => x.VendorId).Select(x => $"{x.LineId}:{x.VendorId}:{x.Quantity:0.##}"));
        void Add(string key, string name, List<SplitPart>? parts, List<string>? missing = null)
        {
            if (parts == null || parts.Count == 0 || res.Any(s => Sign(s.Parts) == Sign(parts))) return;
            res.Add(new SplitScenario(key, name, parts, Shares(r, parts), missing ?? new()));
        }
        List<SplitPart> Whole(int vendorId) => wanted.Select(l => new SplitPart(l.Id, vendorId, need[l.Id])).ToList();

        if (IsFirst(r))
        {
            if (RfqEvaluation.Evaluate(r).FirstOrDefault(s => s.Rank == 1) is { } top) Add("single", "Một nhà cung cấp (hạng 1)", Whole(top.Quote.VendorId));
        }
        else if (all.Where(v => wanted.All(l => PriceOf(v, l, need[l.Id]) > 0)).Select(v => Whole(v.VendorId)).MinBy(p => Shares(r, p).Sum(s => s.Total)) is { } one)
            Add("single", "Một nhà cung cấp, giá thấp nhất", one);

        var offers = wanted.ToDictionary(l => l.Id, l => Offers(r, l.Id, candidates, need[l.Id]));
        var lines = wanted.Where(l => offers[l.Id].Count > 0).ToList();
        var missing = wanted.Except(lines).Select(l => l.Description).ToList();
        if (lines.Count == 0) return res;
        var best = lines.Select(l => new SplitPart(l.Id, offers[l.Id][0].Quote.VendorId, need[l.Id])).ToList();
        Add("best", "Tốt nhất từng mặt hàng", best, missing);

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
                    sum += o.GrossPrice * need[l.Id]; parts.Add(new SplitPart(l.Id, o.Quote.VendorId, need[l.Id]));
                }
                if (parts.Count == lines.Count && (min == null || sum < min)) { min = sum; pick = parts; }
            }
            Add("max" + n, n == 2 ? "Tối đa 2 nhà cung cấp, giá thấp nhất" : "Tối đa 3 nhà cung cấp, giá thấp nhất", pick, missing);
        }

        if (candidates.Any(c => c.LeadTimeDays.HasValue))
            Add("fast", "Giao nhanh nhất từng mặt hàng", lines.Select(l => new SplitPart(l.Id,
                offers[l.Id].OrderBy(o => o.Quote.LeadTimeDays ?? int.MaxValue).ThenBy(o => o.GrossPrice).First().Quote.VendorId, need[l.Id])).ToList(), missing);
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

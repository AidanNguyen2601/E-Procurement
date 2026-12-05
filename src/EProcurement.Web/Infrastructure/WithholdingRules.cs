using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

public record WithholdingResult(decimal Vat, decimal IncomeTax, string? Note, string? VatAccount, string? IncomeTaxAccount)
{
    public decimal Total => Vat + IncomeTax;
    public static readonly WithholdingResult None = new(0, 0, null, null, null);
}

/// <summary>Tính khấu trừ thuế trên giá trị thanh toán (Amount, đã gồm VAT hợp đồng); đơn giản hóa: thuế = tỷ lệ × giá trị thanh toán</summary>
public static class WithholdingCalc
{
    public static WithholdingResult Compute(TaxProfile profile, SupplyKind? supply, decimal baseAmount, IEnumerable<WithholdingRule> rules)
    {
        if (profile == TaxProfile.Domestic || baseAmount <= 0) return WithholdingResult.None;
        var r = rules.FirstOrDefault(x => x.IsActive && x.Profile == profile && (profile != TaxProfile.ForeignContractor || x.Supply == (supply ?? SupplyKind.Services)));
        if (r == null || baseAmount < r.Threshold) return WithholdingResult.None;
        var vat = Math.Round(baseAmount * r.VatRate / 100m, 0); var inc = Math.Round(baseAmount * r.IncomeTaxRate / 100m, 0);
        if (vat + inc == 0) return WithholdingResult.None;
        var label = profile == TaxProfile.ForeignContractor ? $"Thuế nhà thầu: GTGT {r.VatRate:0.##}% + TNDN {r.IncomeTaxRate:0.##}%" : $"Thuế TNCN {r.IncomeTaxRate:0.##}%";
        return new WithholdingResult(vat, inc, label, r.VatAccount, r.IncomeTaxAccount);
    }

    /// <summary>Bộ tỷ lệ mặc định để tham khảo (kế toán thuế xác nhận)</summary>
    public static List<WithholdingRule> Defaults() => new()
    {
        new() { Profile = TaxProfile.ForeignContractor, Supply = SupplyKind.Goods, VatRate = 1, IncomeTaxRate = 1, VatAccount = "3331-FCT", IncomeTaxAccount = "3335-FCT", Note = "Tham khảo – xác nhận theo hợp đồng và quy định hiện hành" },
        new() { Profile = TaxProfile.ForeignContractor, Supply = SupplyKind.Services, VatRate = 5, IncomeTaxRate = 5, VatAccount = "3331-FCT", IncomeTaxAccount = "3335-FCT", Note = "Tham khảo – xác nhận theo hợp đồng và quy định hiện hành" },
        new() { Profile = TaxProfile.ForeignContractor, Supply = SupplyKind.Construction, VatRate = 3, IncomeTaxRate = 2, VatAccount = "3331-FCT", IncomeTaxAccount = "3335-FCT", Note = "Tham khảo – xây lắp có bao thầu nguyên vật liệu" },
        new() { Profile = TaxProfile.ForeignContractor, Supply = SupplyKind.Other, VatRate = 2, IncomeTaxRate = 2, VatAccount = "3331-FCT", IncomeTaxAccount = "3335-FCT", Note = "Tham khảo – vận tải và hoạt động khác" },
        new() { Profile = TaxProfile.IndividualResident, VatRate = 0, IncomeTaxRate = 10, Threshold = 2_000_000, IncomeTaxAccount = "3335-TNCN", Note = "Tham khảo – khấu trừ 10% khi mỗi lần chi từ 2.000.000 đ" },
        new() { Profile = TaxProfile.IndividualNonResident, VatRate = 0, IncomeTaxRate = 20, IncomeTaxAccount = "3335-TNCN", Note = "Tham khảo – khấu trừ 20% trên toàn bộ khoản chi" },
    };
}

public class WithholdingService
{
    private readonly EProcDbContext _db;
    public WithholdingService(EProcDbContext db) => _db = db;

    /// <summary>Nạp bộ tỷ lệ của pháp nhân hiện tại; lần đầu tạo bộ mặc định</summary>
    public async Task<List<WithholdingRule>> RulesAsync()
    {
        var rules = await _db.WithholdingRules.ToListAsync();
        if (rules.Count > 0) return rules;
        rules = WithholdingCalc.Defaults();
        _db.WithholdingRules.AddRange(rules);
        await _db.SaveChangesAsync();
        return rules;
    }

    public async Task<WithholdingResult> PreviewAsync(Vendor v, decimal baseAmount) => WithholdingCalc.Compute(v.TaxProfile, v.SupplyKind, baseAmount, await RulesAsync());

    /// <summary>Áp dụng vào đề nghị thanh toán khi duyệt (một lần): trừ thuế khỏi số thực chi</summary>
    public async Task ApplyAsync(Payment p, Vendor v)
    {
        if (p.FctVatAmount + p.FctCitAmount + p.PitAmount > 0) return;
        var r = await PreviewAsync(v, p.Amount);
        if (r.Total <= 0) return;
        // Không khấu trừ quá số thực chi còn lại
        var cap = Math.Max(0, p.NetAmount); var vat = Math.Min(r.Vat, cap); var inc = Math.Min(r.IncomeTax, cap - vat);
        if (v.TaxProfile == TaxProfile.ForeignContractor) { p.FctVatAmount = vat; p.FctCitAmount = inc; } else p.PitAmount = inc;
        p.NetAmount -= vat + inc; p.WithholdingNote = r.Note;
    }
}

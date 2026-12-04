using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Data;

/// <summary>
/// Dữ liệu mẫu cho nhóm tính năng giá trị kinh doanh (ưu tiên B): tỷ giá, điều khoản – nghĩa vụ – KPI của hợp đồng mẫu, tiết kiệm đã xác nhận.
/// Nguồn tỷ giá đánh dấu "Dữ liệu mẫu" để gỡ riêng; các bảng con của hợp đồng mẫu tự xóa theo hợp đồng.
/// </summary>
public static class SampleValue
{
    public const string RateSource = "Dữ liệu mẫu";
    private const string P = SampleDataSeeder.Prefix;

    public static async Task<List<string>> LoadAsync(EProcDbContext db)
    {
        var done = new List<string>();
        var admin = await db.Users.Where(u => u.Role == AppRoles.Admin).OrderBy(u => u.Id).FirstAsync();
        var accountant = await db.Users.FirstOrDefaultAsync(u => u.Role == AppRoles.Accountant) ?? admin;

        // 1) Tỷ giá 9 tháng gần nhất
        if (!await db.ExchangeRates.AnyAsync())
        {
            var rnd = new Random(26);
            var today = DateTime.Today;
            foreach (var (cur, start) in new[] { ("USD", 25_100m), ("EUR", 27_300m), ("JPY", 165m) })
                for (var m = 8; m >= 0; m--)
                {
                    var d = new DateTime(today.Year, today.Month, 1).AddMonths(-m).AddDays(4);
                    if (d > today) d = today;
                    var rate = Math.Round(start * (1 + (decimal)(rnd.NextDouble() - 0.4) * 0.03m * (9 - m) / 4), cur == "JPY" ? 2 : 0);
                    db.ExchangeRates.Add(new ExchangeRate { Currency = cur, Date = d, Rate = rate, Source = RateSource });
                }
            await db.SaveChangesAsync(); done.Add("27 tỷ giá USD / EUR / JPY");
        }

        // 2) Điều khoản, nghĩa vụ, KPI cho các hợp đồng mẫu
        var contracts = await db.Contracts.Where(c => c.Number.StartsWith(P) && !c.Clauses.Any()).OrderBy(c => c.Id).Take(8).ToListAsync();
        var templates = await db.ClauseTemplates.Where(t => t.IsActive).OrderBy(t => t.Code).ToListAsync();
        var n = 0;
        foreach (var c in contracts)
        {
            var take = n % 3 == 2 ? templates.Where(t => t.IsMandatory).Skip(1).ToList() : templates.Where(t => t.IsMandatory).ToList();   // một hợp đồng cố ý thiếu 1 điều khoản bắt buộc
            var so = 0;
            foreach (var t in take)
            {
                var dev = n % 4 == 1 && so == 1;
                db.ContractClauses.Add(new ContractClause
                {
                    Contract = c, TemplateId = t.Id, Title = t.Title, TemplateVersion = t.Version, SortOrder = so++, Deviates = dev,
                    Text = dev ? t.Text + " Hai bên thống nhất nới thời hạn thanh toán thêm 15 ngày theo thương lượng." : t.Text
                });
            }
            db.ContractObligations.Add(new ContractObligation { Contract = c, Title = "Nhà cung cấp nộp bảo đảm thực hiện hợp đồng", Party = ObligationParty.Vendor, DueDate = c.SignedDate.AddDays(14), Status = ObligationStatus.Done, CompletedAt = c.SignedDate.AddDays(10) });
            db.ContractObligations.Add(new ContractObligation { Contract = c, Title = "Báo cáo bảo trì định kỳ hằng quý", Party = ObligationParty.Vendor, DueDate = DateTime.Today.AddDays(n % 2 == 0 ? -6 : 18), RepeatMonths = 3, Status = ObligationStatus.Open });
            db.ContractObligations.Add(new ContractObligation { Contract = c, Title = "Bên mua cung cấp mặt bằng / quyền truy cập hệ thống", Party = ObligationParty.Buyer, DueDate = DateTime.Today.AddDays(35), Status = ObligationStatus.Open });
            var k = new ContractKpi { Contract = c, Name = "Thời gian xử lý sự cố", Unit = "giờ", Target = 4, HigherIsBetter = false, PenaltyPercent = 0.5m };
            var k2 = new ContractKpi { Contract = c, Name = "Tỷ lệ giao hàng đúng hẹn", Unit = "%", Target = 95, HigherIsBetter = true, PenaltyPercent = 0 };
            db.ContractKpis.AddRange(k, k2);
            var mo = DateTime.Today;
            db.ContractKpiReadings.AddRange(
                new ContractKpiReading { Kpi = k, Period = mo.AddMonths(-3).ToString("yyyy-MM"), Value = 3.2m, EnteredById = accountant.Id },
                new ContractKpiReading { Kpi = k, Period = mo.AddMonths(-2).ToString("yyyy-MM"), Value = n % 2 == 0 ? 5.5m : 3.8m, EnteredById = accountant.Id, Note = n % 2 == 0 ? "Sự cố máy chủ tuần 2" : null },
                new ContractKpiReading { Kpi = k, Period = mo.AddMonths(-1).ToString("yyyy-MM"), Value = 3.9m, EnteredById = accountant.Id },
                new ContractKpiReading { Kpi = k2, Period = mo.AddMonths(-2).ToString("yyyy-MM"), Value = 97, EnteredById = accountant.Id },
                new ContractKpiReading { Kpi = k2, Period = mo.AddMonths(-1).ToString("yyyy-MM"), Value = n % 3 == 0 ? 91 : 96, EnteredById = accountant.Id });
            if (n == 0) c.RenewalNoticeDays = 120;   // hợp đồng đầu tiên sớm vào sổ gia hạn
            n++;
        }
        if (n > 0) { await db.SaveChangesAsync(); done.Add($"điều khoản, nghĩa vụ và KPI cho {n} hợp đồng"); }

        // 3) Hợp đồng ngoại tệ mẫu
        var fx = await db.Contracts.Where(c => c.Number == P + "HD-2026-002" && c.ForeignCurrency == null).FirstOrDefaultAsync();
        var usd = await db.ExchangeRates.Where(r => r.Currency == "USD").OrderBy(r => r.Date).FirstOrDefaultAsync();
        if (fx != null && usd != null)
        {
            fx.ForeignCurrency = "USD"; fx.ExchangeRateAtSigning = usd.Rate; fx.ForeignAmount = Math.Round(fx.Value / usd.Rate, 2);
            await db.SaveChangesAsync(); done.Add("hợp đồng ngoại tệ (USD)");
        }

        // 3b) Gói nhiều lĩnh vực: gói xây lắp có thêm hạng mục thiết bị (lĩnh vực chính Xây lắp + Hàng hóa)
        var mixed = await db.ProcurementPackages.Include(p => p.ExtraFields).FirstOrDefaultAsync(p => p.Number == P + "GM-XD-001" && p.Field == "Xây lắp");
        if (mixed != null && mixed.ExtraFields.Count == 0) { mixed.ExtraFields.Add(new PackageField { Field = "Hàng hóa" }); await db.SaveChangesAsync(); done.Add("gói nhiều lĩnh vực (Xây lắp + Hàng hóa)"); }

        // 4) Tiết kiệm: đồng bộ từ các gói và xác nhận một phần
        var sync = await Savings.SyncAsync(db, admin.Id);
        var pending = await db.SavingsEntries.Where(e => e.Status == SavingsStatus.Identified && e.IsAuto).OrderBy(e => e.Id).Take(12).ToListAsync();
        foreach (var e in pending) { e.Status = SavingsStatus.Validated; e.ValidatedById = accountant.Id; e.ValidatedAt = DateTime.Now; }
        await db.SaveChangesAsync();
        done.Add($"{sync.Created + sync.Updated} khoản tiết kiệm (đã xác nhận {pending.Count})");
        return done;
    }

    public static async Task RemoveAsync(EProcDbContext db)
    {
        var cIds = await db.Contracts.Where(c => c.Number.StartsWith(P)).Select(c => c.Id).ToListAsync();
        var kIds = await db.ContractKpis.Where(k => cIds.Contains(k.ContractId)).Select(k => k.Id).ToListAsync();
        db.ContractKpiReadings.RemoveRange(await db.ContractKpiReadings.Where(r => kIds.Contains(r.KpiId)).ToListAsync());
        db.ContractKpis.RemoveRange(await db.ContractKpis.Where(k => cIds.Contains(k.ContractId)).ToListAsync());
        db.ContractObligations.RemoveRange(await db.ContractObligations.Where(o => cIds.Contains(o.ContractId)).ToListAsync());
        db.ContractClauses.RemoveRange(await db.ContractClauses.Where(c => cIds.Contains(c.ContractId)).ToListAsync());
        await db.SaveChangesAsync();
        db.ExchangeRates.RemoveRange(await db.ExchangeRates.Where(r => r.Source == RateSource).ToListAsync());
        db.SavingsEntries.RemoveRange(await db.SavingsEntries.Where(e => e.Title.StartsWith(P)).ToListAsync());
        await db.SaveChangesAsync();
    }
}

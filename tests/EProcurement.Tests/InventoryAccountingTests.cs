using System.Security.Claims;
using EProcurement.Web.Controllers;
using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace EProcurement.Tests;

/// <summary>Bút toán kho, ngân sách cho hàng xuất kho, mã GS1, chống gửi trùng từ điện thoại</summary>
public class InventoryAccountingTests
{
    private static readonly DateTime Today = DateTime.Today;

    /// <summary>Tồn đầu 10 cái giá 1.000 (nhóm VPP); xuất 3 cho Phòng Kỹ thuật và kiểm kê thiếu 1, thừa 2 – tháng trước, đã khóa sổ</summary>
    private static async Task<(EProcDbContext Db, int Item, DateTime Day)> SetupAsync(bool close = true)
    {
        var db = TestDb.Create();
        var (user, _, _, _, _, paper) = TestDb.Seed(db);
        var day = InventoryLock.MonthEnd(Today.AddMonths(-1)).AddDays(-2);
        db.AddRange(new ItemStockPolicy { CompanyId = 1, ItemId = paper.Id, Opening = 10, OpeningUnitCost = 1000, TrackFrom = day.AddDays(-5), IsActive = true },
            new StockMovement { CompanyId = 1, ItemId = paper.Id, Type = StockMovementType.Issue, Quantity = 3, Date = day, Department = "Phòng Kỹ thuật", UserId = user.Id },
            new StockMovement { CompanyId = 1, ItemId = paper.Id, Type = StockMovementType.Adjust, Quantity = -1, Date = day, UserId = user.Id },
            new StockMovement { CompanyId = 1, ItemId = paper.Id, Type = StockMovementType.Adjust, Quantity = 2, Date = day.AddDays(1), UserId = user.Id });
        if (close) db.Add(new InventoryClose { CompanyId = 1, PeriodEnd = InventoryLock.MonthEnd(day), ClosedById = user.Id });
        await db.SaveChangesAsync();
        return (db, paper.Id, day);
    }

    private static AccountingExportService Export(EProcDbContext db) => new(db, new SettingsStore(db, new MemoryCache(new MemoryCacheOptions())));

    [Fact]
    public void Stock_entries_charge_departments_and_post_stocktake_differences()
    {
        var s = new AccountingSettings { DepartmentAccounts = "Phân xưởng 1=6272", CategoryAccounts = "VPP=153" };
        var r = AccountingRules.ForStock(new[]
        {
            new AccountingRules.StockMove(1, Today, StockMovementType.Issue, 2, 500, "Phân xưởng 1", "VPP", "XK-1", "Kho"),
            new AccountingRules.StockMove(2, Today, StockMovementType.Issue, 1, 300, "Phân xưởng 1", "VPP", "XK-1", "Kho"),   // gộp cùng chứng từ
            new AccountingRules.StockMove(3, Today, StockMovementType.Issue, 1, 100, "Phòng Kế toán", null, "XK-2", "Kho"),
            new AccountingRules.StockMove(4, Today, StockMovementType.Adjust, -1, 70, null, "VPP", "KK-1", "Kho"),
            new AccountingRules.StockMove(5, Today, StockMovementType.Adjust, 2, 140, null, "VPP", "KK-1", "Kho"),
        }, s);
        Assert.True(r.Ok);
        Assert.Equal(new[] { "6272/153:800", "642/156:100", "1381/153:70", "153/3381:140" }, r.Lines.Select(l => $"{l.Debit}/{l.Credit}:{l.Amount:0}"));
    }

    [Fact]
    public async Task Only_closed_periods_are_exported_and_each_movement_once()
    {
        var (db, _, day) = await SetupAsync(close: false);
        var p = await Export(db).BuildAsync(day.AddDays(-10), Today);
        Assert.Empty(p.MovementIds);
        Assert.Equal(3, p.MovementsNotClosed);

        db.Add(new InventoryClose { CompanyId = 1, PeriodEnd = InventoryLock.MonthEnd(day), ClosedById = 1 }); await db.SaveChangesAsync();
        p = await Export(db).BuildAsync(day.AddDays(-10), Today);
        Assert.Equal(3, p.MovementIds.Count);
        Assert.Equal(new[] { 3000m, 1000m, 2000m }, p.Lines.Select(l => l.Amount));   // xuất 3 × 1.000, thiếu 1, thừa 2
        var b = await Export(db).CommitAsync(p, day.AddDays(-10), Today, 1, null);   // đánh dấu đã xuất: không bị khóa sổ chặn
        Assert.Equal(3, b.StockMovementCount);
        Assert.Empty((await Export(db).BuildAsync(day.AddDays(-10), Today)).MovementIds);
        Assert.Equal(3, (await Export(db).BuildAsync(day.AddDays(-10), Today, b.Id)).MovementIds.Count);
    }

    [Fact]
    public async Task With_the_setting_on_stock_issued_counts_against_the_receiving_department_budget()
    {
        var (db, item, day) = await SetupAsync();
        db.Add(new Budget { CompanyId = 1, Year = day.Year, Department = "Phòng Kỹ thuật", Amount = 5000 }); await db.SaveChangesAsync();
        Assert.Equal(0, (await new BudgetService(db).StatusAsync(day.Year)).Single().Used);   // mặc định tắt
        var on = Options.Create(new ProcurementSettings { StockIssuesUseBudget = true });
        var st = (await new BudgetService(db, on).StatusAsync(day.Year)).Single();
        Assert.Equal((3000m, 2000m), (st.Issued, st.Available));
        var request = new StockRequest { CompanyId = 1, Department = "Phòng Kỹ thuật", NeededDate = day, Lines = { new StockRequestLine { ItemId = item, Quantity = 3 } } };
        var check = await new BudgetService(db, on).CheckAsync(request);
        Assert.NotNull(BudgetService.Problem(check!));   // 3 × 1.000 > còn 2.000
        Assert.Null(await new BudgetService(db).CheckAsync(request));
    }

    [Fact]
    public void Gs1_codes_are_read_in_both_forms()
    {
        var a = Gs1.Parse("]d2010893456789012417270131101A23\u001d21SN9");
        Assert.Equal(("08934567890124", "1A23", new DateTime(2027, 1, 31), "SN9"), (a!.Gtin, a.Lot, a.Expiry, a.Serial));
        Assert.Equal(("L-7", new DateTime(2027, 2, 28)), (Gs1.Parse("(01)08934567890124(17)270200(10)L-7")!.Lot, Gs1.Parse("(01)08934567890124(17)270200(10)L-7")!.Expiry));
        Assert.Null(Gs1.Parse("8934567890124"));
        Assert.Contains("8934567890124", Gs1.LookupCodes("(01)08934567890124(10)A"));
        Assert.Equal(new[] { "VT01" }, Gs1.LookupCodes("VT01"));
        Assert.Null(Gs1.Date("271301"));
    }

    private static async Task<IActionResult?> RunAsync(EProcDbContext db, string key, string path, Func<IActionResult> action)
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "7") }, "t")), RequestServices = TestServices.Create(db) };
        http.Request.Path = path; http.Request.Headers[IdempotentAttribute.Header] = key;
        var ctx = new ActionExecutingContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), new List<IFilterMetadata>(), new Dictionary<string, object?>(), new object());
        var ran = false;
        await new IdempotentAttribute().OnActionExecutionAsync(ctx, () =>
        {
            ran = true;
            return Task.FromResult(new ActionExecutedContext(ctx, new List<IFilterMetadata>(), new object()) { Result = action() });
        });
        return ran ? null : ctx.Result;
    }

    [Fact]
    public async Task A_resent_mobile_action_returns_the_first_result_without_running_again()
    {
        var db = TestDb.Create();
        var runs = 0;
        IActionResult Act() { runs++; return new OkObjectResult(new { number = "GRN-1" }); }
        Assert.Null(await RunAsync(db, "k1", "/api/mobile/transfers", Act));
        var replay = await RunAsync(db, "k1", "/api/mobile/transfers", Act) as ContentResult;
        Assert.Equal(1, runs);
        Assert.Equal((200, "{\"number\":\"GRN-1\"}"), (replay!.StatusCode!.Value, replay.Content));
        Assert.Equal(422, ((ObjectResult)(await RunAsync(db, "k1", "/api/mobile/stock-requests", Act))!).StatusCode);   // cùng mã, việc khác
        Assert.Null(await RunAsync(db, "k2", "/api/mobile/transfers", () => new StatusCodeResult(500)));
        Assert.Null(await RunAsync(db, "k2", "/api/mobile/transfers", Act));   // lỗi 5xx không lưu: được làm lại
        Assert.Equal(2, runs);
    }
}

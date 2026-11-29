using System.Text.Json;
using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;

namespace EProcurement.Tests;

public class InventoryChannelTests
{
    private static ItemStockPolicy P(decimal rop, decimal safety, decimal qty) => new() { ReorderPoint = rop, SafetyStock = safety, ReorderQty = qty };

    [Fact]
    public void Stock_state_uses_on_hand_for_safety_and_position_for_reorder()
    {
        var p = P(50, 20, 100);
        Assert.Equal(StockState.Ok, Stock.Classify(80, 0, p));
        Assert.Equal(StockState.Reorder, Stock.Classify(40, 0, p));        // chạm điểm đặt
        Assert.Equal(StockState.Ok, Stock.Classify(40, 100, p));           // đã có hàng đang về
        Assert.Equal(StockState.Critical, Stock.Classify(15, 200, p));     // dưới tồn an toàn dù đang về nhiều
        Assert.Equal(StockState.Ok, Stock.Classify(0, 0, P(0, 0, 0)));     // chưa đặt chính sách
    }

    [Fact]
    public void Suggested_quantity_is_lot_multiple_that_clears_the_reorder_point()
    {
        Assert.Equal(0, Stock.Suggest(80, 0, P(50, 20, 100)));
        Assert.Equal(100, Stock.Suggest(40, 0, P(50, 20, 100)));
        Assert.Equal(200, Stock.Suggest(10, 0, P(150, 5, 100)));           // 10+100=110 ≤ 150 → thêm một lô
        Assert.Equal(70, Stock.Suggest(30, 0, P(50, 10, 0)));              // không có lô: đạt 2 × điểm đặt (100)
    }

    [Fact]
    public void On_hand_combines_opening_receipts_issues_and_adjustments()
    {
        var p = new ItemStockPolicy { Opening = 100 };
        var moves = new[] { new StockMovement { Type = StockMovementType.Issue, Quantity = 30 }, new StockMovement { Type = StockMovementType.Issue, Quantity = 20 }, new StockMovement { Type = StockMovementType.Adjust, Quantity = -5 }, new StockMovement { Type = StockMovementType.Adjust, Quantity = 2 } };
        Assert.Equal(100 + 60 - 50 - 5 + 2, Stock.OnHand(p, 60, moves));
        Assert.Null(Stock.DaysOfCover(100, 0)); Assert.Equal(100, Stock.DaysOfCover(100, 30));
    }

    [Fact]
    public void Forecast_needs_enough_history_and_follows_a_flat_series()
    {
        Assert.Null(DemandForecast.Run(new decimal[] { 10, 12, 11 }));
        var flat = DemandForecast.Run(new decimal[] { 100, 100, 100, 100, 100, 100 })!;
        Assert.All(flat.Forecast, f => Assert.Equal(100, f)); Assert.Equal(0, flat.Mae);
    }

    [Fact]
    public void Forecast_picks_a_trend_aware_method_for_a_rising_series_and_never_goes_negative()
    {
        var up = DemandForecast.Run(new decimal[] { 10, 20, 30, 40, 50, 60, 70, 80 })!;
        Assert.True(up.Forecast[0] > 80, $"{up.Method}: {up.Forecast[0]}");               // xu hướng tăng → vượt giá trị cuối
        var down = DemandForecast.Run(new decimal[] { 80, 60, 40, 20, 10, 5, 0, 0 })!;
        Assert.All(down.Forecast, f => Assert.True(f >= 0));
    }

    [Fact]
    public void Monthly_series_buckets_events_and_ignores_the_current_and_old_months()
    {
        var today = new DateTime(2026, 6, 15);
        var s = DemandForecast.MonthlySeries(new[] { (new DateTime(2026, 5, 3), 10m), (new DateTime(2026, 5, 20), 5m), (new DateTime(2026, 6, 2), 99m), (new DateTime(2025, 6, 10), 7m), (new DateTime(2024, 1, 1), 50m) }, today, 12);
        Assert.Equal(12, s.Length); Assert.Equal(7, s[0]); Assert.Equal(15, s[11]);
        Assert.Equal(7 + 15, s.Sum());   // tháng hiện tại (6/2026) nằm ngoài chuỗi 12 tháng trước đó
    }

    [Fact]
    public void Suggested_policy_adds_safety_stock_proportional_to_variability()
    {
        var calm = DemandForecast.Run(new decimal[] { 100, 100, 100, 100, 100, 100 })!;
        var (rop, safety) = DemandForecast.SuggestPolicy(calm, 30);
        Assert.Equal(0, safety); Assert.Equal(100, rop);                                    // 100/tháng × 30 ngày
        var noisy = DemandForecast.Run(new decimal[] { 20, 180, 40, 160, 30, 170, 50, 150 })!;
        var (rop2, safety2) = DemandForecast.SuggestPolicy(noisy, 30);
        Assert.True(safety2 > 0 && rop2 > safety2);
    }

    [Theory]
    [InlineData("https://contoso.webhook.office.com/webhookb2/abc", false, true)] [InlineData("https://prod-12.southeastasia.logic.azure.com:443/workflows/x", false, true)]
    [InlineData("https://evil.example.com/hook", false, false)] [InlineData("http://contoso.webhook.office.com/x", false, false)] [InlineData("https://127.0.0.1/x", false, false)]
    [InlineData("https://evil.example.com/hook", true, true)]
    public void Teams_url_must_be_a_microsoft_https_host(string url, bool allowAny, bool ok) => Assert.Equal(ok, Channels.TeamsUrlError(url, allowAny) == null);

    [Fact]
    public void Only_urgent_notifications_go_out_unless_reminders_are_enabled()
    {
        var s = new ChannelSettings();
        Assert.True(Channels.Wanted(NotificationKind.Action, s)); Assert.True(Channels.Wanted(NotificationKind.Warning, s));
        Assert.False(Channels.Wanted(NotificationKind.Info, s)); Assert.False(Channels.Wanted(NotificationKind.Reminder, s));
        s.IncludeReminders = true; Assert.True(Channels.Wanted(NotificationKind.Reminder, s)); Assert.False(Channels.Wanted(NotificationKind.Info, s));
    }

    [Fact]
    public void Channel_payloads_are_valid_json_with_expected_shape()
    {
        using var t = JsonDocument.Parse(Channels.TeamsPayload("Tiêu đề", "Nội dung", "https://eproc.local/Inventory/Item/1", true));
        var att = t.RootElement.GetProperty("attachments")[0];
        Assert.Equal("application/vnd.microsoft.card.adaptive", att.GetProperty("contentType").GetString());
        Assert.Equal("Action.OpenUrl", att.GetProperty("content").GetProperty("actions")[0].GetProperty("type").GetString());
        using var noLink = JsonDocument.Parse(Channels.TeamsPayload("x", null, null, false)); Assert.False(noLink.RootElement.GetProperty("attachments")[0].GetProperty("content").TryGetProperty("actions", out _));
        using var z = JsonDocument.Parse(Channels.ZaloPayload("123", new string('a', 3000)));
        Assert.Equal("123", z.RootElement.GetProperty("recipient").GetProperty("user_id").GetString()); Assert.Equal(1900, z.RootElement.GetProperty("message").GetProperty("text").GetString()!.Length);
    }

    [Fact]
    public void Zalo_success_is_error_zero_and_links_need_a_base_url()
    {
        Assert.Null(Channels.ZaloError("{\"error\":0,\"message\":\"Success\"}"));
        Assert.Contains("-216", Channels.ZaloError("{\"error\":-216,\"message\":\"Access token is invalid\"}"));
        Assert.NotNull(Channels.ZaloError("không phải json"));
        Assert.Null(Channels.Link("", "/x")); Assert.Equal("https://eproc.local/Inventory/Item/5", Channels.Link("https://eproc.local/", "/Inventory/Item/5")); Assert.Null(Channels.Link("javascript:alert(1)", "/x"));
    }
}

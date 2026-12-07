using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Xunit;

namespace EProcurement.Tests;

public class DashboardTests
{
    private static WidgetItem W(string type, int width = 6, string id = "", Dictionary<string, string>? p = null) => new() { Type = type, Width = width, Id = id, Params = p ?? new() };

    [Fact]
    public void Catalog_keys_are_unique_and_defaults_are_valid_options()
    {
        Assert.Equal(Dashboards.Catalog.Count, Dashboards.Catalog.Select(t => t.Key).Distinct().Count());
        foreach (var t in Dashboards.Catalog)
        {
            Assert.Contains(t.Width, Dashboards.Widths);
            foreach (var p in t.Params) Assert.Contains(p.Options, o => o.Value == p.Default);
        }
    }

    [Theory]
    [InlineData(AppRoles.Requester)] [InlineData(AppRoles.Approver)] [InlineData(AppRoles.Accountant)] [InlineData(AppRoles.Buyer)] [InlineData(AppRoles.Director)] [InlineData(AppRoles.Admin)]
    public void System_default_only_contains_widgets_the_role_may_see(string role) =>
        Assert.All(Dashboards.SystemDefault(role), w => Assert.True(Dashboards.Type(w.Type)!.VisibleToRole(role), w.Type));

    [Fact]
    public void Spend_widgets_are_hidden_from_requesters_and_my_requests_takes_the_full_row()
    {
        var req = Dashboards.SystemDefault(AppRoles.Requester);
        Assert.DoesNotContain(req, w => w.Type.StartsWith("kpi-spend") || w.Type is "top-vendors" or "open-orders" or "kpi-approvals");
        Assert.Equal(12, req.Single(w => w.Type == "my-requests").Width);
        var buyer = Dashboards.SystemDefault(AppRoles.Buyer);
        Assert.Contains(buyer, w => w.Type == "open-orders"); Assert.Equal(6, buyer.Single(w => w.Type == "my-requests").Width);
    }

    [Fact]
    public void Sanitize_drops_unknown_types_and_duplicates_but_allows_several_report_widgets()
    {
        var r = Dashboards.Sanitize(new[] { W("tasks"), W("hack"), W("tasks"), null, W("report", id: "a"), W("report", id: "a") });
        Assert.Equal(new[] { "tasks", "report", "report" }, r.Select(w => w.Type).ToArray());
        Assert.Equal(3, r.Select(w => w.Id).Distinct().Count());
    }

    [Fact]
    public void Sanitize_replaces_values_outside_the_allowed_lists()
    {
        var r = Dashboards.Sanitize(new[]
        {
            W("spend-trend", width: 7, p: new() { ["months"] = "99999", ["extra"] = "x" }),
            W("report", width: 12, id: "<script>", p: new() { ["report"] = "-3", ["rows"] = "50", ["view"] = "pie" }),
            W("my-requests", p: new() { ["rows"] = "15" })
        });
        Assert.Equal(5, r[0].Width); Assert.Equal("6", r[0].P("months")); Assert.False(r[0].Params.ContainsKey("extra"));
        Assert.Equal("script", r[1].Id); Assert.False(r[1].Params.ContainsKey("report")); Assert.Equal("50", r[1].P("rows")); Assert.Equal("table", r[1].P("view"));
        Assert.Equal("15", r[2].P("rows"));
    }

    [Fact]
    public void Sanitize_limits_count_and_title_length()
    {
        var many = Enumerable.Range(0, 100).Select(i => W("report", id: "r" + i)).ToList();
        many[0].Title = new string('x', 200);
        var r = Dashboards.Sanitize(many);
        Assert.Equal(Dashboards.MaxWidgets, r.Count); Assert.Equal(60, r[0].Title!.Length);
    }

    [Fact]
    public void Layout_round_trips_through_json_and_bad_json_is_rejected()
    {
        var items = new List<WidgetItem> { W("tasks", 12, "t"), W("report", 8, "r1", new() { ["report"] = "4", ["view"] = "bar", ["rows"] = "20" }) };
        items[1].Title = "Chi tiêu theo NCC";
        var back = Dashboards.Parse(Dashboards.Serialize(items))!;
        Assert.Equal(2, back.Count); Assert.Equal((8, "4", "bar", "20", "Chi tiêu theo NCC"), (back[1].Width, back[1].P("report"), back[1].P("view"), back[1].P("rows"), back[1].Title));
        Assert.Null(Dashboards.Parse("{bad")); Assert.Null(Dashboards.Parse("")); Assert.Null(Dashboards.Parse(new string('a', 30_000)));
        Assert.Empty(Dashboards.Parse("[]")!);                       // bố cục trống là hợp lệ (người dùng bỏ hết widget)
    }
}

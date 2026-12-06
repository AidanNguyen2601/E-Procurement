using EProcurement.Web.Infrastructure;
using Microsoft.Extensions.Caching.Memory;
using Xunit;

namespace EProcurement.Tests;

public class GlossaryEditTests
{
    private static GlossaryTermEdit Good(string abbr = "XYZ") => new() { Abbr = abbr, Group = "Nhóm riêng", Full = "Từ riêng", English = "Mine", Meaning = "Nghĩa", Steps = "Bước 1\nBước 2", Url = "/PurchaseOrders", UrlLabel = "Mở" };

    [Fact]
    public void No_edits_means_the_built_in_content()
    {
        var v = GlossaryMerge.Build(new GlossarySettings());
        Assert.Equal(Glossary.Terms.Count, v.Terms.Count); Assert.Equal(Glossary.Processes.Count, v.Processes.Count); Assert.Equal(Glossary.Groups.Length, v.Groups.Count);
    }

    [Fact]
    public void Override_hide_and_custom_term_merge_correctly()
    {
        var s = new GlossarySettings();
        var po = GlossaryMerge.ToEdit(Glossary.Terms.First(t => t.Abbr == "PO")); po.Meaning = "Nghĩa đã sửa"; s.Terms.Add(po);
        var pr = GlossaryMerge.ToEdit(Glossary.Terms.First(t => t.Abbr == "PR")); pr.Hidden = true; s.Terms.Add(pr);
        s.Terms.Add(Good());
        var v = GlossaryMerge.Build(s);
        Assert.Equal("Nghĩa đã sửa", v.Terms.Single(t => t.Abbr == "PO").Meaning);
        Assert.DoesNotContain(v.Terms, t => t.Abbr == "PR");
        Assert.Equal(Glossary.Terms.Count, v.Terms.Count);                 // -1 ẩn, +1 thêm
        Assert.Contains("Nhóm riêng", v.Groups);
        Assert.Equal(new[] { "Bước 1", "Bước 2" }, v.Terms.Single(t => t.Abbr == "XYZ").Steps);
    }

    [Fact]
    public void Identical_override_is_dropped_but_hidden_one_is_kept()
    {
        var s = new GlossarySettings();
        s.Terms.Add(GlossaryMerge.ToEdit(Glossary.Terms[0]));
        var h = GlossaryMerge.ToEdit(Glossary.Terms[1]); h.Hidden = true; s.Terms.Add(h);
        GlossaryMerge.Normalize(s);
        Assert.Single(s.Terms); Assert.True(s.Terms[0].Hidden);
    }

    [Theory]
    [InlineData("/PurchaseOrders", "/PurchaseOrders")]
    [InlineData("//evil.com", null)] [InlineData("http://x.com", null)] [InlineData("javascript:alert(1)", null)] [InlineData("/a b", null)] [InlineData("/a\\b", null)] [InlineData("", null)]
    public void Only_internal_urls_are_accepted(string url, string? expected) => Assert.Equal(expected, GlossaryMerge.SafeUrl(url));

    [Fact]
    public void Unsafe_url_in_stored_data_is_not_rendered()
    {
        var s = new GlossarySettings(); var e = Good(); e.Url = "javascript:alert(1)"; s.Terms.Add(e);
        Assert.Null(GlossaryMerge.Build(s).Terms.Single(t => t.Abbr == "XYZ").Url);
    }

    [Fact]
    public void Term_validation_rules()
    {
        Assert.Empty(GlossaryMerge.ValidateTerm(Good(), true, new[] { "PR" }));
        Assert.NotEmpty(GlossaryMerge.ValidateTerm(Good("pr"), true, new[] { "PR" }));            // trùng (không phân biệt hoa thường)
        Assert.NotEmpty(GlossaryMerge.ValidateTerm(Good("  "), true, Array.Empty<string>()));
        Assert.NotEmpty(GlossaryMerge.ValidateTerm(Good("???"), true, Array.Empty<string>()));      // không có chữ / số
        var e = Good(); e.Steps = "   \n"; Assert.NotEmpty(GlossaryMerge.ValidateTerm(e, true, Array.Empty<string>()));
        e = Good(); e.Url = "http://evil"; Assert.NotEmpty(GlossaryMerge.ValidateTerm(e, true, Array.Empty<string>()));
        e = Good(); e.Steps = string.Join("\n", Enumerable.Range(0, 16).Select(i => "b" + i)); Assert.NotEmpty(GlossaryMerge.ValidateTerm(e, true, Array.Empty<string>()));
        e = Good(); e.Meaning = new string('x', 801); Assert.NotEmpty(GlossaryMerge.ValidateTerm(e, true, Array.Empty<string>()));
        e = Good("A-B"); Assert.NotEmpty(GlossaryMerge.ValidateTerm(e, true, new[] { "A B" }));   // cùng mã neo
    }

    [Fact]
    public void Process_parse_and_validation()
    {
        var terms = GlossaryMerge.Build(new GlossarySettings()).Terms;
        var e = new GlossaryProcessEdit { Title = "Quy trình mới", When = "Khi cần", Steps = "Lập PR | pr\nDuyệt\n Nhận hàng | GRN " };
        Assert.Empty(GlossaryMerge.ValidateProcess(e, true, Glossary.Processes.Select(p => p.Key), terms));
        Assert.Equal("quy-trình-mới", e.Key);
        var p = GlossaryMerge.ProcFromEdit(e, terms);
        Assert.Equal(("Lập PR", "PR"), p.Steps[0]); Assert.Equal(("Duyệt", (string?)null), p.Steps[1]); Assert.Equal("GRN", p.Steps[2].Term);
        var bad = new GlossaryProcessEdit { Title = "X", Steps = "Bước | KHONGCO" };
        Assert.Contains(GlossaryMerge.ValidateProcess(bad, true, Array.Empty<string>(), terms), m => m.Contains("KHONGCO"));
        Assert.NotEmpty(GlossaryMerge.ValidateProcess(new GlossaryProcessEdit { Title = "", Steps = "a" }, true, Array.Empty<string>(), terms));
    }

    [Fact]
    public void New_process_key_is_made_unique()
    {
        var terms = GlossaryMerge.Build(new GlossarySettings()).Terms;
        var e = new GlossaryProcessEdit { Title = "Ab", Steps = "x" };
        GlossaryMerge.ValidateProcess(e, true, new[] { "ab", "ab-2" }, terms);
        Assert.Equal("ab-3", e.Key);
    }

    [Fact]
    public void Removing_a_term_that_a_custom_process_uses_leaves_the_step_without_a_chip()
    {
        var s = new GlossarySettings();
        s.Processes.Add(new GlossaryProcessEdit { Key = "c", Title = "C", Steps = "Dùng PO | PO" });
        var pr = GlossaryMerge.ToEdit(Glossary.Terms.First(t => t.Abbr == "PO")); pr.Hidden = true; s.Terms.Add(pr);
        var v = GlossaryMerge.Build(s);
        Assert.Null(v.Processes.Single(p => p.Key == "c").Steps[0].Term);
    }

    [Fact]
    public async Task Service_round_trips_through_the_settings_store()
    {
        using var db = TestDb.Create(); var store = new SettingsStore(db, new MemoryCache(new MemoryCacheOptions()));
        var svc = new GlossaryService(store, db);
        var s = await svc.SettingsAsync(); s.Terms.Add(Good());
        var same = GlossaryMerge.ToEdit(Glossary.Terms[0]); s.Terms.Add(same);
        await svc.SaveAsync(s);
        var v = await svc.ViewAsync();
        Assert.Contains(v.Terms, t => t.Abbr == "XYZ");
        Assert.Single((await svc.SettingsAsync()).Terms);                          // bản sửa giống hệt bản có sẵn đã bị gỡ
        await svc.SaveAsync(new GlossarySettings());
        Assert.Equal(Glossary.Terms.Count, (await svc.ViewAsync()).Terms.Count);
    }
}

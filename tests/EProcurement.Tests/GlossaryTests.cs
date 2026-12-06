using EProcurement.Web.Infrastructure;
using Xunit;

namespace EProcurement.Tests;

public class GlossaryTests
{
    [Fact]
    public void Glossary_data_is_consistent() => Assert.Empty(Glossary.Validate());

    [Fact]
    public void Core_abbreviations_are_present()
    {
        var keys = Glossary.Terms.Select(t => t.Abbr).ToHashSet();
        foreach (var k in new[] { "PR", "PO", "RFQ", "RFI", "RFP", "GRN", "GRNI", "BOQ", "HSMT", "HSDT", "LCNT", "NCC", "MST", "SLA", "SoD", "UNC", "CAPA", "FCT", "ABC", "KPI", "ERP", "2FA", "SSO" })
            Assert.Contains(k, keys);
    }

    [Fact]
    public void Every_process_step_chain_is_non_empty_and_anchors_are_unique()
    {
        Assert.All(Glossary.Processes, p => Assert.NotEmpty(p.Steps));
        Assert.Equal(Glossary.Terms.Count, Glossary.Terms.Select(t => t.Key).Distinct().Count());
        Assert.DoesNotContain(Glossary.Terms, t => string.IsNullOrEmpty(t.Key));
    }

    [Fact]
    public void Rich_encodes_html_and_bolds_double_asterisks()
    {
        Assert.Equal("Mở <b>Hóa đơn</b> rồi &lt;b&gt;", Glossary.Rich("Mở **Hóa đơn** rồi <b>"));
        Assert.Equal("a **b", Glossary.Rich("a **b"));
    }

    [Fact]
    public void Every_linked_page_is_a_real_route()
    {
        var web = typeof(Glossary).Assembly;
        var controllers = web.GetTypes().Where(t => t.Name.EndsWith("Controller")).Select(t => t.Name[..^"Controller".Length]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var t in Glossary.Terms.Where(t => t.Url != null))
            Assert.True(controllers.Contains(t.Url!.Split('/', StringSplitOptions.RemoveEmptyEntries)[0]), t.Abbr + " → " + t.Url);
    }
}

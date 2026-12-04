using EProcurement.Web.Infrastructure;

namespace EProcurement.Tests;

public class GuideContentTests
{
    private static string? GuideDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, "src", "EProcurement.Web", "wwwroot", "guide");
            if (Directory.Exists(p)) return p;
        }
        return null;
    }

    [Fact]
    public void Chapters_and_sections_have_unique_keys_and_content()
    {
        var chapters = GuideContent.Chapters;
        Assert.NotEmpty(chapters);
        Assert.Equal(chapters.Count, chapters.Select(c => c.Key).Distinct().Count());
        var sections = chapters.SelectMany(c => c.Sections).ToList();
        Assert.Equal(sections.Count, sections.Select(s => s.Key).Distinct().Count());
        Assert.DoesNotContain(chapters.Select(c => c.Key), k => sections.Any(s => s.Key == k));   // id trên trang không trùng nhau
        foreach (var s in sections) { Assert.False(string.IsNullOrWhiteSpace(s.Title)); Assert.NotEmpty(s.Steps); Assert.All(s.Steps, x => Assert.False(string.IsNullOrWhiteSpace(x))); }
        foreach (var c in chapters) Assert.NotEmpty(c.Sections);
    }

    [Fact]
    public void Bold_markers_are_balanced_and_links_are_internal()
    {
        foreach (var s in GuideContent.Chapters.SelectMany(c => c.Sections))
        {
            foreach (var t in s.Steps.Concat(s.Notes)) Assert.True(t.Split("**").Length % 2 == 1, $"Dấu ** lệch trong mục {s.Key}: {t}");
            if (s.Url != null) { Assert.StartsWith("/", s.Url); Assert.False(string.IsNullOrWhiteSpace(s.UrlLabel), s.Key); }
        }
    }

    [Fact]
    public void Detail_tables_have_the_right_number_of_columns_and_balanced_bold()
    {
        foreach (var s in GuideContent.Chapters.SelectMany(c => c.Sections))
        {
            foreach (var r in s.Fields) Assert.True(r.Split('|').Length == 3, $"Fields của {s.Key} phải có 3 cột: {r}");
            foreach (var r in s.Statuses) Assert.True(r.Split('|').Length == 3, $"Statuses của {s.Key} phải có 3 cột: {r}");
            foreach (var r in s.Trouble) Assert.True(r.Split('|').Length == 2, $"Trouble của {s.Key} phải có 2 cột: {r}");
            foreach (var t in s.Fields.Concat(s.Statuses).Concat(s.Trouble).Concat(s.Rules).Concat(s.Example))
                Assert.True(t.Split("**").Length % 2 == 1, $"Dấu ** lệch trong mục {s.Key}: {t}");
            foreach (var p in s.Shots) if (p.Legend != null) Assert.All(p.Legend, l => Assert.False(string.IsNullOrWhiteSpace(l)));
        }
    }

    [Fact]
    public void Overview_chapter_comes_second_and_every_chapter_has_a_unique_key()
    {
        var keys = GuideContent.Chapters.Select(c => c.Key).ToList();
        Assert.Equal("start", keys[0]); Assert.Equal("overview", keys[1]);
        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.Equal(GuideContent.Chapters.SelectMany(c => c.Sections).Count(), GuideContent.Chapters.SelectMany(c => c.Sections).Select(s => s.Key).Distinct().Count());
    }

    [Fact]
    public void Every_screenshot_referenced_exists_on_disk()
    {
        var dir = GuideDir();
        Assert.NotNull(dir);
        var missing = GuideContent.Chapters.SelectMany(c => c.Sections).SelectMany(s => s.Shots)
            .Where(p => !File.Exists(Path.Combine(dir!, p.File + ".png"))).Select(p => p.File).Distinct().ToList();
        Assert.True(missing.Count == 0, "Thiếu ảnh: " + string.Join(", ", missing));
    }
}

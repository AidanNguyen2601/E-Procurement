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
    public void Every_screenshot_referenced_exists_on_disk()
    {
        var dir = GuideDir();
        Assert.NotNull(dir);
        var missing = GuideContent.Chapters.SelectMany(c => c.Sections).SelectMany(s => s.Shots)
            .Where(p => !File.Exists(Path.Combine(dir!, p.File + ".png"))).Select(p => p.File).Distinct().ToList();
        Assert.True(missing.Count == 0, "Thiếu ảnh: " + string.Join(", ", missing));
    }
}

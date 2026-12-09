using System.Text.RegularExpressions;
using Xunit;

namespace EProcurement.Tests;

/// <summary>Thông báo phải là của hệ thống (js/dialogs.js): không dùng alert / confirm / prompt hay thông báo đẩy của trình duyệt.</summary>
public class NoBrowserDialogTests
{
    private static readonly Regex Native = new(@"(?<![\w.$-])(window\.)?(alert|confirm|prompt)\s*\(|new\s+Notification\s*\(", RegexOptions.Compiled);

    private static string WebRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "EProcurement.sln"))) dir = dir.Parent;
        return Path.Combine(dir!.FullName, "src", "EProcurement.Web");
    }

    [Fact]
    public void Views_and_scripts_use_the_system_dialogs()
    {
        var root = WebRoot();
        var files = Directory.EnumerateFiles(Path.Combine(root, "Views"), "*.cshtml", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(root, "wwwroot", "js"), "*.js", SearchOption.AllDirectories));
        var bad = files.SelectMany(f => File.ReadLines(f)
                .Select((line, n) => (line, where: $"{Path.GetRelativePath(root, f)}:{n + 1}"))
                .Where(x => !x.line.TrimStart().StartsWith("//") && Native.IsMatch(x.line.Replace("eproc.confirm", ""))))
            .Select(x => x.where).ToList();
        Assert.True(bad.Count == 0, "Còn hộp thoại của trình duyệt: " + string.Join(", ", bad));
    }
}

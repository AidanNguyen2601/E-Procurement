using EProcurement.Web.Infrastructure;
using EProcurement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Xunit;

namespace EProcurement.Tests;

public class GlossaryHistoryTests
{
    private static GlossaryTermEdit Mine(string abbr = "XYZ") => new() { Abbr = abbr, Group = "Nhóm riêng", Full = "Từ riêng", English = "Mine", Meaning = "Nghĩa", Steps = "Bước 1\nBước 2", Url = "/Items", UrlLabel = "Mở" };
    private static GlossarySettings With(Action<GlossarySettings> f) { var s = new GlossarySettings(); f(s); return s; }
    private static GlossaryTermEdit Built(string abbr) => GlossaryMerge.ToEdit(Glossary.Terms.First(t => t.Abbr == abbr));

    [Fact]
    public void No_difference_means_no_history() => Assert.Empty(GlossaryHistory.Diff(new GlossarySettings(), new GlossarySettings()));

    [Fact]
    public void Adding_and_deleting_a_custom_term()
    {
        var add = GlossaryHistory.Diff(new GlossarySettings(), With(s => s.Terms.Add(Mine()))).Single();
        Assert.Equal(GlossaryAction.Add, add.Action); Assert.Null(add.OldJson); Assert.NotNull(add.NewJson); Assert.Equal("XYZ", add.Key);
        var del = GlossaryHistory.Diff(With(s => s.Terms.Add(Mine())), new GlossarySettings()).Single();
        Assert.Equal(GlossaryAction.Delete, del.Action); Assert.NotNull(del.OldJson); Assert.Null(del.NewJson);
    }

    [Fact]
    public void Editing_a_built_in_term_lists_the_changed_fields()
    {
        var po = Built("PO"); po.Meaning = "Đã sửa"; po.Steps = po.Steps + "\nBước thêm";
        var d = GlossaryHistory.Diff(new GlossarySettings(), With(s => s.Terms.Add(po))).Single();
        Assert.Equal(GlossaryAction.Edit, d.Action); Assert.Contains("Ý nghĩa", d.Summary); Assert.Contains("Các bước sử dụng", d.Summary); Assert.DoesNotContain("Nhóm", d.Summary);
        var f = GlossaryHistory.Fields(GlossaryKind.Term, d.OldJson, d.NewJson);
        Assert.Equal(new[] { "Ý nghĩa", "Các bước sử dụng" }, f.Select(x => x.Label).ToArray());
        Assert.Equal("Đã sửa", f[0].New); Assert.Equal(Glossary.Terms.First(t => t.Abbr == "PO").Meaning, f[0].Old);
    }

    [Fact]
    public void Hide_show_and_restore_are_classified()
    {
        var hidden = Built("PR"); hidden.Hidden = true;
        var hide = GlossaryHistory.Diff(new GlossarySettings(), With(s => s.Terms.Add(hidden))).Single();
        Assert.Equal(GlossaryAction.Hide, hide.Action);
        var show = GlossaryHistory.Diff(With(s => s.Terms.Add(hidden)), new GlossarySettings()).Single();
        Assert.Equal(GlossaryAction.Show, show.Action);
        var edited = Built("PO"); edited.Meaning = "x";
        var restore = GlossaryHistory.Diff(With(s => s.Terms.Add(edited)), new GlossarySettings()).Single();
        Assert.Equal(GlossaryAction.Restore, restore.Action);
    }

    [Fact]
    public void Whitespace_only_differences_are_not_changes()
    {
        var a = Mine(); var b = Mine(); b.Steps = "Bước 1\r\n\r\n  Bước 2  \n"; b.English = "Mine"; b.UrlLabel = " Mở".Trim();
        Assert.Empty(GlossaryHistory.Diff(With(s => s.Terms.Add(a)), With(s => s.Terms.Add(b))));
    }

    [Fact]
    public void Process_changes_are_recorded_too()
    {
        var p = GlossaryMerge.ProcToEdit(Glossary.Processes.First()); p.Title = "Tên mới";
        var d = GlossaryHistory.Diff(new GlossarySettings(), With(s => s.Processes.Add(p))).Single();
        Assert.Equal(GlossaryKind.Process, d.Kind); Assert.Equal(GlossaryAction.Edit, d.Action); Assert.Contains("Tên quy trình", d.Summary);
        var custom = new GlossaryProcessEdit { Key = "k", Title = "Mới", Steps = "a" };
        Assert.Equal(GlossaryAction.Add, GlossaryHistory.Diff(new GlossarySettings(), With(s => s.Processes.Add(custom))).Single().Action);
    }

    [Fact]
    public void Reset_all_logs_every_changed_item()
    {
        var before = With(s => { s.Terms.Add(Mine()); var po = Built("PO"); po.Meaning = "x"; s.Terms.Add(po); var h = Built("PR"); h.Hidden = true; s.Terms.Add(h); });
        var d = GlossaryHistory.Diff(before, new GlossarySettings());
        Assert.Equal(3, d.Count);
        Assert.Equal(new[] { GlossaryAction.Delete, GlossaryAction.Restore, GlossaryAction.Show }.OrderBy(x => x), d.Select(x => x.Action).OrderBy(x => x));
    }

    private static (GlossaryService Svc, EProcurement.Web.Data.EProcDbContext Db) Svc()
    {
        var db = TestDb.Create(); var store = new SettingsStore(db, new MemoryCache(new MemoryCacheOptions()));
        return (new GlossaryService(store, db), db);
    }

    [Fact]
    public async Task Save_writes_history_rows_with_user_and_note()
    {
        var (svc, db) = Svc();
        var s = await svc.SettingsAsync(); s.Terms.Add(Mine());
        Assert.Equal(1, await svc.SaveAsync(s, 7, "admin", "ghi chú"));
        var c = db.GlossaryChanges.Single();
        Assert.Equal((7, "admin", "ghi chú", GlossaryAction.Add), (c.UserId, c.UserName, c.Note, c.Action));
        Assert.Equal(0, await svc.SaveAsync(await svc.SettingsAsync(), 7, "admin"));            // lưu lại y nguyên: không thêm dòng
        Assert.Single(db.GlossaryChanges);
    }

    [Fact]
    public async Task Revert_restores_the_state_before_a_change_and_is_itself_logged()
    {
        var (svc, db) = Svc();
        var s = await svc.SettingsAsync(); var po = Built("PO"); po.Meaning = "Bản sửa"; s.Terms.Add(po); await svc.SaveAsync(s, 1, "a");
        var edit = db.GlossaryChanges.Single();
        Assert.Contains(await svc.ViewAsync() is var v ? v.Terms : null, t => t.Abbr == "PO" && t.Meaning == "Bản sửa");
        var (ok, err) = await svc.RevertAsync(edit.Id, 2, "b");
        Assert.True(ok, err);
        Assert.Equal(Glossary.Terms.First(t => t.Abbr == "PO").Meaning, (await svc.ViewAsync()).Terms.Single(t => t.Abbr == "PO").Meaning);
        var last = await db.GlossaryChanges.OrderByDescending(c => c.Id).FirstAsync();
        Assert.Equal(GlossaryAction.Restore, last.Action); Assert.Contains($"#{edit.Id}", last.Note);
        Assert.False((await svc.RevertAsync(edit.Id, 2, "b")).Ok);                              // đã ở trạng thái đó
    }

    [Fact]
    public async Task Reverting_an_add_removes_the_term_and_reverting_a_delete_brings_it_back()
    {
        var (svc, db) = Svc();
        var s = await svc.SettingsAsync(); s.Terms.Add(Mine()); await svc.SaveAsync(s);
        var add = db.GlossaryChanges.Single();
        Assert.True((await svc.RevertAsync(add.Id, null, "x")).Ok);
        Assert.DoesNotContain((await svc.ViewAsync()).Terms, t => t.Abbr == "XYZ");
        var del = db.GlossaryChanges.OrderBy(c => c.Id).Last();
        Assert.Equal(GlossaryAction.Delete, del.Action);
        Assert.True((await svc.RevertAsync(del.Id, null, "x")).Ok);                             // hoàn tác xóa
        Assert.Contains((await svc.ViewAsync()).Terms, t => t.Abbr == "XYZ" && t.Meaning == "Nghĩa");
    }

    [Fact]
    public async Task Recent_filters_by_kind_key_and_text()
    {
        var (svc, db) = Svc();
        var s = await svc.SettingsAsync(); s.Terms.Add(Mine("AAA")); s.Terms.Add(Mine("BBB")); s.Processes.Add(new GlossaryProcessEdit { Key = "pp", Title = "Quy trình P", Steps = "a" });
        await svc.SaveAsync(s, 1, "nguyen");
        Assert.Equal(3, (await svc.RecentAsync(null, null, null)).Count);
        Assert.Equal(2, (await svc.RecentAsync(GlossaryKind.Term, null, null)).Count);
        Assert.Single(await svc.RecentAsync(null, "AAA", null));
        Assert.Single(await svc.RecentAsync(null, null, "Quy trình P"));
        Assert.Equal(3, (await svc.RecentAsync(null, null, "nguyen")).Count);
    }
}

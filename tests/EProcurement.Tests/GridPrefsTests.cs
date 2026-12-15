using EProcurement.Web.Data;
using EProcurement.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Tests;

public class GridPrefsTests
{
    private const string Key = "eproc.grid:/purchaseorders:7.abc";
    private static EProcDbContext Db() => new(new DbContextOptionsBuilder<EProcDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Fact]
    public async Task Saved_per_user_updated_in_place_and_removed_on_reset()
    {
        using var db = Db();
        Assert.True(await GridPrefs.SaveAsync(db, 1, Key, "{\"hidden\":[1]}"));
        Assert.True(await GridPrefs.SaveAsync(db, 1, Key, "{\"hidden\":[2]}"));
        Assert.True(await GridPrefs.SaveAsync(db, 2, Key, "{\"pageSize\":50}"));
        Assert.Equal(2, await db.UserGridPrefs.CountAsync());
        Assert.Contains("\"hidden\":[2]", await GridPrefs.PageJsonAsync(db, 1));
        Assert.DoesNotContain("pageSize", await GridPrefs.PageJsonAsync(db, 1));

        Assert.True(await GridPrefs.SaveAsync(db, 1, Key, ""));
        Assert.Equal("{}", await GridPrefs.PageJsonAsync(db, 1));
        Assert.Equal(1, await db.UserGridPrefs.CountAsync()); // của người khác còn nguyên
    }

    [Fact]
    public async Task Rejects_bad_input_and_never_breaks_out_of_the_script_tag()
    {
        using var db = Db();
        Assert.False(await GridPrefs.SaveAsync(db, 1, "other:key", "{}"));
        Assert.False(await GridPrefs.SaveAsync(db, 1, Key, "[1,2]"));
        Assert.False(await GridPrefs.SaveAsync(db, 1, Key, "not json"));
        Assert.False(await GridPrefs.SaveAsync(db, 1, Key, "{\"a\":\"" + new string('x', GridPrefs.MaxJson) + "\"}"));
        Assert.True(await GridPrefs.SaveAsync(db, 1, Key, "{\"a\":\"</script><script>alert(1)</script>\"}"));
        Assert.DoesNotContain("</script>", await GridPrefs.PageJsonAsync(db, 1));
    }
}

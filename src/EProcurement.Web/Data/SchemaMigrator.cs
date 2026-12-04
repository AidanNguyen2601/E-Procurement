using EProcurement.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Data;

/// <summary>
/// Nâng cấp cơ sở dữ liệu bằng EF Core migration (có phiên bản, có thể rà soát và tạo script).
/// CSDL được tạo trước khi có migration ("CSDL cũ") được nâng cấp lần cuối bằng cơ chế SQL cũ rồi ghi nhận mốc <c>Baseline</c>;
/// từ đó mọi thay đổi lược đồ chỉ đi qua migration. Trước khi áp migration trên CSDL đang có dữ liệu, tự sao lưu (nếu cấu hình).
/// </summary>
public static class SchemaMigrator
{
    /// <summary>Trả về kết quả sao lưu trước nâng cấp (nếu có) để ghi vào BackupLogs sau khi bảng đã tồn tại</summary>
    public static async Task<DbBackup.Result?> ApplyAsync(EProcDbContext db, ILogger log, IConfiguration cfg)
    {
        var exists = await db.Database.CanConnectAsync();
        bool legacy = false, hasHistory = false;
        if (exists)
        {
            var objs = await db.Database.SqlQueryRaw<string>(
                "SELECT name AS Value FROM sys.tables WHERE name IN (N'Users', N'__EFMigrationsHistory')").ToListAsync();
            hasHistory = objs.Contains("__EFMigrationsHistory");
            legacy = objs.Contains("Users") && !hasHistory;
        }
        var all = db.Database.GetMigrations().ToList();
        var pendingCount = hasHistory ? (await db.Database.GetPendingMigrationsAsync()).Count() : all.Count;
        DbBackup.Result? pre = null;
        var willChange = exists && (legacy || (hasHistory && pendingCount > 0));
        if (willChange && cfg.GetValue("Database:BackupBeforeMigrate", true))
        {
            var dir = cfg["Database:BackupPath"] ?? DbBackup.DefaultPath;
            pre = await DbBackup.RunAsync(db, dir, "pre-migration");
            if (pre.Ok) log.LogInformation("Đã sao lưu trước khi nâng cấp CSDL: {File} ({Bytes} byte, {Sec}s)", pre.File, pre.Bytes, pre.Seconds);
            else if (cfg.GetValue("Database:RequireBackupBeforeMigrate", false))
                throw new InvalidOperationException("Không sao lưu được trước khi nâng cấp CSDL (Database:RequireBackupBeforeMigrate=true): " + pre.Error);
            else log.LogWarning("Không sao lưu được trước khi nâng cấp CSDL – tiếp tục: {Error}", pre.Error);
        }
        if (legacy)
        {
            log.LogInformation("CSDL tạo trước khi có migration: nâng cấp lược đồ theo cơ chế cũ lần cuối rồi ghi nhận mốc {Baseline}", all[0]);
            await DbSeeder.UpgradeSchemaAsync(db, schemaOnly: true);
            await db.Database.ExecuteSqlRawAsync(
                "IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL CREATE TABLE [__EFMigrationsHistory] ([MigrationId] nvarchar(150) NOT NULL, [ProductVersion] nvarchar(32) NOT NULL, CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId]))");
            await db.Database.ExecuteSqlRawAsync(
                "IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = {0}) INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES ({0}, N'8.0.10')", all[0]);
        }
        if (all.Count > 0)
        {
            var before = hasHistory || legacy ? (await db.Database.GetAppliedMigrationsAsync()).Count() : 0;
            await db.Database.MigrateAsync();
            log.LogInformation("Migration: đã áp {N} migration mới (tổng {T}).", all.Count - before, all.Count);
        }
        return pre;
    }
}

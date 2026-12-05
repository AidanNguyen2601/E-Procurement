using System.Data;
using System.Diagnostics;
using System.Text.Json;
using EProcurement.Web.Data;
using EProcurement.Web.Models.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EProcurement.Web.Infrastructure;

/// <summary>
/// Sao lưu / kiểm tra / diễn tập phục hồi bằng T-SQL ngay từ ứng dụng. Tệp .bak nằm trên máy chủ SQL Server (thư mục
/// <c>Database:BackupPath</c>, trong Docker là volume gắn vào container SQL) – sao chép ra ngoài bằng scripts/backup.ps1.
/// </summary>
public static class DbBackup
{
    public record Result(bool Ok, string File, long Bytes, int Seconds, string? Error, string? Counts);
    public record Drill(bool Ok, string Note, List<(string Table, long Backup, long Restored)> Tables);

    /// <summary>Các bảng dùng để đối chiếu sau khi phục hồi</summary>
    public static readonly string[] KeyTables =
        { "Users", "Vendors", "Items", "PurchaseRequests", "PurchaseOrders", "ProcurementPackages", "Tenders", "Contracts", "Payments", "Invoices", "ApprovalHistories", "Attachments", "AuditLogs" };

    public static string DefaultPath => "/var/opt/mssql/backup";

    static string Q(string name) => "[" + name.Replace("]", "]]") + "]";

    public static async Task<Dictionary<string, long>> CountsAsync(EProcDbContext db, string? database = null)
    {
        var res = new Dictionary<string, long>();
        var dbName = database ?? db.Database.GetDbConnection().Database;
        var conn = db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open) await conn.OpenAsync();
        foreach (var t in KeyTables)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"IF OBJECT_ID(N'{Q(dbName)}.dbo.{Q(t)}') IS NULL SELECT CAST(-1 AS bigint) ELSE SELECT COUNT_BIG(*) FROM {Q(dbName)}.dbo.{Q(t)}";
            res[t] = Convert.ToInt64(await cmd.ExecuteScalarAsync());
        }
        return res;
    }

    /// <param name="fixedName">Tên tệp cố định (ghi đè mỗi lần) – dùng cho sao lưu định kỳ theo thứ trong tuần: tự có 7 bản cuốn chiếu, không cần xóa tệp cũ</param>
    public static async Task<Result> RunAsync(EProcDbContext db, string directory, string label, string? fixedName = null)
    {
        var sw = Stopwatch.StartNew();
        var dbName = db.Database.GetDbConnection().Database;
        var file = $"{directory.TrimEnd('/', '\\')}/" + (fixedName ?? $"{dbName}_{DateTime.Now:yyyyMMdd_HHmmss}_{label}.bak");
        string? counts = null;
        try
        {
            counts = JsonSerializer.Serialize(await CountsAsync(db));
            db.Database.SetCommandTimeout(1800);
            // Tên CSDL không tham số hóa được trong BACKUP; đã quote bằng Q() (escape "]"), giá trị còn lại truyền bằng tham số
            #pragma warning disable EF1002
            await db.Database.ExecuteSqlRawAsync($"BACKUP DATABASE {Q(dbName)} TO DISK = @f WITH COMPRESSION, CHECKSUM, INIT, NAME = @n",
                new SqlParameter("@f", file), new SqlParameter("@n", $"{dbName} {label} {DateTime.Now:yyyy-MM-dd HH:mm}"));
            #pragma warning restore EF1002
            await db.Database.ExecuteSqlRawAsync("RESTORE VERIFYONLY FROM DISK = @f WITH CHECKSUM", new SqlParameter("@f", file));
            var bytes = (await db.Database.SqlQueryRaw<long>(
                "SELECT TOP 1 CAST(ISNULL(compressed_backup_size, backup_size) AS bigint) AS Value FROM msdb.dbo.backupset WHERE database_name = {0} ORDER BY backup_finish_date DESC", dbName).ToListAsync()).FirstOrDefault();
            return new Result(true, file, bytes, (int)sw.Elapsed.TotalSeconds, null, counts);
        }
        catch (Exception ex)
        {
            return new Result(false, file, 0, (int)sw.Elapsed.TotalSeconds, ex.GetBaseException().Message, counts);
        }
    }

    /// <summary>
    /// Diễn tập phục hồi: phục hồi tệp sao lưu vào CSDL tạm, đếm các bảng chính, so với số liệu lúc sao lưu rồi xóa CSDL tạm.
    /// Không đụng tới CSDL đang chạy.
    /// </summary>
    public static async Task<Drill> DrillAsync(EProcDbContext db, string file, string? countsJson)
    {
        var scratch = db.Database.GetDbConnection().Database + "_DRILL";
        var conn = db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open) await conn.OpenAsync();
        var tables = new List<(string, long, long)>();
        try
        {
            string dataDir;
            await using (var c = conn.CreateCommand()) { c.CommandText = "SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(400))"; dataDir = (string)(await c.ExecuteScalarAsync() ?? "/var/opt/mssql/data/"); }
            var moves = new List<string>();
            await using (var c = conn.CreateCommand())
            {
                c.CommandText = "RESTORE FILELISTONLY FROM DISK = @f"; c.Parameters.Add(new SqlParameter("@f", file)); c.CommandTimeout = 600;
                await using var r = await c.ExecuteReaderAsync();
                var i = 0;
                while (await r.ReadAsync())
                {
                    var logical = r.GetString(0); var type = r.GetString(2);
                    moves.Add($"MOVE N'{logical.Replace("'", "''")}' TO N'{dataDir}{scratch}_{++i}{(type == "L" ? ".ldf" : ".mdf")}'");
                }
            }
            await using (var c = conn.CreateCommand())
            {
                c.CommandTimeout = 1800;
                c.CommandText = $"IF DB_ID(N'{scratch}') IS NOT NULL BEGIN ALTER DATABASE {Q(scratch)} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE {Q(scratch)}; END " +
                                $"RESTORE DATABASE {Q(scratch)} FROM DISK = @f WITH {string.Join(", ", moves)}, REPLACE, CHECKSUM";
                c.Parameters.Add(new SqlParameter("@f", file));
                await c.ExecuteNonQueryAsync();
            }
            var restored = await CountsAsync(db, scratch);
            var expected = string.IsNullOrEmpty(countsJson) ? new Dictionary<string, long>() : JsonSerializer.Deserialize<Dictionary<string, long>>(countsJson) ?? new();
            foreach (var t in KeyTables) tables.Add((t, expected.GetValueOrDefault(t, -1), restored[t]));
            var missing = tables.Where(x => x.Item3 < 0).Select(x => x.Item1).ToList();
            var diff = tables.Where(x => x.Item2 >= 0 && x.Item3 >= 0 && x.Item2 != x.Item3).Select(x => x.Item1).ToList();
            var ok = missing.Count == 0 && diff.Count == 0 && restored["Users"] > 0;
            var note = ok ? $"Phục hồi thành công; {tables.Count} bảng chính khớp số liệu lúc sao lưu." :
                (missing.Count > 0 ? "Thiếu bảng: " + string.Join(", ", missing) + ". " : "") + (diff.Count > 0 ? "Số dòng lệch: " + string.Join(", ", diff) + "." : "");
            return new Drill(ok, note, tables);
        }
        catch (Exception ex) { return new Drill(false, "Phục hồi thất bại: " + ex.GetBaseException().Message, tables); }
        finally
        {
            try
            {
                await using var c = conn.CreateCommand();
                c.CommandText = $"IF DB_ID(N'{scratch}') IS NOT NULL BEGIN ALTER DATABASE {Q(scratch)} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE {Q(scratch)}; END";
                await c.ExecuteNonQueryAsync();
            }
            catch { /* CSDL tạm còn sót sẽ bị thay thế ở lần diễn tập sau */ }
        }
    }
}

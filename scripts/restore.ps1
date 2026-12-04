<#
.SYNOPSIS  Phục hồi CSDL E-Procurement từ tệp .bak.
.DESCRIPTION
  - Mặc định phục hồi vào CSDL KIỂM TRA (<Database>_RESTORETEST) để xem thử, không đụng dữ liệu đang chạy.
  - Phục hồi đè lên CSDL đang chạy cần -Live -Force: dừng web, đóng kết nối, RESTORE ... REPLACE, khởi động lại web.
.EXAMPLE   .\scripts\restore.ps1 -File D:\Backups\eproc\EPROC_DB_offsite_20261129_020000.bak
.EXAMPLE   .\scripts\restore.ps1 -File D:\Backups\eproc\EPROC_DB_offsite_20261129_020000.bak -Live -Force
#>
param(
    [Parameter(Mandatory)][string]$File,
    [string]$Database = 'EPROC_DB',
    [switch]$Live,
    [switch]$Force,
    [string]$Container = 'eproc-sqlserver',
    [string]$WebContainer = 'eproc-web'
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path $File)) { throw "Không thấy tệp $File" }
if ($Live -and -not $Force) { throw 'Phục hồi đè CSDL đang chạy sẽ MẤT dữ liệu phát sinh sau bản sao lưu. Thêm -Force để xác nhận.' }
$target = if ($Live) { $Database } else { "${Database}_RESTORETEST" }
$sql = Join-Path ([IO.Path]::GetTempPath()) 'eproc_restore.sql'
@"
SET NOCOUNT ON;
CREATE TABLE #f (LogicalName nvarchar(128), PhysicalName nvarchar(260), Type char(1), FileGroupName nvarchar(128), Size numeric(20,0), MaxSize numeric(20,0), FileId bigint, CreateLSN numeric(25,0), DropLSN numeric(25,0), UniqueId uniqueidentifier, ReadOnlyLSN numeric(25,0), ReadWriteLSN numeric(25,0), BackupSizeInBytes bigint, SourceBlockSize int, FileGroupId int, LogGroupGUID uniqueidentifier, DifferentialBaseLSN numeric(25,0), DifferentialBaseGUID uniqueidentifier, IsReadOnly bit, IsPresent bit, TDEThumbprint varbinary(32), SnapshotUrl nvarchar(360));
INSERT #f EXEC('RESTORE FILELISTONLY FROM DISK = N''/var/opt/mssql/backup/restore_in.bak''');
DECLARE @dir nvarchar(400) = CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(400));
DECLARE @mv nvarchar(max) = (SELECT STRING_AGG(CAST(N'MOVE N''' + LogicalName + N''' TO N''' + @dir + N'$target' + N'_' + CAST(FileId AS nvarchar(10)) + CASE WHEN Type='L' THEN N'.ldf' ELSE N'.mdf' END + N'''' AS nvarchar(max)), N', ') FROM #f);
DECLARE @sql nvarchar(max) = N'RESTORE DATABASE [$target] FROM DISK = N''/var/opt/mssql/backup/restore_in.bak'' WITH ' + @mv + N', REPLACE, CHECKSUM;';
IF DB_ID(N'$target') IS NOT NULL EXEC(N'ALTER DATABASE [$target] SET SINGLE_USER WITH ROLLBACK IMMEDIATE');
EXEC(@sql);
IF DB_ID(N'$target') IS NOT NULL EXEC(N'ALTER DATABASE [$target] SET MULTI_USER');
SELECT 'Users' AS [table], COUNT(*) AS [rows] FROM [$target].dbo.Users UNION ALL SELECT 'PurchaseRequests', COUNT(*) FROM [$target].dbo.PurchaseRequests UNION ALL SELECT 'Contracts', COUNT(*) FROM [$target].dbo.Contracts UNION ALL SELECT 'Payments', COUNT(*) FROM [$target].dbo.Payments;
"@ | Set-Content -Encoding ASCII $sql
docker cp (Resolve-Path $File) "${Container}:/var/opt/mssql/backup/restore_in.bak" | Out-Null
docker cp $sql "${Container}:/tmp/restore.sql" | Out-Null
if ($Live) { Write-Host "Dừng $WebContainer..."; docker stop $WebContainer | Out-Null }
try {
    docker exec $Container bash -c '/opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -C -b -i /tmp/restore.sql'
    if ($LASTEXITCODE -ne 0) { throw "Phục hồi thất bại (mã $LASTEXITCODE)" }
}
finally {
    docker exec -u root $Container rm -f /var/opt/mssql/backup/restore_in.bak /tmp/restore.sql
    Remove-Item $sql -ErrorAction SilentlyContinue
    if ($Live) { Write-Host "Khởi động lại $WebContainer..."; docker start $WebContainer | Out-Null }
}
if ($Live) { Write-Host "Đã phục hồi đè CSDL $Database. Ứng dụng sẽ tự áp migration còn thiếu khi khởi động." }
else { Write-Host "Đã phục hồi vào CSDL kiểm tra $target. Xóa khi xong:  DROP DATABASE [$target]" }

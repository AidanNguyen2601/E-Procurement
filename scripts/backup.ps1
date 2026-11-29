<#
.SYNOPSIS  Sao lưu CSDL E-Procurement và sao chép tệp ra ngoài container (nên trỏ -Dest tới ổ khác / chia sẻ mạng).
.EXAMPLE   .\scripts\backup.ps1 -Dest D:\Backups\eproc -KeepDays 30
.NOTES     Mật khẩu sa lấy từ biến môi trường bên trong container (không in ra, không cần nhập).
           Tệp trên volume eproc-backup (do ứng dụng sao lưu tự động hằng ngày) KHÔNG thay thế bản sao ngoài máy chủ.
#>
param(
    [string]$Dest = (Join-Path $PSScriptRoot '..\backups'),
    [int]$KeepDays = 30,
    [string]$Container = 'eproc-sqlserver',
    [string]$Database = 'EPROC_DB'
)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $Dest | Out-Null
$stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$name = "${Database}_offsite_$stamp.bak"
$sql = Join-Path ([IO.Path]::GetTempPath()) "eproc_backup_$stamp.sql"
"BACKUP DATABASE [$Database] TO DISK = N'/var/opt/mssql/backup/$name' WITH COMPRESSION, CHECKSUM, INIT;`r`nRESTORE VERIFYONLY FROM DISK = N'/var/opt/mssql/backup/$name' WITH CHECKSUM;" | Set-Content -Encoding ASCII $sql
docker cp $sql "${Container}:/tmp/backup.sql" | Out-Null
docker exec $Container bash -c '/opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -C -b -i /tmp/backup.sql'
if ($LASTEXITCODE -ne 0) { throw "Sao lưu thất bại (mã $LASTEXITCODE)" }
docker cp "${Container}:/var/opt/mssql/backup/$name" (Join-Path $Dest $name) | Out-Null
docker exec -u root $Container rm -f /tmp/backup.sql "/var/opt/mssql/backup/$name"   # tệp đã nằm ở đích; bản timestamp không để chồng chất trên volume
Remove-Item $sql -ErrorAction SilentlyContinue
$f = Get-Item (Join-Path $Dest $name)
$hash = (Get-FileHash $f.FullName -Algorithm SHA256).Hash
Set-Content -Path "$($f.FullName).sha256" -Value "$hash  $($f.Name)" -Encoding ASCII
Write-Host ("Đã sao lưu: {0} ({1:N1} MB) SHA256 {2}" -f $f.FullName, ($f.Length / 1MB), $hash.Substring(0, 12))
# Dọn bản cũ ở nơi lưu ngoài
Get-ChildItem $Dest -Filter "${Database}_offsite_*.bak*" | Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-$KeepDays) } | ForEach-Object { Write-Host "Xóa bản cũ: $($_.Name)"; Remove-Item $_.FullName }

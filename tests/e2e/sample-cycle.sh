#!/usr/bin/env bash
# Gỡ rồi nạp lại dữ liệu mẫu trên SQL Server thật, kiểm không còn sót chứng từ MAU-.
# XÓA dữ liệu mẫu của hệ thống đang chạy nên chỉ dùng trên môi trường thử (CI):  SAMPLE_CYCLE=1 bash tests/e2e/sample-cycle.sh
set -uo pipefail
[ "${SAMPLE_CYCLE:-}" = 1 ] || { echo "Đặt SAMPLE_CYCLE=1 để xác nhận đây là môi trường thử."; exit 2; }
B="${EPROC_URL:-http://localhost:8110}"; DB="${SAMPLE_DB:-EPROC_DB}"; jar="$(mktemp)"; bad=0
tok() { grep -o 'name="__RequestVerificationToken"[^>]*value="[^"]*"' | head -1 | sed 's/.*value="//;s/"$//'; }
sql() { MSYS_NO_PATHCONV=1 docker exec eproc-sqlserver bash -c "/opt/mssql-tools18/bin/sqlcmd -C -I -S localhost -U sa -P \"\$MSSQL_SA_PASSWORD\" -d $DB -h -1 -W -Q \"SET NOCOUNT ON; $1\"" | tr -d '\r '; }
LEFT="SELECT (SELECT COUNT(*) FROM PurchaseRequests WHERE Number LIKE 'MAU-%') + (SELECT COUNT(*) FROM PurchaseOrders WHERE Number LIKE 'MAU-%') + (SELECT COUNT(*) FROM Rfqs WHERE Number LIKE 'MAU-%') + (SELECT COUNT(*) FROM Tenders WHERE Number LIKE 'MAU-%') + (SELECT COUNT(*) FROM Contracts WHERE Number LIKE 'MAU-%') + (SELECT COUNT(*) FROM Invoices WHERE Number LIKE 'MAU-%') + (SELECT COUNT(*) FROM ProcurementPackages WHERE Number LIKE 'MAU-%')"
check() { if [ "$2" "$3" 0 ]; then echo "  OK    $1 ($2)"; else echo "  FAIL  $1 ($2)"; bad=1; fi; }
act() {
  t=$(curl -s -c "$jar" -b "$jar" "$B/SampleData" | tok)
  curl -s -c "$jar" -b "$jar" -o /dev/null --max-time 900 -X POST "$B/SampleData/$1" --data-urlencode "__RequestVerificationToken=$t"
}
t=$(curl -s -c "$jar" -b "$jar" "$B/Account/Login" | tok)
curl -s -c "$jar" -b "$jar" -o /dev/null "$B/Account/Login" --data-urlencode "Username=admin" --data-urlencode "Password=Abc@123" --data-urlencode "__RequestVerificationToken=$t"
act LoadBulk; check "trước khi gỡ có chứng từ mẫu" "$(sql "$LEFT")" -gt
act Remove;   check "gỡ xong không còn chứng từ mẫu" "$(sql "$LEFT")" -eq
check "người dùng, NCC, hàng hóa được giữ lại" "$(sql "SELECT CASE WHEN EXISTS (SELECT 1 FROM Users) AND EXISTS (SELECT 1 FROM Vendors) AND EXISTS (SELECT 1 FROM Items) THEN 1 ELSE 0 END")" -gt
act Load;     check "nạp lại được" "$(sql "$LEFT")" -gt
exit $bad

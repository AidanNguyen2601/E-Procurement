#!/usr/bin/env bash
# Chạy kiểm thử trình duyệt (Playwright trong Docker) trên bản đang chạy tại http://localhost:8110 (hệ thống phải có dữ liệu mẫu).
#   bash tests/e2e/run.sh            # đầy đủ (vài phút, gồm các bước chờ ngắt phiên)
#   SKIP_SLOW=1 bash tests/e2e/run.sh
# Mã thoát khác 0 nếu có bất kỳ kiểm tra nào thất bại. Dọn dữ liệu thử cả TRƯỚC khi chạy (phòng lần chạy trước bị ngắt) lẫn SAU khi chạy.
set -uo pipefail
cd "$(dirname "$0")"

seed_more() {
  if docker ps --format '{{.Names}}' | grep -q '^eproc-sqlserver$'; then
    docker cp seed-mobile-more.sql eproc-sqlserver:/tmp/e2e-seed-more.sql >/dev/null
    docker cp seed-receiving.sql eproc-sqlserver:/tmp/e2e-seed-rc.sql >/dev/null
    docker cp seed-daily.sql eproc-sqlserver:/tmp/e2e-seed-dl.sql >/dev/null
    MSYS_NO_PATHCONV=1 docker exec eproc-sqlserver bash -c '/opt/mssql-tools18/bin/sqlcmd -C -I -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -d EPROC_DB -i /tmp/e2e-seed-dl.sql -W' || true
    MSYS_NO_PATHCONV=1 docker exec eproc-sqlserver bash -c '/opt/mssql-tools18/bin/sqlcmd -C -I -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -d EPROC_DB -i /tmp/e2e-seed-rc.sql -W' || true
    MSYS_NO_PATHCONV=1 docker exec eproc-sqlserver bash -c '/opt/mssql-tools18/bin/sqlcmd -C -I -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -d EPROC_DB -i /tmp/e2e-seed-more.sql -W' || true
  fi
}

cleanup() {
  if docker ps --format '{{.Names}}' | grep -q '^eproc-sqlserver$'; then
    docker cp cleanup.sql eproc-sqlserver:/tmp/e2e-cleanup.sql >/dev/null
    MSYS_NO_PATHCONV=1 docker exec eproc-sqlserver bash -c '/opt/mssql-tools18/bin/sqlcmd -C -I -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -d EPROC_DB -i /tmp/e2e-cleanup.sql -W' || true
  fi
}

cleanup
seed_more
MSYS_NO_PATHCONV=1 docker run --rm --add-host=host.docker.internal:host-gateway \
  -e EPROC_URL="${EPROC_URL:-http://host.docker.internal:8110}" -e SKIP_SLOW="${SKIP_SLOW:-}" -e ONLY="${ONLY:-1,2,3,4,5,6}" \
  -v "$(pwd -W 2>/dev/null || pwd)":/e2e -w /e2e mcr.microsoft.com/playwright:v1.49.0-jammy \
  bash -c 'npm install --no-audit --no-fund --silent && node e2e.js; r1=$?; node glossary.js; r2=$?; node import-more.js; r4=$?; node limits.js; r5=$?; node dashboard.js; r6=$?; node mobile-api.js; r7=$?; node mobile-account.js; r10=$?; node mobile-more.js; r13=$?; node mobile-receiving.js; r14=$?; node topmenu.js; r8=$?; node dialogs.js; r9=$?; node grid.js; r15=$?; node daily.js; r16=$?; node approval-flow.js; r17=$?; node split-award.js; r18=$?; node ops.js; r19=$?; node lowcode.js; r20=$?; node password-meter.js; r11=$?; node narrow.js; r12=$?; node password.js; r3=$?; exit $((r1 || r2 || r3 || r4 || r5 || r6 || r7 || r8 || r9 || r10 || r11 || r12 || r13 || r14 || r15 || r16 || r17 || r18 || r19 || r20))'
rc=$?
cleanup
exit $rc

#!/usr/bin/env bash
# Chạy kiểm thử trình duyệt (Playwright trong Docker) trên bản đang chạy tại http://localhost:8110 (hệ thống phải có dữ liệu mẫu).
#   bash tests/e2e/run.sh            # đầy đủ (~1 phút, gồm bước chờ ngắt phiên)
#   SKIP_SLOW=1 bash tests/e2e/run.sh
set -uo pipefail
cd "$(dirname "$0")"
MSYS_NO_PATHCONV=1 docker run --rm --add-host=host.docker.internal:host-gateway \
  -e EPROC_URL="${EPROC_URL:-http://host.docker.internal:8110}" -e SKIP_SLOW="${SKIP_SLOW:-}" -e ONLY="${ONLY:-1,2,3,4,5,6}" \
  -v "$(pwd -W 2>/dev/null || pwd)":/e2e -w /e2e mcr.microsoft.com/playwright:v1.49.0-jammy \
  bash -c 'npm install --no-audit --no-fund --silent && node e2e.js; r1=$?; node glossary.js; r2=$?; exit $((r1 || r2))'

# Dọn dữ liệu kiểm thử (nếu chạy trên bản Docker mặc định)
if docker ps --format '{{.Names}}' | grep -q '^eproc-sqlserver$'; then
  docker cp cleanup.sql eproc-sqlserver:/tmp/e2e-cleanup.sql >/dev/null
  MSYS_NO_PATHCONV=1 docker exec eproc-sqlserver bash -c '/opt/mssql-tools18/bin/sqlcmd -C -I -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -d EPROC_DB -i /tmp/e2e-cleanup.sql -W' || true
fi

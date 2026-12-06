#!/usr/bin/env bash
# Chuẩn bị môi trường cho kiểm thử trình duyệt: chờ site sẵn sàng, đăng nhập admin, nạp «Dữ liệu mẫu» và «Kịch bản nghiệp vụ mẫu».
# Dùng:  EPROC_URL=http://localhost:8110 bash tests/e2e/ci-prepare.sh
set -uo pipefail
B="${EPROC_URL:-http://localhost:8110}"; jar="$(mktemp)"
tok() { grep -o 'name="__RequestVerificationToken"[^>]*value="[^"]*"' | head -1 | sed 's/.*value="//;s/"$//'; }

echo "Chờ $B/health/ready …"
for i in $(seq 1 90); do
  [ "$(curl -s -o /dev/null -w '%{http_code}' "$B/health/ready")" = 200 ] && break
  [ "$i" = 90 ] && { echo "Site không sẵn sàng sau 3 phút"; exit 1; }
  sleep 2
done

t=$(curl -s -c "$jar" -b "$jar" "$B/Account/Login" | tok)
code=$(curl -s -c "$jar" -b "$jar" -o /dev/null -w '%{http_code}' "$B/Account/Login" --data-urlencode "Username=admin" --data-urlencode "Password=Abc@123" --data-urlencode "__RequestVerificationToken=$t")
[ "$code" = 302 ] || { echo "Đăng nhập admin thất bại ($code)"; exit 1; }

for action in Load LoadFlows; do
  t=$(curl -s -c "$jar" -b "$jar" "$B/SampleData" | tok)
  code=$(curl -s -c "$jar" -b "$jar" -o /dev/null -w '%{http_code}' --max-time 600 -X POST "$B/SampleData/$action" --data-urlencode "__RequestVerificationToken=$t")
  echo "SampleData/$action → $code"
  [ "$code" = 302 ] || exit 1
done
# xác nhận đã có dữ liệu mẫu
n=$(curl -s -b "$jar" "$B/PurchaseRequests?pageSize=100" | grep -c "MAU-PR")
[ "$n" -gt 0 ] && echo "Đã nạp dữ liệu mẫu ($n PR mẫu trên trang đầu)" || { echo "Không thấy dữ liệu mẫu"; exit 1; }

#!/usr/bin/env bash
# Kiểm tra nhanh sau triển khai: health, đăng nhập, các trang chính trả 200, trang nhạy cảm chặn người chưa đăng nhập.
# Dùng:  EPROC_URL=http://localhost:8110 EPROC_USER=admin EPROC_PASS='...' ./scripts/smoke.sh
set -u
B="${EPROC_URL:-http://localhost:8110}"; U="${EPROC_USER:-admin}"; P="${EPROC_PASS:-Abc@123}"
jar=$(mktemp); fail=0
ok()   { printf '  OK    %s\n' "$1"; }
bad()  { printf '  FAIL  %s\n' "$1"; fail=1; }
code() { curl -s -o /dev/null -w '%{http_code}' "$@"; }
tok()  { grep -o '__RequestVerificationToken[^>]*value="[^"]*"' | head -1 | sed 's/.*value="//;s/"$//'; }

echo "Health"
for p in live ready; do c=$(code "$B/health/$p"); [ "$c" = 200 ] && ok "/health/$p" || bad "/health/$p -> $c"; done

echo "Chưa đăng nhập bị chặn"
for p in /Contracts /Payments /Settings /Audit /api/v1/payments; do
  c=$(code "$B$p"); [[ "$c" == 302 || "$c" == 401 ]] && ok "$p -> $c" || bad "$p -> $c (đáng lẽ bị chặn)"
done

echo "Đăng nhập $U"
t=$(curl -s -c "$jar" -b "$jar" "$B/Account/Login" | tok)
c=$(code -c "$jar" -b "$jar" "$B/Account/Login" --data-urlencode "Username=$U" --data-urlencode "Password=$P" --data-urlencode "__RequestVerificationToken=$t")
[ "$c" = 302 ] && ok "đăng nhập" || bad "đăng nhập -> $c (tài khoản bật 2FA / SSO bắt buộc? dùng tài khoản khác)"

echo "Các trang chính"
for p in / /PurchaseRequests /PurchaseOrders /Packages /Tenders /Contracts /Payments /Invoices /Vendors /Items /PriceBank /Reports /Archive /Walkthrough /Account/Security /Audit /Settings /Settings/Backup /Settings/Security; do
  c=$(code -b "$jar" "$B$p"); [ "$c" = 200 ] && ok "$p" || bad "$p -> $c"
done

rm -f "$jar"
if [ $fail = 0 ]; then echo "TẤT CẢ ĐẠT"; else echo "CÓ LỖI"; exit 1; fi

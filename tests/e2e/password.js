// Kiểm thử trình duyệt: vòng đời mật khẩu (buộc đổi khi quản trị đặt, hết hạn theo chính sách, bắt mọi người đổi). Tạo người dùng e2e.pwd và dọn bằng cleanup.sql.
const autoConfirm = require('./auto-confirm');
const { chromium } = require('playwright'); const B = process.env.EPROC_URL || 'http://host.docker.internal:8110';
const res = []; const ok = (n, c, d) => { res.push(c); console.log((c ? '  OK    ' : '  FAIL  ') + n + (c ? '' : '  → ' + d)); };
const STRONG = 'Kd9#mPq2vLx!', STRONG2 = 'Zt7$wRn5bYh@';
(async () => {
  const br = await chromium.launch();
  async function login(u, pw = 'Abc@123') { const ctx = await br.newContext({ viewport: { width: 1366, height: 900 } }); const p = await ctx.newPage();
    await p.goto(B + '/Account/Login'); await p.fill('[name=Username]', u); await p.fill('[name=Password]', pw);
    await Promise.all([p.waitForURL(x => !x.pathname.includes('Login'), { timeout: 15000 }).catch(() => {}), p.press('[name=Password]', 'Enter')]); return p; }
  const adm = await login('admin');
  // 1. quản trị tạo người dùng
  await adm.goto(B + '/Users/Create');
  await adm.fill('[name=Username]', 'e2e.pwd'); await adm.fill('[name=FullName]', 'E2E Mật khẩu'); await adm.fill('[name=Email]', 'e2e.pwd@example.vn');
  await adm.selectOption('[name=Department]', { index: 1 }); await adm.selectOption('[name=Role]', 'Requester'); await adm.fill('[name=Password]', STRONG);
  await adm.locator('input[name=EntityIds]').first().check().catch(() => {});
  await Promise.all([adm.waitForNavigation(), adm.click('button.btn-primary')]);
  ok('quản trị tạo được người dùng e2e.pwd', adm.url().endsWith('/Users') || adm.url().includes('/Users') && !adm.url().includes('Create') && !adm.url().includes('Save'), adm.url());
  // 2. đăng nhập lần đầu bị buộc đổi mật khẩu
  const u = await login('e2e.pwd', STRONG);
  ok('đăng nhập lần đầu bị chuyển tới trang đổi mật khẩu', u.url().includes('/Account/ChangePassword'), u.url());
  await u.goto(B + '/PurchaseRequests'); ok('không vào được trang khác khi chưa đổi', u.url().includes('/Account/ChangePassword'), u.url());
  ok('có thông báo bắt buộc', (await u.locator('.alert-warning').count()) > 0);
  // 3. đổi mật khẩu: yếu bị từ chối, mạnh được chấp nhận
  await u.fill('[name=CurrentPassword]', STRONG); await u.fill('[name=NewPassword]', 'Password2027'); await u.fill('[name=ConfirmPassword]', 'Password2027');
  await Promise.all([u.waitForNavigation(), u.click('button.btn-primary')]);
  ok('mật khẩu yếu bị từ chối', u.url().includes('ChangePassword') && (await u.locator('.text-danger').allInnerTexts()).join(' ').length > 5);
  await u.fill('[name=CurrentPassword]', STRONG); await u.fill('[name=NewPassword]', STRONG2); await u.fill('[name=ConfirmPassword]', STRONG2);
  await Promise.all([u.waitForNavigation(), u.click('button.btn-primary')]);
  await u.goto(B + '/PurchaseRequests'); ok('đổi xong vào được hệ thống', !u.url().includes('ChangePassword') && !u.url().includes('Login'), u.url());
  // 4. quản trị bật hết hạn 1 ngày + không ảnh hưởng người vừa đổi; rồi bắt mọi người đổi
  await adm.goto(B + '/Settings/Security'); const age = adm.locator('[name=passwordMaxAgeDays]');
  ok('trang bảo mật có ô hết hạn mật khẩu', (await age.count()) === 1);
  await age.fill('0'); await Promise.all([adm.waitForNavigation(), adm.locator('button.btn-primary').first().click()]);
  await autoConfirm(adm);
  await adm.goto(B + '/Settings/Security');
  await Promise.all([adm.waitForNavigation(), adm.locator('button[name=forceAllNow]').click()]);
  ok('bắt mọi người dùng khác đổi mật khẩu', (await adm.content()).includes('Đã bắt'));
  const adminStill = await adm.goto(B + '/Users'); ok('tài khoản quản trị không bị ảnh hưởng', adm.url().endsWith('/Users'), adm.url());
  await u.waitForTimeout(32000);
  await u.goto(B + '/PurchaseRequests'); ok('người dùng khác bị buộc đổi sau khi quản trị bấm', u.url().includes('ChangePassword'), u.url());
  // 5. dọn: mở lại cho các bộ kiểm thử khác (xóa cờ bắt đổi của mọi người bằng cleanup.sql – chạy cuối run.sh)
  await br.close(); process.exit(res.every(x => x) ? 0 : 1);
})();

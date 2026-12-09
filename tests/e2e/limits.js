// Kiểm thử trình duyệt: xuất Excel toàn bộ kết quả lọc khi đã phân trang; đặt lại mật khẩu cổng NCC (buộc đổi ở lần đăng nhập tới). Dữ liệu thử: NCC e2e.ncc@example.vn (dọn bằng cleanup.sql).
const autoConfirm = require('./auto-confirm');
const { chromium } = require('playwright'); const B = process.env.EPROC_URL || 'http://host.docker.internal:8110';
const res = []; const ok = (n, c, d) => { res.push(c); console.log((c ? '  OK    ' : '  FAIL  ') + n + (c ? '' : '  → ' + d)); };
const STRONG = 'Kd9#mPq2vLx!', STRONG2 = 'Zt7$wRn5bYh@';
(async () => {
  const br = await chromium.launch();
  async function login(u, pw = 'Abc@123') { const ctx = await br.newContext({ viewport: { width: 1366, height: 900 }, acceptDownloads: true }); const p = await ctx.newPage();
    await p.goto(B + '/Account/Login'); await p.fill('[name=Username]', u); await p.fill('[name=Password]', pw);
    await Promise.all([p.waitForURL(x => !x.pathname.includes('Login')), p.press('[name=Password]', 'Enter')]); return p; }
  const adm = await login('admin');

  // 1. xuất toàn bộ kết quả lọc
  await adm.goto(B + '/Vendors?pageSize=10');
  const link = adm.locator('a:has-text("Xuất toàn bộ kết quả lọc")');
  ok('có nút xuất toàn bộ khi danh sách nhiều hơn một trang', (await link.count()) === 1);
  const pageDl = adm.waitForEvent('download', { timeout: 20000 });
  await adm.locator('.btn-outline-success.grid-cols-btn').first().click(); const d1 = await pageDl;
  const pageSize = (await (await d1.createReadStream()).toArray()).reduce((a, b) => a + b.length, 0);
  await adm.goto(B + '/Vendors?pageSize=10');
  const allDl = adm.waitForEvent('download', { timeout: 30000 });
  await link.click(); const d2 = await allDl;
  const allSize = (await (await d2.createReadStream()).toArray()).reduce((a, b) => a + b.length, 0);
  ok('file xuất toàn bộ là .xlsx và lớn hơn file chỉ một trang', /\.xlsx$/i.test(d2.suggestedFilename()) && allSize > pageSize, `${d2.suggestedFilename()} ${allSize} vs ${pageSize}`);
  await adm.waitForURL(u => !u.search.includes('exportAll'), { timeout: 15000 }).catch(() => {});
  ok('sau khi xuất tự quay về danh sách thường, giữ cỡ trang', adm.url().includes('/Vendors') && !adm.url().includes('exportAll') && adm.url().includes('pageSize=10'), adm.url());

  // 2. NCC đăng ký → mua hàng đặt lại mật khẩu → buộc đổi
  const vctx = await br.newContext(); const v = await vctx.newPage();
  await v.goto(B + '/PortalAccount/Register');
  await v.fill('[name=TaxCode]', '0999888777'); await v.fill('[name=CompanyName]', 'Công ty E2E NCC thử'); await v.fill('[name=FullName]', 'Người đại diện E2E'); await v.fill('[name=Email]', 'e2e.ncc@example.vn');
  await v.fill('[name=Password]', STRONG); await v.fill('[name=ConfirmPassword]', STRONG); await v.locator('input[name=CategoryIds]').first().check().catch(() => {}); await v.locator('input[name=Agree]').check();
  await Promise.all([v.waitForNavigation(), v.locator('form button.btn-primary, form button[type=submit]').last().click()]);
  const registered = !v.url().includes('/Register');
  ok('NCC đăng ký được trên cổng', registered, v.url());
  const buyer = await login('buyer');
  await buyer.goto(B + '/Vendors?keyword=E2E NCC'); await buyer.locator('tbody a', { hasText: 'E2E NCC' }).first().click(); await buyer.waitForLoadState();
  await autoConfirm(buyer);
  await Promise.all([buyer.waitForNavigation(), buyer.locator('tr:has-text("e2e.ncc@example.vn") button[value=resetpw]').click()]);
  const temp = (await buyer.locator('code.user-select-all').first().innerText().catch(() => '')).trim();
  ok('hiện mật khẩu tạm một lần, đạt chính sách', temp.length === 12 && /[a-z]/.test(temp) && /[A-Z]/.test(temp) && /\d/.test(temp) && /[^A-Za-z0-9]/.test(temp), temp.length + '');
  await buyer.reload(); ok('tải lại không còn thấy mật khẩu tạm', (await buyer.locator('code.user-select-all').count()) === 0);
  const old = await br.newContext(); const op = await old.newPage(); await op.goto(B + '/PortalAccount/Login'); await op.fill('[name=Email]', 'e2e.ncc@example.vn'); await op.fill('[name=Password]', STRONG);
  await op.press('[name=Password]', 'Enter'); await op.waitForLoadState(); ok('mật khẩu cũ không còn dùng được', op.url().includes('PortalAccount/Login'), op.url());
  const nctx = await br.newContext(); const n = await nctx.newPage(); await n.goto(B + '/PortalAccount/Login'); await n.fill('[name=Email]', 'e2e.ncc@example.vn'); await n.fill('[name=Password]', temp);
  await Promise.all([n.waitForURL(x => !x.pathname.includes('PortalAccount'), { timeout: 15000 }).catch(() => {}), n.press('[name=Password]', 'Enter')]);
  await n.waitForLoadState();
  ok('đăng nhập bằng mật khẩu tạm bị chuyển tới trang đổi mật khẩu', n.url().includes('/Portal/Profile') && n.url().includes('forced=1'), n.url());
  await n.goto(B + '/PortalOrders'); ok('không vào được trang khác khi chưa đổi', n.url().includes('/Portal/Profile'), n.url());
  await n.fill('[name=currentPassword]', temp); await n.fill('[name=newPassword]', 'Password2027'); await n.fill('[name=confirmPassword]', 'Password2027');
  await Promise.all([n.waitForNavigation(), n.locator('form:has([name=newPassword]) button').first().click()]);
  await n.goto(B + '/PortalOrders'); ok('mật khẩu yếu bị từ chối, vẫn bị giữ ở trang đổi', n.url().includes('/Portal/Profile'), n.url());
  await n.fill('[name=currentPassword]', temp); await n.fill('[name=newPassword]', STRONG2); await n.fill('[name=confirmPassword]', STRONG2);
  await Promise.all([n.waitForNavigation(), n.locator('form:has([name=newPassword]) button').first().click()]);
  await n.goto(B + '/PortalOrders'); ok('đổi xong vào được cổng', n.url().includes('/PortalOrders'), n.url());
  await br.close(); process.exit(res.every(x => x) ? 0 : 1);
})();

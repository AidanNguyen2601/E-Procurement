// Thông báo phải là của hệ thống: hộp xác nhận, thông báo nổi, nhắc nhập liệu – không còn hộp thoại / bong bóng của trình duyệt.
const { chromium } = require('playwright'); const B = process.env.EPROC_URL || 'http://host.docker.internal:8110';
const res = []; const ok = (n, c, d) => { res.push(c); console.log((c ? '  OK    ' : '  FAIL  ') + n + (c ? '' : '  → ' + d)); };
(async () => {
  const br = await chromium.launch(); const ctx = await br.newContext({ viewport: { width: 1366, height: 800 } }); const p = await ctx.newPage();
  const native = [], errs = []; p.on('dialog', d => { native.push(d.message()); d.dismiss(); }); p.on('pageerror', e => errs.push(String(e)));
  const box = p.locator('dialog.eproc-dialog[open]');

  // nhắc nhập liệu ở trang đăng nhập
  await p.goto(B + '/Account/Login'); await p.locator('form button[type=submit], form button:not([type])').first().click();
  const hint = p.locator('.eproc-invalid, .field-validation-error, .text-danger li').first();
  await hint.waitFor(); ok('đăng nhập để trống: lời nhắc nằm trong trang', (await hint.innerText()).length > 3 && p.url().includes('/Account/Login'), await hint.innerText());
  await p.fill('[name=Username]', 'admin'); await p.fill('[name=Password]', 'Abc@123');
  ok('nhập xong thì lời nhắc biến mất', (await p.locator('.eproc-invalid').count()) === 0);
  await Promise.all([p.waitForURL(x => !x.pathname.includes('Login')), p.press('[name=Password]', 'Enter')]);

  // hộp xác nhận: Hủy / Esc / bấm ra ngoài không gửi; Đồng ý gửi đúng nút
  await p.goto(B + '/Settings/Workflow');
  const posts = []; p.on('request', r => { if (r.method() === 'POST') posts.push(r.postData() || ''); });
  const reset = p.locator('button[name=reset]');
  await reset.click(); await box.waitFor();
  ok('hộp xác nhận của hệ thống hiện câu hỏi', (await box.innerText()).includes('Khôi phục theo cấu hình mặc định?'), await box.innerText());
  if (process.env.SHOTS) await p.screenshot({ path: process.env.SHOTS + '/confirm.png' });
  await box.locator('[data-cancel]').click(); await p.waitForTimeout(300);
  ok('Hủy: không gửi gì', posts.length === 0 && (await box.count()) === 0, posts.length);
  await reset.click(); await box.waitFor(); await p.keyboard.press('Escape'); await p.waitForTimeout(300);
  ok('Esc: không gửi gì', posts.length === 0 && (await box.count()) === 0, posts.length);
  await reset.click(); await box.waitFor(); await p.mouse.click(5, 5); await p.waitForTimeout(300);
  ok('bấm ra ngoài: không gửi gì', posts.length === 0 && (await box.count()) === 0, posts.length);
  await reset.click(); await box.waitFor();
  await Promise.all([p.waitForNavigation(), box.locator('[data-ok]').click()]);
  ok('Đồng ý: gửi một lần, kèm đúng nút đã bấm', posts.length === 1 && posts[0].includes('reset=true'), posts.length + ' ' + (posts[0] || '').slice(0, 120));

  // form có ô tiền: Hủy xác nhận không được làm đổi giá trị đang nhập
  await p.goto(B + '/Savings');
  const money = p.locator('input[data-money]:visible').first();
  if (await money.count()) {
    await money.fill('1234567'); const shown = await money.inputValue();
    await p.evaluate(() => document.querySelector('input[data-money]').form.setAttribute('data-confirm', 'thử'));
    await p.evaluate(() => { const f = document.querySelector('input[data-money]').form; f.noValidate = true; f.requestSubmit(); });
    await box.waitFor(); await box.locator('[data-cancel]').click(); await p.waitForTimeout(200);
    ok('Hủy xác nhận: ô tiền giữ nguyên định dạng', (await money.inputValue()) === shown, shown + ' → ' + await money.inputValue());
    await p.evaluate(() => { document.querySelector('input[data-money]').form.noValidate = false; });
  } else ok('có ô tiền để kiểm', false, 'không thấy input[data-money]');

  // nhắc nhập liệu trong trang nội bộ, và thông báo nổi
  await p.goto(B + '/PurchaseRequests/Create'); await p.locator('input[name=Title]').fill('');
  await p.evaluate(() => { const f = document.querySelector('input[name=Title]').form; document.querySelector('input[name=Title]').required = true; f.requestSubmit(); });
  await p.locator('.eproc-invalid').first().waitFor();
  ok('ô bắt buộc để trống: lời nhắc dưới ô, con trỏ nhảy tới ô', (await p.locator('input[name=Title].is-invalid').count()) === 1 && await p.evaluate(() => document.activeElement.name) === 'Title');
  await p.evaluate(() => eproc.notify('Thử thông báo', 'warning'));
  ok('thông báo nổi của hệ thống', (await p.locator('.eproc-toast.warning').innerText()).includes('Thử thông báo'));
  if (process.env.SHOTS) await p.screenshot({ path: process.env.SHOTS + '/invalid.png' });
  ok('không có hộp thoại nào của trình duyệt', native.length === 0, native.join('|'));
  ok('không có lỗi JavaScript', errs.length === 0, errs.join('|'));
  await br.close(); process.exit(res.every(x => x) ? 0 : 1);
})();

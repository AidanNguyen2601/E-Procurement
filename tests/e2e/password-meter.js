// Chỉ báo độ mạnh mật khẩu: hiện đúng theo chính sách, không chặn việc gửi (máy chủ vẫn quyết định), có nút hiện / ẩn.
const { chromium } = require('playwright'); const B = process.env.EPROC_URL || 'http://host.docker.internal:8110';
const res = []; const ok = (n, c, d) => { res.push(c); console.log((c ? '  OK    ' : '  FAIL  ') + n + (c ? '' : '  → ' + d)); };
(async () => {
  const br = await chromium.launch(); const p = await (await br.newContext({ viewport: { width: 1366, height: 800 } })).newPage();
  const errs = []; p.on('pageerror', e => errs.push(String(e)));
  await p.goto(B + '/Account/Login'); await p.fill('[name=Username]', 'admin'); await p.fill('[name=Password]', 'Abc@123');
  await Promise.all([p.waitForURL(x => !x.pathname.includes('Login')), p.press('[name=Password]', 'Enter')]);
  const meter = () => p.locator('.pw-meter'); const label = async () => (await p.locator('.pw-label').innerText()).trim();

  // đổi mật khẩu của chính mình
  await p.goto(B + '/Account/ChangePassword'); const f = p.locator('input[data-password-meter]');
  ok('ô mật khẩu mới có chỉ báo, chưa gõ thì ẩn', (await f.count()) === 1 && !(await meter().isVisible()));
  const minAttr = await f.getAttribute('data-min'); ok('số ký tự tối thiểu lấy từ chính sách máy chủ (10)', minAttr === '10', minAttr);
  await f.fill('abc'); ok('mật khẩu ngắn: Yếu, các điều kiện chưa đạt', (await meter().isVisible()) && (await label()).includes('Yếu') && (await p.locator('.pw-rules li.ok').count()) < 4);
  await f.fill('chuthuongthoi'); ok('đủ dài nhưng một nhóm ký tự: vẫn Yếu, đạt 3/4 điều kiện', (await label()).includes('Yếu') && (await p.locator('.pw-rules li.ok').count()) === 3, await label());
  await f.fill('Abcdef1234'); ok('đạt đủ điều kiện: Trung bình', (await label()).includes('Trung bình') && (await p.locator('.pw-rules li.ok').count()) === 4, await label());
  await f.fill('Zq7!mRt2#vLp9xKd'); ok('dài, đủ 4 nhóm: Mạnh', (await label()).includes('Mạnh'), await label());
  await f.fill('aaaaaaaaaaaa1A'); ok('chỉ lặp vài ký tự: không đạt điều kiện lặp', (await p.locator('.pw-rules li:not(.ok)').allInnerTexts()).some(t => t.includes('lặp')), await p.locator('.pw-rules').innerText());
  const eye = p.locator('.pw-eye'); await eye.click(); ok('nút hiện mật khẩu đổi loại ô', (await f.getAttribute('type')) === 'text'); await eye.click(); ok('bấm lại thì ẩn', (await f.getAttribute('type')) === 'password');
  await p.evaluate(() => { document.documentElement.lang = 'en'; });
  const posted = []; p.on('request', r => { if (r.method() === 'POST') posted.push(r.url()); });
  await p.fill('[name=CurrentPassword]', 'sai-mat-khau-hien-tai'); await f.fill('abc'); await p.fill('[name=ConfirmPassword]', 'abc');
  await Promise.all([p.waitForNavigation(), p.locator('form button.btn-primary, form button[type=submit]').first().click()]);
  ok('không chặn gửi: mật khẩu yếu vẫn được gửi và máy chủ trả lời', posted.some(u => u.includes('ChangePassword')) && (await p.content()).length > 500, posted.join(','));

  // tạo người dùng: loại trừ tên đăng nhập và email
  await p.goto(B + '/Users/Create'); const pw = p.locator('input[data-password-meter]');
  ok('form người dùng có chỉ báo', (await pw.count()) === 1);
  await p.fill('[name=Username]', 'tranvanabc'); await pw.fill('Xtranvanabc#2026');
  ok('chứa tên đăng nhập: điều kiện "Không chứa tên đăng nhập" không đạt', (await p.locator('.pw-rules li:not(.ok)').allInnerTexts()).some(t => t.includes('tên đăng nhập')), await p.locator('.pw-rules').innerText());
  await p.fill('[name=Username]', 'khacbiet'); ok('đổi tên đăng nhập thì điều kiện cập nhật ngay', (await p.locator('.pw-rules li:not(.ok)').count()) === 0);

  // cổng nhà cung cấp: trang đăng ký (khung _AuthLayout / _PortalLayout)
  const pg = await (await br.newContext()).newPage(); await pg.goto(B + '/PortalAccount/Register');
  const pf = pg.locator('input[data-password-meter]'); ok('trang đăng ký nhà cung cấp có chỉ báo', (await pf.count()) === 1);
  await pf.fill('Zq7!mRt2#vLp9xKd'); ok('đăng ký: Mạnh', (await pg.locator('.pw-label').innerText()).includes('Mạnh'));
  ok('không có lỗi JavaScript', errs.length === 0, errs.join('|'));
  await br.close(); process.exit(res.every(x => x) ? 0 : 1);
})();

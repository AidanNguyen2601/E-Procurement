// Màn hình hẹp: mọi trang trong menu không được tràn ngang ở 390px (điện thoại) và 768px (máy tính bảng).
// WIDTHS=390 để chạy một cỡ; SHOW=1 in ra phần tử gây tràn. Trang tải tệp / lỗi mạng được bỏ qua.
const { chromium } = require('playwright'); const B = process.env.EPROC_URL || 'http://host.docker.internal:8110';
const res = []; const ok = (n, c, d) => { res.push(c); console.log((c ? '  OK    ' : '  FAIL  ') + n + (c ? '' : '  → ' + d)); };
const SKIP = /Logout|\/Export|Download|\/Backup\/|\/Print|\.xlsx|\.csv|\/Lang|\/api\//i;
(async () => {
  const br = await chromium.launch(); const widths = (process.env.WIDTHS || '390,768').split(',').map(Number);
  const ctx = await br.newContext({ viewport: { width: 1366, height: 800 } }); const p = await ctx.newPage(); const errs = []; p.on('pageerror', e => errs.push(String(e)));
  await p.goto(B + '/Account/Login'); await p.fill('[name=Username]', 'admin'); await p.fill('[name=Password]', 'Abc@123');
  await Promise.all([p.waitForURL(x => !x.pathname.includes('Login')), p.press('[name=Password]', 'Enter')]);
  // menu dọc là nguồn danh sách trang đầy đủ nhất, kể cả khi tài khoản đang để menu ngang
  await p.goto(B + '/Appearance'); const original = await p.locator('input[name=Nav]:checked').getAttribute('value');
  await p.locator('input[name=Nav][value=left]').check({ force: true }); await Promise.all([p.waitForNavigation(), p.locator('button[name=scope][value=me]').click()]);
  await p.goto(B + '/');
  const hrefs = [...new Set(await p.locator('.sidebar nav a[href^="/"]').evaluateAll(a => a.map(x => x.getAttribute('href').split('#')[0])))].filter(h => h && !SKIP.test(h));
  console.log(`  (${hrefs.length} trang)`);
  const probe = () => p.evaluate(() => {
    const root = document.scrollingElement, vw = root.clientWidth, over = root.scrollWidth - vw;
    if (over <= 1) return { over: 0, who: '' };
    const bad = [...document.querySelectorAll('body *')].filter(e => { const r = e.getBoundingClientRect(); const cs = getComputedStyle(e); return r.width > 0 && r.right > vw + 1 && cs.position !== 'fixed' && !e.closest('.grid-host, .grid-host-wrap, .table-responsive, .dropdown-menu, [style*="overflow"], .sidebar'); })
      .map(e => (e.tagName.toLowerCase() + (e.className && typeof e.className === 'string' ? '.' + e.className.trim().split(/\s+/).slice(0, 2).join('.') : '')) + '@' + Math.round(e.getBoundingClientRect().right));
    return { over, who: [...new Set(bad)].slice(0, 4).join(' ') };
  });
  for (const w of widths) {
    await p.setViewportSize({ width: w, height: 800 }); const bad = [];
    for (const h of hrefs) {
      try { const r = await p.goto(B + h, { waitUntil: 'domcontentloaded', timeout: 20000 }); if (!r || r.status() >= 400) continue; await p.waitForTimeout(120); } catch { continue; }
      const m = await probe(); if (m.over > 0) bad.push(`${h} (+${m.over}px) ${m.who}`);
    }
    ok(`${w}px: không trang nào tràn ngang (${hrefs.length} trang)`, bad.length === 0, '\n      ' + bad.join('\n      '));
  }
  await p.setViewportSize({ width: 1366, height: 800 }); await p.goto(B + '/Appearance');
  await p.locator(`input[name=Nav][value=${original}]`).check({ force: true }); await Promise.all([p.waitForNavigation(), p.locator('button[name=scope][value=me]').click()]);
  ok('không có lỗi JavaScript', errs.length === 0, errs.slice(0, 3).join('|'));
  await br.close(); process.exit(res.every(x => x) ? 0 : 1);
})();

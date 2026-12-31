// Bảng danh sách: ẩn / đổi thứ tự / đổi độ rộng cột, nhớ theo tài khoản và dùng chung giữa các trang chi tiết; bảng có ô nhập; màn cảm ứng.
const { chromium } = require('playwright'); const B = process.env.EPROC_URL || 'http://host.docker.internal:8110';
const res = []; const ok = (n, c, d) => { res.push(c); console.log((c ? '  OK    ' : '  FAIL  ') + n + (c ? '' : '  → ' + d)); };
(async () => {
  const br = await chromium.launch(); const errs = [];
  async function login(u, opts) { const ctx = await br.newContext(opts || { viewport: { width: 1366, height: 900 } }); const p = await ctx.newPage(); p.on('pageerror', e => errs.push(String(e)));
    await p.goto(B + '/Account/Login'); await p.fill('[name=Username]', u); await p.fill('[name=Password]', 'Abc@123');
    await Promise.all([p.waitForURL(x => !x.pathname.includes('Login')), p.press('[name=Password]', 'Enter')]); return p; }
  const table = p => p.locator('table.grid-enhanced').first();
  const heads = async p => (await table(p).locator('thead th:visible').allInnerTexts()).map(s => s.trim()).join('|');
  const panel = p => p.locator('.grid-panel:visible');
  const openPanel = p => p.locator('.grid-cols-btn:has-text("Cột")').first().click();
  const saved = p => p.waitForResponse(r => r.url().includes('/GridPrefs/Save'));
  const reset = async p => { await openPanel(p); await Promise.all([saved(p).catch(() => {}), panel(p).locator('button:has-text("Đặt lại")').click()]); await p.keyboard.press('Escape'); };

  const a = await login('admin');
  await a.goto(B + '/PurchaseOrders'); await reset(a); const h0 = await heads(a);
  await openPanel(a); await Promise.all([saved(a), panel(a).locator('.grid-panel-item input').nth(1).uncheck()]);
  await Promise.all([saved(a), panel(a).locator('.grid-move[aria-label^="Chuyển ra sau"]').first().click()]);
  await a.keyboard.press('Escape'); const h1 = await heads(a);
  ok('ẩn một cột và đổi thứ tự bằng nút', h1 !== h0 && h1.split('|').length === h0.split('|').length - 1, h0 + ' → ' + h1);
  const th = table(a).locator('thead th:visible').first(); const w0 = (await th.boundingBox()).width;
  const hb = await th.locator('.grid-rs').boundingBox(); await a.mouse.move(hb.x + 3, hb.y + 5); await a.mouse.down(); await a.mouse.move(hb.x + 83, hb.y + 5, { steps: 4 });
  await Promise.all([saved(a), a.mouse.up()]); const w1 = (await th.boundingBox()).width;
  ok('kéo đổi độ rộng', w1 > w0 + 50, w0 + ' → ' + w1);

  const other = await login('admin'); await other.goto(B + '/PurchaseOrders');
  ok('đăng nhập ở trình duyệt khác vẫn thấy thiết lập', await heads(other) === h1, await heads(other));
  const buyer = await login('buyer'); await buyer.goto(B + '/PurchaseOrders');
  ok('người khác không bị ảnh hưởng', (await heads(buyer)).split('|').length === h0.split('|').length, await heads(buyer));
  await reset(other); await a.reload(); ok('đặt lại: về mặc định ở mọi nơi', await heads(a) === h0, await heads(a));

  // trang chi tiết: thiết lập dùng chung giữa các hồ sơ
  const links = [...new Set(await a.locator('tbody a[href*="/PurchaseOrders/Details/"]').evaluateAll(x => x.map(e => e.getAttribute('href'))))].slice(0, 2);
  await a.goto(B + links[0]); await reset(a); const n0 = (await heads(a)).split('|').length;
  await openPanel(a); await Promise.all([saved(a), panel(a).locator('.grid-panel-item input').nth(1).uncheck()]);
  await a.goto(B + links[1]); ok('ẩn cột ở đơn này thì đơn khác cũng ẩn', (await heads(a)).split('|').length === n0 - 1, links.join(' ') + ' ' + await heads(a));
  await reset(a);

  // danh sách có ô nhập trong dòng
  // báo cáo lọc theo năm hiện tại: xem năm trước để luôn có dữ liệu (đầu năm mới chưa có số liệu)
  const last = new Date().getFullYear() - 1;
  for (const url of ['/Approvals', '/Inventory', `/Savings?year=${last}`, `/Kraljic?from=${last}-01-01`, '/Anomalies', '/Contracts/Renewals', '/Sod', '/Ordering']) {
    await a.goto(B + url);
    const want = await a.locator('table[data-grid="on"]').evaluateAll(t => t.filter(x => [...x.tBodies].some(b => [...b.rows].some(r => r.cells.length > 1))).length);
    // chỉ đếm bảng có dữ liệu: bảng trống (một dòng "không có dữ liệu") có hay không có nút Cột đều được
    const got = await a.locator('table[data-grid="on"].grid-enhanced').evaluateAll(t => t.filter(x => [...x.tBodies].some(b => [...b.rows].some(r => r.cells.length > 1))).length);
    ok(`${url}: bảng có dữ liệu đều có nút Cột (${got}/${want})`, got === want, got + '/' + want);
  }
  await a.goto(B + `/Kraljic?from=${last}-01-01`); await reset(a);
  await openPanel(a); const boxes = panel(a).locator('.grid-panel-item input');
  ok('cột có ô nhập không ẩn được', await boxes.evaluateAll(x => x.some(e => e.disabled) && x.some(e => !e.disabled)), await boxes.count());
  // đổi thứ tự không làm hỏng biểu mẫu trong ô
  const owned = () => table(a).evaluate(t => [...t.querySelectorAll('tbody input, tbody select, tbody button')].every(e => !!e.form && e.closest('tr').contains(e.form)));
  const before = await owned();
  await Promise.all([saved(a), panel(a).locator('.grid-move[aria-label^="Chuyển ra sau"]').first().click()]);
  ok('biểu mẫu trong ô vẫn gắn đúng sau khi đổi cột', before && await owned(), before);
  await a.keyboard.press('Escape'); await reset(a);

  // bảng gộp dòng và trang công khai
  await a.goto(B + '/Quotes/Competitive');
  ok('bảng gộp dòng có nút Cột, không cắt trang', await a.locator('table.grid-enhanced.grid-fixed-order').count() === 1 && await a.locator('table.grid-paged').count() === 0, '');
  const anon = await (await br.newContext()).newPage(); anon.on('pageerror', e => errs.push(String(e))); await anon.goto(B + '/Tenders/Public');
  ok('trang gói thầu công khai có nút Cột', await anon.locator('.grid-cols-btn').count() > 0, '');

  // cảm ứng: kéo mép cột bằng ngón tay
  const t = await login('admin', { viewport: { width: 1024, height: 900 }, hasTouch: true, isMobile: true }); await t.goto(B + '/PurchaseOrders');
  const tth = table(t).locator('thead th:visible').first(); const tw0 = (await tth.boundingBox()).width; const r = await tth.locator('.grid-rs').boundingBox();
  const cdp = await t.context().newCDPSession(t); const touch = (type, x) => cdp.send('Input.dispatchTouchEvent', { type, touchPoints: type === 'touchEnd' ? [] : [{ x, y: r.y + r.height / 2 }] });
  await touch('touchStart', r.x + r.width / 2); for (const dx of [20, 40, 60]) await touch('touchMove', r.x + r.width / 2 + dx); await Promise.all([saved(t), touch('touchEnd')]);
  const tw1 = (await tth.boundingBox()).width; ok('cảm ứng: kéo đổi độ rộng', tw1 > tw0 + 30, tw0 + ' → ' + tw1);
  await reset(t);
  ok('không có lỗi JavaScript', errs.length === 0, errs.slice(0, 3).join('|'));
  await br.close(); process.exit(res.every(x => x) ? 0 : 1);
})();

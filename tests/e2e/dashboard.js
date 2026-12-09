// Kiểm thử trình duyệt cho Dashboard dạng widget: tùy chỉnh (thêm / xóa / đổi cỡ / đổi chỗ / tham số), lưu theo người dùng,
// mặc định theo vai trò do quản trị đặt, widget báo cáo đã lưu, phân quyền. Dữ liệu thử: bố cục và báo cáo "E2E ..." (dọn bằng cleanup.sql).
const autoConfirm = require('./auto-confirm');
const { chromium } = require('playwright'); const B = process.env.EPROC_URL || 'http://host.docker.internal:8110';
const res = []; const ok = (n, c, d) => { res.push(c); console.log((c ? '  OK    ' : '  FAIL  ') + n + (c ? '' : '  → ' + d)); };
(async () => {
  const br = await chromium.launch();
  async function login(u) { const ctx = await br.newContext({ viewport: { width: 1366, height: 900 } }); const p = await ctx.newPage(); p.errs = []; p.on('pageerror', e => p.errs.push(String(e)));
    await p.goto(B + '/Account/Login'); await p.fill('[name=Username]', u); await p.fill('[name=Password]', 'Abc@123');
    await Promise.all([p.waitForURL(x => !x.pathname.includes('Login')), p.press('[name=Password]', 'Enter')]); await autoConfirm(p); return p; }
  const types = p => p.locator('#dashGrid > .dash-item').evaluateAll(els => els.map(e => e.dataset.type));
  const save = async p => Promise.all([p.waitForNavigation(), p.click('button:has-text("Lưu bố cục")')]);
  const add = async (p, key) => { await p.click('button:has-text("+ Thêm widget")'); await p.click(`[data-add="${key}"]`); };

  const adm = await login('admin'), buyer = await login('buyer'), req = await login('requester');
  await buyer.goto(B + '/'); const def = await types(buyer);
  ok('bố cục mặc định của người mua hàng có widget chi tiêu và đơn chờ giao', def.includes('spend-trend') && def.includes('open-orders') && def.includes('tasks'), def.join());
  await req.goto(B + '/'); const rd = await types(req);
  ok('người đề nghị không thấy widget chi tiêu / NCC', !rd.some(t => t.startsWith('kpi-spend') || t === 'top-vendors' || t === 'open-orders'), rd.join());
  await req.goto(B + '/?edit=true'); await req.click('button:has-text("+ Thêm widget")');
  ok('menu thêm widget của người đề nghị không có widget bị cấm', (await req.locator('[data-add="top-vendors"]').count()) === 0 && (await req.locator('[data-add="report"]').count()) === 0 && (await req.locator('[data-add="my-requests"]').count()) === 1);

  // người mua hàng tùy chỉnh: xóa, đổi cỡ, đổi chỗ, tham số
  await buyer.goto(B + '/'); await Promise.all([buyer.waitForNavigation(), buyer.click('text=Tùy chỉnh Dashboard')]);
  await buyer.locator('.dash-item[data-type="top-vendors"] [data-remove]').click();
  await buyer.locator('.dash-item[data-type="spend-trend"] [data-width]').selectOption('12');
  await buyer.locator('.dash-item[data-type="spend-trend"] [data-param="months"]').selectOption('12');
  await buyer.locator('.dash-item[data-type="my-requests"] [data-move="-1"]').click();
  await save(buyer);
  let t = await types(buyer);
  ok('đã lưu: xóa Top NCC, thứ tự mới', !t.includes('top-vendors') && t.indexOf('my-requests') < def.indexOf('my-requests'), t.join());
  ok('đã lưu: biểu đồ 12 tháng, rộng 12/12', (await buyer.locator('.dash-item[data-type="spend-trend"] .col-item').count()) === 12 && ((await buyer.locator('.dash-item[data-type="spend-trend"]').getAttribute('class')) || '').includes('col-lg-12'));
  await buyer.reload(); ok('tải lại vẫn giữ bố cục', (await types(buyer)).join() === t.join());
  // thêm lại widget
  await buyer.goto(B + '/?edit=true'); await add(buyer, 'top-vendors');
  await buyer.click('button:has-text("+ Thêm widget")'); ok('widget đã có thì không thêm lần hai', await buyer.locator('[data-add="top-vendors"]').isDisabled()); await buyer.keyboard.press('Escape');
  await save(buyer); ok('widget thêm lại có số liệu', (await types(buyer)).includes('top-vendors') && (await buyer.locator('.dash-item[data-type="top-vendors"] .progress').count()) > 0);
  // bố cục của người này không ảnh hưởng người khác
  await req.goto(B + '/'); ok('bố cục riêng không ảnh hưởng người khác', (await types(req)).join() === rd.join());
  // về mặc định
  await buyer.goto(B + '/?edit=true'); await Promise.all([buyer.waitForNavigation(), buyer.click('button:has-text("Về mặc định")')]);
  ok('về mặc định khôi phục bố cục gốc', (await types(buyer)).join() === def.join(), (await types(buyer)).join());

  // báo cáo đã lưu → widget
  await adm.goto(B + '/ReportBuilder/Designer?dataset=po'); 
  if ((await adm.locator('input[name=Name], #Name').count()) === 0) await adm.goto(B + '/ReportBuilder/Designer');
  await adm.locator('input[name=Name]').first().fill('E2E báo cáo PO theo nhà cung cấp');
  await adm.locator('input[name=IsShared][type=checkbox]').first().check();
  await Promise.all([adm.waitForNavigation(), adm.locator('button[formaction*="Save"], button:has-text("Lưu thiết kế")').first().click()]);
  ok('quản trị lưu được báo cáo chia sẻ', adm.url().includes('/ReportBuilder/Designer'), adm.url());
  await buyer.goto(B + '/?edit=true'); await add(buyer, 'report');
  const rw = buyer.locator('.dash-item[data-type="report"]').last();
  await rw.locator('[data-param="report"]').selectOption({ label: 'E2E báo cáo PO theo nhà cung cấp' });
  await rw.locator('[data-param="view"]').selectOption('bar'); await rw.locator('[data-title]').fill('Chi theo NCC (E2E)');
  await save(buyer);
  const rbody = await buyer.locator('.dash-item[data-type="report"]').innerText();
  ok('widget báo cáo hiển thị tiêu đề riêng và dữ liệu dạng biểu đồ', rbody.includes('Chi theo NCC (E2E)') && (await buyer.locator('.dash-item[data-type="report"] .bar-row').count()) > 0, rbody.slice(0, 200));

  // quản trị đặt mặc định cho vai trò Người đề nghị
  await adm.goto(B + '/?role=Requester');
  ok('quản trị mở được chế độ đặt mặc định theo vai trò', (await adm.locator('text=Đang đặt bố cục mặc định cho vai trò').count()) === 1);
  await adm.locator('.dash-item[data-type="kpi-open-rfq"] [data-remove]').click(); await save(adm);
  await req.goto(B + '/'); ok('người đề nghị nhận bố cục mặc định mới', !(await types(req)).includes('kpi-open-rfq'), (await types(req)).join());
  await req.goto(B + '/?role=Admin'); ok('người thường không vào được chế độ đặt mặc định', (await req.locator('text=Đang đặt bố cục mặc định').count()) === 0);
  const token = await req.locator('input[name=__RequestVerificationToken]').first().getAttribute('value').catch(() => null);
  if (token) { const r = await req.request.post(B + '/Home/SaveLayout', { form: { __RequestVerificationToken: token, layout: '[]', role: 'Admin' }, maxRedirects: 0 }); ok('người thường không lưu được bố cục vai trò (bị từ chối)', r.status() === 403 || (r.status() === 302 && (r.headers().location || '').includes('AccessDenied')), r.status() + ' ' + r.headers().location); }
  await adm.goto(B + '/?role=Requester'); await Promise.all([adm.waitForNavigation(), adm.click('button:has-text("Về mặc định")')]);
  await req.goto(B + '/'); ok('xóa mặc định vai trò: trở lại mặc định hệ thống', (await types(req)).join() === rd.join(), (await types(req)).join());
  // kéo thả và bố cục chế độ tùy chỉnh (khung cao để không phải cuộn khi kéo)
  await buyer.setViewportSize({ width: 1366, height: 3200 }); await buyer.goto(B + '/?edit=true');
  const spill = await buyer.evaluate(() => [...document.querySelectorAll('.dash-item')].filter(i => [...i.children].some(c => c.getBoundingClientRect().bottom > i.getBoundingClientRect().bottom + 1)).length);
  ok('chế độ tùy chỉnh: không ô nào tràn xuống hàng dưới', spill === 0, spill);
  await buyer.locator('#dashGrid > .dash-item').last().locator('.dash-handle').dragTo(buyer.locator('#dashGrid > .dash-item').first(), { targetPosition: { x: 5, y: 5 } });
  const dragged = await types(buyer); await save(buyer);
  ok('kéo thả đổi chỗ và lưu được', dragged[0] !== def[0] && (await types(buyer)).join() === dragged.join(), dragged.join());
  // xem trước: số liệu hiện ngay khi thêm / đổi tham số, chưa cần lưu
  await buyer.setViewportSize({ width: 1366, height: 900 });
  await buyer.goto(B + '/?edit=true'); await Promise.all([buyer.waitForNavigation(), buyer.click('button:has-text("Về mặc định")')]);
  await buyer.goto(B + '/?edit=true'); await buyer.locator('.dash-item[data-type="top-vendors"] [data-remove]').click(); await add(buyer, 'top-vendors');
  await buyer.waitForSelector('.dash-item[data-type="top-vendors"] .progress'); ok('widget mới thêm hiện số liệu ngay', true);
  const trend = buyer.locator('.dash-item[data-type="spend-trend"]');
  await trend.locator('[data-param="months"]').selectOption('3');
  await buyer.waitForFunction(() => document.querySelectorAll('.dash-item[data-type="spend-trend"] .col-item').length === 3); ok('đổi tham số: biểu đồ tải lại ngay', true);
  await add(buyer, 'report'); const pv = buyer.locator('.dash-item[data-type="report"]').last();
  await pv.locator('[data-param="view"]').selectOption('bar');
  await pv.locator('[data-param="report"]').selectOption({ label: 'E2E báo cáo PO theo nhà cung cấp' });
  await pv.locator('.bar-row').first().waitFor(); ok('widget báo cáo xem trước được dạng biểu đồ', true);
  await buyer.goto(B + '/'); ok('xem trước không tự lưu', (await buyer.locator('.dash-item[data-type="report"]').count()) === 0);
  const tk = await req.goto(B + '/?edit=true').then(() => req.locator('#dashForm input[name=__RequestVerificationToken]').getAttribute('value'));
  const denied = await req.request.post(B + '/Home/Preview', { form: { __RequestVerificationToken: tk, widget: JSON.stringify([{ id: 'a', type: 'top-vendors', width: 4 }]) } });
  ok('không xem trước được widget ngoài quyền', denied.status() === 400, denied.status());

  // kéo bằng chuột qua trang dài: tới mép trên thì trang tự cuộn
  await buyer.setViewportSize({ width: 1366, height: 700 }); await buyer.goto(B + '/?edit=true');
  let order = await types(buyer);
  await buyer.locator('.dash-item').last().locator('.dash-handle').scrollIntoViewIfNeeded();
  let h = await buyer.locator('.dash-item').last().locator('.dash-handle b').boundingBox();
  await buyer.mouse.move(h.x + 5, h.y + 5); await buyer.mouse.down(); await buyer.mouse.move(300, 40, { steps: 8 });
  await buyer.waitForFunction(() => window.scrollY === 0); const first = await buyer.locator('.dash-item').first().boundingBox();
  await buyer.mouse.move(first.x + 20, first.y + 10, { steps: 4 }); await buyer.mouse.up();
  ok('kéo chuột qua trang dài: tự cuộn và đưa được ô cuối lên đầu', (await types(buyer))[0] === order[order.length - 1], (await types(buyer)).join());

  // cảm ứng trên khung điện thoại
  const mctx = await br.newContext({ viewport: { width: 390, height: 760 }, hasTouch: true, isMobile: true, storageState: await buyer.context().storageState() });
  const m = await mctx.newPage(); m.errs = []; m.on('pageerror', e => m.errs.push(String(e))); await m.goto(B + '/?edit=true');
  order = await types(m);
  const second = m.locator('.dash-item').nth(1).locator('.dash-handle b'); await second.scrollIntoViewIfNeeded();
  h = await second.boundingBox(); const cdp = await mctx.newCDPSession(m);
  const touch = (type, x, y) => cdp.send('Input.dispatchTouchEvent', { type, touchPoints: type === 'touchEnd' ? [] : [{ x, y }] });
  let y = h.y + h.height / 2; const x = h.x + 10; await touch('touchStart', x, y);
  for (; y > 40; y -= 25) await touch('touchMove', x, y);
  await touch('touchMove', x, 40); await m.waitForFunction(() => window.scrollY === 0);
  const top = await m.locator('.dash-item').first().boundingBox(); await touch('touchMove', x, Math.max(70, top.y + 20)); await touch('touchEnd');
  ok('kéo bằng ngón tay đổi được chỗ', (await types(m))[0] === order[1] && m.errs.length === 0, (await types(m)).slice(0, 3).join() + m.errs.join());
  await mctx.close();

  // áp mặc định vai trò cho cả người đã tự tùy chỉnh
  await buyer.setViewportSize({ width: 1366, height: 900 }); await buyer.goto(B + '/?edit=true');
  await buyer.locator('.dash-item[data-type="top-vendors"] [data-remove]').click(); await save(buyer);
  await adm.goto(B + '/?role=Buyer'); await adm.locator('.dash-item[data-type="spend-category"] [data-remove]').click(); await save(adm);
  await buyer.goto(B + '/'); ok('mặc định mới không đè bố cục riêng', (await types(buyer)).includes('spend-category'));
  await adm.goto(B + '/?role=Buyer'); await adm.check('[name=applyToAll]'); await save(adm);
  await buyer.goto(B + '/'); const after = await types(buyer);
  ok('chọn áp dụng: người đã tùy chỉnh nhận mặc định vai trò', !after.includes('spend-category') && after.includes('top-vendors'), after.join());
  ok('một pháp nhân thì không hỏi phạm vi lưu', (await adm.locator('[name=thisCompany]').count()) === 0);
  await Promise.all([adm.waitForNavigation(), adm.click('button:has-text("Về mặc định")')]);

  ok('không có lỗi JavaScript', [adm, buyer, req].every(p => p.errs.length === 0), [adm, buyer, req].flatMap(p => p.errs).join('|'));
  await br.close(); process.exit(res.every(x => x) ? 0 : 1);
})();

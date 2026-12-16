// Tìm kiếm toàn cục, email NCC, báo cáo gửi email, kho nhiều điểm + kiểm kê (giao diện web). cleanup.sql dọn kho E2E-WH.
const { chromium, request } = require('playwright'); const autoConfirm = require('./auto-confirm'); const B = process.env.EPROC_URL || 'http://host.docker.internal:8110';
const res = []; const ok = (n, c, d) => { res.push(c); console.log((c ? '  OK    ' : '  FAIL  ') + n + (c ? '' : '  → ' + d)); };
(async () => {
  const br = await chromium.launch(); const errs = [];
  const login = async u => {
    const p = await (await br.newContext({ viewport: { width: 1366, height: 800 } })).newPage(); p.on('pageerror', e => errs.push(String(e)));
    await p.goto(B + '/Account/Login'); await p.fill('[name=Username]', u); await p.fill('[name=Password]', 'Abc@123');
    await Promise.all([p.waitForURL(x => !x.pathname.includes('Login')), p.press('[name=Password]', 'Enter')]); await autoConfirm(p); return p;
  };
  const buyer = await login('buyer');
  // tìm kiếm
  const sg = await buyer.request.get(B + '/Search/Suggest?q=PO');
  ok("gợi ý tìm kiếm trả về 200", sg.status() === 200);
  await buyer.goto(B + '/Search?q=' + encodeURIComponent('công ty'));
  ok('trang tìm kiếm mở được', (await buyer.locator('h1,h2').count()) > 0 && !(await buyer.content()).includes('Exception'));
  // email NCC + báo cáo định kỳ
  await buyer.goto(B + '/VendorMails');
  ok('hộp thư gửi NCC mở được', buyer.url().includes('/VendorMails') && (await buyer.content()).includes('Email'));
  await buyer.goto(B + '/ReportSubscriptions');
  ok('trang báo cáo gửi email mở được', buyer.url().includes('/ReportSubscriptions'));
  // kho
  await buyer.goto(B + '/Warehouses/Create'); await buyer.fill('#Code', 'E2E-WH'); await buyer.fill('#Name', 'Kho E2E'); await buyer.fill('#Address', 'E2E');
  await Promise.all([buyer.waitForNavigation(), buyer.locator('form button.btn-primary').first().click()]);
  await buyer.goto(B + '/Warehouses');
  ok('tạo kho mới và thấy ở danh sách', (await buyer.content()).includes('E2E-WH'));
  await buyer.goto(B + '/Warehouses/Create'); await buyer.fill('#Code', 'E2E-WH'); await buyer.fill('#Name', 'Kho trùng');
  await Promise.all([buyer.waitForNavigation(), buyer.locator('form button.btn-primary').first().click()]);
  ok('trùng mã kho bị từ chối', buyer.url().includes('/Warehouses/Create') || (await buyer.content()).includes('đã có'), buyer.url());
  await buyer.goto(B + '/Warehouses/CreateTransfer');
  ok('form chuyển kho mở được', (await buyer.locator('form').count()) > 0);
  // kiểm kê
  await buyer.goto(B + '/Stocktakes/Create');
  const whSel = buyer.locator('#warehouseId'); const val = await whSel.locator('option', { hasText: 'Kho E2E' }).getAttribute('value');
  await whSel.selectOption(val); await buyer.check('#includeZero');
  await Promise.all([buyer.waitForNavigation(), buyer.locator('form.card button.btn-primary').click()]);
  ok('mở đợt kiểm kê (đếm mù)', /Stocktakes\/(Count|Details)\/\d+/.test(buyer.url()), buyer.url());
  const id = (buyer.url().match(/Stocktakes\/\w+\/(\d+)/) || [])[1];
  if (id) {
    await buyer.goto(B + '/Stocktakes/Count/' + id);
    const n = await buyer.locator('input[name$=".Counted"]').count();
    if (n > 0) { await buyer.locator('input[name$=".Counted"]').first().fill('7');
      await Promise.all([buyer.waitForNavigation(), buyer.locator('button[name=submit][value=true]').click()]);
      const dir = await login('director'); await dir.goto(B + '/Stocktakes/Details/' + id);
      ok('giám đốc thấy nút duyệt khi có chênh lệch', (await dir.locator('button[name=approve][value=true]').count()) === 1);
      if (await dir.locator('.sign-password').count()) await dir.fill('.sign-password', 'Abc@123');
      await Promise.all([dir.waitForNavigation(), dir.locator('button[name=approve][value=true]').click()]);
      ok('duyệt kiểm kê điều chỉnh tồn', (await dir.content()).includes('Đã điều chỉnh') || (await dir.locator('button[name=approve]').count()) === 0, dir.url() + ' | ' + (await dir.locator('.alert').allInnerTexts()).join(' ; '));
    } else ok('đợt kiểm kê có dòng để đếm', false, 'không có dòng');
  }
  // ----- hủy phiếu nhận, kiểm kê trên điện thoại, hai người duyệt cùng lúc -----
  const api = await request.newContext({ baseURL: B });
  const call = async (token, method, path, data) => {
    const r = await api.fetch('/api/mobile/' + path, { method, data, maxRedirects: 0, headers: token ? { Authorization: 'Bearer ' + token } : {} });
    let body = null; try { body = await r.json(); } catch { /* không phải JSON */ }
    return { status: r.status(), body };
  };
  const token = (await call(null, 'POST', 'auth/login', { username: 'buyer', password: 'Abc@123', device: 'e2e-ops' })).body.token;
  ok('thông báo đẩy tắt khi chưa cấu hình Firebase', (await call(token, 'GET', 'push/config')).body.enabled === false);

  const open = (await call(token, 'GET', 'receiving/orders')).body.items.find(o => o.number.startsWith('E2E-PO-RC'));
  ok('có đơn thử đang chờ nhận', !!open);
  if (open) {
    const order = (await call(token, 'GET', 'receiving/orders/' + open.id)).body;
    const line = order.lines.find(l => l.remaining > 0);
    const got = await call(token, 'POST', 'receiving/orders/' + open.id, { lines: [{ lineId: line.id, accepted: 1, rejected: 0 }] });
    ok('lập phiếu nhận để hủy', got.status === 200, JSON.stringify(got.body));
    await buyer.goto(B + '/GoodsReceipts');
    await buyer.goto(B + '/GoodsReceipts?keyword=' + encodeURIComponent(got.body.number));
    await Promise.all([buyer.waitForNavigation(), buyer.locator('a[href*="/GoodsReceipts/Details/"]', { hasText: got.body.number }).first().click()]);
    await buyer.fill('#cancelReceipt input[name=reason]', 'E2E nhập sai');
    await Promise.all([buyer.waitForNavigation(), buyer.locator('#cancelReceipt button').click()]);
    ok('hủy phiếu nhận: phiếu còn lại, đánh dấu đã hủy', (await buyer.locator('#cancelledNote').count()) === 1, buyer.url());
    const after = (await call(token, 'GET', 'receiving/orders/' + open.id)).body.lines.find(l => l.id === line.id);
    ok('số đã nhận của đơn trở lại như trước', after.received === line.received, after.received + ' / ' + line.received);
    await buyer.goto(B + '/GoodsReceipts');
    ok('danh sách có mục phiếu đã hủy', (await buyer.locator('#cancelledReceipts').count()) === 1);
  }

  const list = (await call(token, 'GET', 'stocktakes')).body;
  const wh = list.warehouses.find(w => w.name === 'Kho E2E');
  ok('điện thoại: người mua được kiểm kê, thấy kho', list.canCount === true && !!wh, JSON.stringify(list.warehouses));
  const made = await call(token, 'POST', 'stocktakes', { warehouseId: wh.id, includeZero: true });
  ok('điện thoại: mở đợt kiểm kê', made.status === 200 && !!made.body.id, JSON.stringify(made.body));
  const detail = (await call(token, 'GET', 'stocktakes/' + made.body.id)).body;
  ok('điện thoại: đếm mù, không trả tồn hệ thống', detail.lines.length > 0 && !/systemQty/i.test(JSON.stringify(detail)));
  ok('điện thoại: mã lạ bị báo rõ', (await call(token, 'POST', `stocktakes/${made.body.id}/lines`, { code: 'KHONG-CO' })).status === 404);
  const sent = await call(token, 'POST', `stocktakes/${made.body.id}/count`, { counts: [{ lineId: detail.lines[0].id, counted: 9 }], submit: true });
  ok('điện thoại: gửi duyệt chênh lệch', sent.status === 200, JSON.stringify(sent.body));
  const two = [await login('director'), await login('director')];
  for (const d of two) { await d.goto(B + '/Stocktakes/Details/' + made.body.id); await d.fill('.sign-password', 'Abc@123'); }
  await Promise.all(two.map(d => Promise.all([d.waitForNavigation().catch(() => {}), d.locator('button[name=approve][value=true]').click()])));
  for (const d of two) await d.waitForLoadState('load');
  const wins = (await Promise.all(two.map(async d => (await d.locator('body').innerText()).includes('đã ghi các điều chỉnh') || (await d.locator('body').innerText()).includes('Đã duyệt KK')))).filter(Boolean).length;
  await buyer.goto(B + '/Stocktakes/Details/' + made.body.id);
  ok('hai Giám đốc duyệt cùng lúc: đợt được duyệt, chỉ một lượt thắng', (await buyer.locator('button[name=approve]').count()) === 0 && wins <= 1, 'wins=' + wins);
  console.log('STOCKTAKE_ID=' + made.body.id);
  await api.dispose();

  ok('không có lỗi JavaScript', errs.length === 0, errs.join(' | '));
  await br.close();
  console.log(res.every(Boolean) ? '\nops: TẤT CẢ ĐẠT' : '\nops: CÓ LỖI'); process.exit(res.every(Boolean) ? 0 : 1);
})();

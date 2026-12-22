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
    // kho nhận ghi trên đơn: phiếu nhận không chọn kho thì vào kho này
    await buyer.goto(B + '/PurchaseOrders/Details/' + open.id);
    await buyer.locator('#poWarehouse select').selectOption({ label: 'Kho E2E' });
    await Promise.all([buyer.waitForNavigation(), buyer.locator('#poWarehouse button').click()]);
    ok('đơn hàng: lưu được kho nhận', await buyer.locator('#poWarehouse select option:checked').innerText() === 'Kho E2E');
    ok('điện thoại: đơn trả về kho nhận đã ghi', (await call(token, 'GET', 'receiving/orders/' + open.id)).body.warehouseId > 0);
    const got = await call(token, 'POST', 'receiving/orders/' + open.id, { lines: [{ lineId: line.id, accepted: 1, rejected: 0 }] });
    ok('lập phiếu nhận để hủy', got.status === 200, JSON.stringify(got.body));
    await buyer.goto(B + '/GoodsReceipts');
    await buyer.goto(B + '/GoodsReceipts?keyword=' + encodeURIComponent(got.body.number));
    await Promise.all([buyer.waitForNavigation(), buyer.locator('a[href*="/GoodsReceipts/Details/"]', { hasText: got.body.number }).first().click()]);
    await buyer.fill('#cancelReceipt input[name=reason]', 'E2E nhập sai');
    await Promise.all([buyer.waitForNavigation(), buyer.locator('#cancelReceipt button').click()]);
    ok('hủy phiếu nhận: phiếu còn lại, đánh dấu đã hủy', (await buyer.locator('#cancelledNote').count()) === 1, buyer.url());
    ok('phiếu nhận không chọn kho đã vào kho nhận của đơn', (await buyer.locator('body').innerText()).includes('Kho E2E'));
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
  // ----- chuyển kho trên điện thoại -----
  const other = list.warehouses.find(w => w.id !== wh.id);
  const code = detail.lines[0].itemCode;
  const found = await call(token, 'GET', `stock/item?code=${encodeURIComponent(code)}&warehouseId=${wh.id}`);
  ok('điện thoại: tra mã hàng kèm tồn của kho đi', found.status === 200 && found.body.onHand === 9, JSON.stringify(found.body));
  ok('điện thoại: chuyển vượt tồn bị từ chối', (await call(token, 'POST', 'transfers', { fromWarehouseId: wh.id, toWarehouseId: other.id, lines: [{ itemId: found.body.id, quantity: 50 }] })).status === 400);
  // gửi kèm mã định danh như ứng dụng khi gửi lại sau mất mạng: lần hai trả đúng kết quả lần một, không lập phiếu thứ hai
  const key = 'e2e-' + Date.now().toString(36) + process.pid;
  const req1 = await api.fetch('/api/mobile/transfers', { method: 'POST', maxRedirects: 0, headers: { Authorization: 'Bearer ' + token, 'Idempotency-Key': key },
    data: { fromWarehouseId: wh.id, toWarehouseId: other.id, note: 'E2E chuyển', lines: [{ itemId: found.body.id, quantity: 2 }] } });
  const moved = { status: req1.status(), body: await req1.json() };
  ok('điện thoại: lập phiếu chuyển kho', moved.status === 200 && /CK/.test(moved.body.number), JSON.stringify(moved.body));
  const again = await api.fetch('/api/mobile/transfers', { method: 'POST', headers: { Authorization: 'Bearer ' + token, 'Idempotency-Key': key },
    data: { fromWarehouseId: wh.id, toWarehouseId: other.id, note: 'E2E chuyển', lines: [{ itemId: found.body.id, quantity: 2 }] } });
  ok('điện thoại: gửi lại cùng mã không lập phiếu thứ hai', again.status() === 200 && (await again.json()).number === moved.body.number && again.headers()['idempotent-replay'] === 'true');
  ok('điện thoại: tồn kho đi giảm đúng một lần', (await call(token, 'GET', `stock/item?code=${encodeURIComponent(code)}&warehouseId=${wh.id}`)).body.onHand === 7);

  // ----- yêu cầu cấp phát: nhân viên → trưởng phòng → mua hàng xuất kho -----
  const staff = await login('requester');
  await staff.goto(B + '/StockRequests/Create');
  const rows = staff.locator('#requestForm tbody tr');
  let picked = -1;
  for (let i = 0; i < await rows.count(); i++) {
    const have = parseFloat(((await rows.nth(i).locator('td').nth(3).innerText()) || '0').replace(/\./g, '').replace(',', '.'));
    if (have >= 1) { picked = i; break; }
  }
  ok('nhân viên mở được phiếu cấp phát, thấy tồn', picked >= 0);
  await staff.fill('#Purpose', 'E2E cấp phát');
  await rows.nth(picked).locator('input[name$=".Quantity"]').fill('1');
  await Promise.all([staff.waitForNavigation(), staff.locator('#requestForm button.btn-primary').click()]);
  const reqUrl = staff.url();
  ok('lập phiếu cấp phát: chờ trưởng bộ phận', /StockRequests\/Details\/\d+/.test(reqUrl) && (await staff.locator('#requestStatus').innerText()).includes('trưởng bộ phận'), reqUrl);
  const other2 = await login('approver2'); await other2.goto(reqUrl);
  ok('trưởng phòng khác không xem / duyệt được', (await other2.locator('#decideForm').count()) === 0);
  const head = await login('approver'); await head.goto(reqUrl);
  if (await head.locator('.sign-password').count()) await head.fill('#decideForm .sign-password', 'Abc@123');
  await Promise.all([head.waitForNavigation(), head.locator('#decideForm button[name=approve][value=true]').click()]);
  ok('trưởng phòng duyệt', (await head.locator('#requestStatus').innerText()).includes('chờ xuất kho'), await head.locator('#requestStatus').innerText());
  await buyer.goto(reqUrl);
  await Promise.all([buyer.waitForNavigation(), buyer.locator('#issueForm button.btn-primary').click()]);
  ok('mua hàng xuất kho theo phiếu', (await buyer.locator('#requestStatus').innerText()).includes('Đã xuất kho'), await buyer.locator('#requestStatus').innerText());
  await buyer.goto(B + '/Inventory/Expiry');
  ok('trang hàng sắp hết hạn mở được', (await buyer.locator('#expiryLots').count()) === 1);
  // ----- điểm đặt theo kho, lô xuất, cấp phát trên điện thoại -----
  await buyer.goto(B + '/Inventory/Item/' + found.body.id);
  const lvRow = buyer.locator('#levelsForm tbody tr', { hasText: 'Kho E2E' });
  await lvRow.locator('input[name$=".ReorderPoint"]').fill('50'); await lvRow.locator('input[name$=".TargetQty"]').fill('100000');
  await Promise.all([buyer.waitForNavigation(), buyer.locator('#levelsForm button.btn-primary').click()]);
  await buyer.goto(B + '/Inventory/Shortages');
  const sh = buyer.locator('#shortages tbody tr', { hasText: 'Kho E2E' });
  ok('kho thiếu hàng: hiện kho dưới điểm đặt riêng, có phần cần mua', (await sh.count()) === 1 && (await sh.locator('input[name=ids]').count()) === 1, await buyer.locator('#shortages').innerText());

  const staffT = (await call(null, 'POST', 'auth/login', { username: 'requester', password: 'Abc@123', device: 'e2e-ops' })).body.token;
  const headT = (await call(null, 'POST', 'auth/login', { username: 'approver', password: 'Abc@123', device: 'e2e-ops' })).body.token;
  const its = (await call(staffT, 'GET', 'stock-requests/items?warehouseId=' + wh.id)).body;
  ok('điện thoại: nhân viên tra được hàng và tồn kho', its.some(i => i.id === found.body.id && i.onHand === 7), JSON.stringify(its).slice(0, 200));
  ok('điện thoại: phiếu rỗng bị từ chối', (await call(staffT, 'POST', 'stock-requests', { warehouseId: wh.id, lines: [] })).status === 400);
  const rq = await call(staffT, 'POST', 'stock-requests', { warehouseId: wh.id, purpose: 'E2E cấp phát', lines: [{ itemId: found.body.id, quantity: 3 }] });
  ok('điện thoại: lập phiếu cấp phát', rq.status === 200 && !!rq.body.id, JSON.stringify(rq.body));
  ok('điện thoại: người lập không tự duyệt được', (await call(staffT, 'GET', 'documents/stock-request/' + rq.body.id)).body.canDecide === false
    && (await call(staffT, 'POST', `documents/stock-request/${rq.body.id}/decision`, { approve: true, password: 'Abc@123' })).status !== 200);
  ok('điện thoại: trưởng phòng thấy phiếu ở Chờ duyệt', (await call(headT, 'GET', 'approvals')).body.items.some(i => i.type === 'stock-request' && i.id === rq.body.id));
  await head.goto(B + '/Approvals');
  ok('web: Chờ tôi duyệt có phiếu cấp phát', (await head.locator(`#stockRequestApprovals a[href$="/StockRequests/Details/${rq.body.id}"]`).count()) === 1);
  ok('điện thoại: ký sai mật khẩu không duyệt được', (await call(headT, 'POST', `documents/stock-request/${rq.body.id}/decision`, { approve: true, password: 'sai' })).status === 400);
  const dec = await call(headT, 'POST', `documents/stock-request/${rq.body.id}/decision`, { approve: true, password: 'Abc@123' });
  ok('điện thoại: trưởng phòng duyệt', dec.status === 200, JSON.stringify(dec.body));
  ok('điện thoại: phiếu chuyển sang chờ xuất kho', (await call(staffT, 'GET', 'stock-requests')).body.items.find(i => i.id === rq.body.id).status.includes('chờ xuất kho'));
  // xuất kho theo phiếu trên điện thoại
  const rq2 = (await call(staffT, 'POST', 'stock-requests', { warehouseId: wh.id, purpose: 'E2E cấp phát', lines: [{ itemId: found.body.id, quantity: 1 }] })).body;
  await call(headT, 'POST', `documents/stock-request/${rq2.id}/decision`, { approve: true, password: 'Abc@123' });
  ok('điện thoại: phiếu đã duyệt hiện ở Xuất kho theo phiếu', (await call(token, 'GET', 'stock-requests/to-issue')).body.some(r => r.id === rq2.id));
  ok('điện thoại: nhân viên không xuất kho được', (await call(staffT, 'GET', `stock-requests/${rq2.id}/issue`)).status === 403);
  const form = (await call(token, 'GET', `stock-requests/${rq2.id}/issue`)).body;
  const iss = await call(token, 'POST', `stock-requests/${rq2.id}/issue`, { lines: [{ lineId: form.lines[0].id, quantity: 1, lot: form.auto }] });
  ok('điện thoại: xuất kho theo phiếu', iss.status === 200 && (await call(staffT, 'GET', 'stock-requests')).body.items.find(i => i.id === rq2.id).status.includes('Đã xuất'), JSON.stringify(iss.body));
  ok('điện thoại: hủy phải có lý do, rồi hủy được', (await call(staffT, 'POST', `stock-requests/${rq.body.id}/cancel`, {})).status === 400 && (await call(staffT, 'POST', `stock-requests/${rq.body.id}/cancel`, { reason: 'E2E' })).status === 200);

  // ----- báo cáo tự dựng: nguồn dữ liệu tồn kho chạy được trên SQL Server
  for (const ds of ['stock_movements', 'inventory_closes']) {
    await buyer.goto(B + '/ReportBuilder/Designer?dataset=' + ds);
    await Promise.all([buyer.waitForNavigation(), buyer.locator('button[formaction*="/Run"]').click()]);
    ok('báo cáo tự dựng chạy được nguồn ' + ds, (await buyer.locator('.alert-danger').count()) === 0 && (await buyer.locator('table').count()) > 0, await buyer.locator('.alert-danger').allInnerTexts().then(x => x.join(' ')));
  }

  // ----- khóa sổ kho: chốt giá trị, chặn chứng từ vào kỳ đã khóa, mở lại
  const acc = await login('ketoan.tt');
  await acc.goto(B + '/Inventory/Periods');
  await acc.fill('#note', 'E2E');
  await Promise.all([acc.waitForNavigation(), acc.locator('#closeForm button').click()]);
  ok('kế toán khóa sổ tháng trước, có bảng tồn đã chốt', /Inventory\/Period\/\d+/.test(acc.url()) && (await acc.locator('#closeLines tbody tr').count()) > 0, acc.url());
  const monthEnd = new Date(new Date().getFullYear(), new Date().getMonth(), 0); const backDate = `${monthEnd.getFullYear()}-${String(monthEnd.getMonth() + 1).padStart(2, '0')}-${String(monthEnd.getDate()).padStart(2, '0')}`;
  await buyer.goto(B + '/Inventory/Item/' + found.body.id);
  await buyer.locator('form[action*="/Inventory/Move"] input[name=quantity]').fill('1');
  await buyer.locator('form[action*="/Inventory/Move"] input[name=date]').fill(backDate);
  await buyer.locator('form[action*="/Inventory/Move"] input[name=note]').fill('E2E khóa sổ');
  await Promise.all([buyer.waitForNavigation(), buyer.locator('form[action*="/Inventory/Move"] button').click()]);
  ok('xuất kho có ngày trong kỳ đã khóa bị chặn', (await buyer.locator('body').innerText()).includes('khóa sổ'));
  const dirP = await login('director'); await dirP.goto(B + '/Inventory/Periods');
  await dirP.fill('#closes input[name=reason]', 'E2E mở lại');
  await Promise.all([dirP.waitForNavigation(), dirP.locator('#closes form button').click()]);
  await acc.goto(B + '/Accounting');
  ok('xuất bút toán có mục xuất kho / kiểm kê', (await acc.locator('#stockMoves').count()) === 1);
  ok('Giám đốc mở lại kỳ', (await dirP.locator('#lockState').innerText()).includes('chưa khóa sổ') || (await dirP.locator('#closes .badge.bg-secondary').count()) > 0);

  // ----- báo cáo định kỳ theo ngôn ngữ; cổng NCC theo ngôn ngữ của NCC
  await buyer.goto(B + '/ReportSubscriptions/Create?key=consumption');
  ok('đăng ký báo cáo có chọn ngôn ngữ thư', (await buyer.locator('select[name=Language] option[value=en]').count()) === 1);
  await buyer.goto(B + '/Vendors/Edit/4'); await buyer.selectOption('#MailLanguage', 'en');
  await Promise.all([buyer.waitForNavigation(), buyer.locator('form button.btn-primary').first().click()]);
  const portal = await (await br.newContext()).newPage();
  await portal.goto(B + '/PortalAccount/Login'); await portal.fill('[name=Email]', 'ncc4@ncc-mau.vn'); await portal.fill('[name=Password]', 'Abc@123');
  await Promise.all([portal.waitForURL(x => !x.pathname.includes('Login')), portal.press('[name=Password]', 'Enter')]);
  ok('NCC đặt tiếng Anh: cổng hiển thị tiếng Anh', ((await portal.context().cookies()).find(c => c.name === 'eproc.lang') || {}).value === 'en', JSON.stringify(await portal.context().cookies()));
  await buyer.goto(B + '/Vendors/Edit/4'); await buyer.selectOption('#MailLanguage', '');
  await Promise.all([buyer.waitForNavigation(), buyer.locator('form button.btn-primary').first().click()]);

  // ----- giá trị tồn kho và báo cáo tiêu hao theo phòng ban -----
  await buyer.goto(B + '/Inventory');
  ok('trang tồn kho có giá trị tồn bình quân', (await buyer.locator('#stockValue').count()) === 1 && /đ/.test(await buyer.locator('#stockValue').innerText()));
  await buyer.goto(B + '/Reports/Show/consumption');
  const repText = await buyer.locator('body').innerText();
  ok('báo cáo xuất kho & tiêu hao theo phòng ban mở được, có phòng ban vừa cấp phát', repText.includes('Tiêu hao theo phòng ban') && repText.includes('Phòng CNTT'), repText.slice(0, 200));

  // ----- tồn kho ABC / chậm luân chuyển, ô kho trên bảng điều khiển, hóa đơn XML trên cổng -----
  await buyer.goto(B + '/Reports/Show/inventory-health');
  const ih = await buyer.locator('body').innerText();
  ok('báo cáo tồn kho ABC / chậm luân chuyển mở được', ih.includes('Phân loại ABC theo giá trị tiêu hao') && ih.includes('Vòng quay tồn kho'), ih.slice(0, 200));
  await buyer.goto(B + '/?edit=true');
  ok('bảng điều khiển cho thêm ô tồn kho', (await buyer.content()).includes('kpi-stock-value') && (await buyer.content()).includes('kpi-lot-expiry'));
  const req = await login('requester'); await req.goto(B + '/?edit=true');
  ok('người đề nghị không thấy ô tồn kho', !(await req.content()).includes('kpi-stock-value'));
  const mob = await buyer.request.get(B + '/Reports/Export/inventory-health');
  ok('báo cáo tồn kho ABC xuất được Excel', mob.status() === 200, String(mob.status()));
  let hinted = null;
  await portal.goto(B + '/PortalOrders');
  for (const href of (await portal.locator('a[href*="/PortalOrders/Details/"]').evaluateAll(a => a.map(x => x.getAttribute('href')))).slice(0, 15)) {
    await portal.goto(B + href); if (await portal.locator('#xmlHint').count()) { hinted = (await portal.locator('input[name=InvoiceNo]').getAttribute('required')) === null; break; }
  }
  if (hinted === null) console.log('  (cổng NCC: không có đơn nào đang chờ hóa đơn – bỏ qua bước kiểm ô số hóa đơn)');
  else ok('cổng NCC: gửi hóa đơn kèm XML không bắt buộc số hóa đơn', hinted);

  // ----- cổng NCC gửi tệp XML thật (không chữ ký): để trống số hóa đơn, hệ thống tự điền và ghép dòng -----
  if (hinted !== null) {
    await buyer.goto(B + '/Vendors/Edit/4'); const tax = await buyer.locator('#TaxCode').inputValue();
    const row = portal.locator('table').first().locator('tbody tr').first();
    const cells = await row.locator('td').allInnerTexts();
    const name = cells[1].trim(); const price = cells[5].replace(/\D/g, '');
    const no = 'E2EX' + String(Date.now()).slice(-8); const today = new Date().toISOString().slice(0, 10);
    const xml = `<HDon><DLHDon Id="data"><TTChung><KHHDon>C26EEE</KHHDon><SHDon>${no}</SHDon><NLap>${today}</NLap><DVTTe>VND</DVTTe></TTChung><NDHDon><NBan><Ten>NCC</Ten><MST>${tax}</MST></NBan>` +
      `<DSHHDVu><HHDVu><TChat>1</TChat><THHDVu>${name.replace(/&/g, '&amp;').replace(/</g, '&lt;')}</THHDVu><SLuong>1</SLuong><DGia>${price}</DGia><ThTien>${price}</ThTien></HHDVu></DSHHDVu>` +
      `<TToan><TgTCThue>${price}</TgTCThue><TgTThue>0</TgTThue><TgTTTBSo>${price}</TgTTTBSo></TToan></NDHDon></DLHDon></HDon>`;
    const form = portal.locator('form[action*="SubmitInvoice"]').filter({ has: portal.locator('#xmlHint') });
    await form.locator('input[name=file]').setInputFiles({ name: 'hd.xml', mimeType: 'application/xml', buffer: Buffer.from(xml) });
    await Promise.all([portal.waitForNavigation(), form.locator('button').first().click()]);
    const after = await portal.locator('body').innerText();
    ok('cổng NCC: gửi tệp XML không ghi số – hóa đơn tạo với số đọc từ tệp', after.includes(no), after.slice(0, 300));
  }

  // ----- chi phí mua hàng phân bổ vào phiếu nhận, rồi hủy -----
  await buyer.goto(B + '/GoodsReceipts');
  const grHref = await buyer.locator('a[href*="/GoodsReceipts/Details/"]').first().getAttribute('href');
  await buyer.goto(B + grHref);
  if (await buyer.locator('#addLandedCost').count()) {
    await buyer.click('#addLandedCost');
    await buyer.fill('#ProviderName', 'E2E vận tải'); await buyer.fill('#Amount', '120000'); await buyer.fill('#VatAmount', '9600'); await buyer.fill('#Note', 'E2E');
    await Promise.all([buyer.waitForNavigation(), buyer.locator('#landedCostForm button.btn-primary').click()]);
    ok('ghi nhận chi phí mua hàng và phân bổ vào các dòng', /LandedCosts\/Details\/\d+/.test(buyer.url()) && (await buyer.locator('#allocationTable tbody tr').count()) > 0, buyer.url());
    await buyer.fill('#cancelLandedCost input[name=reason]', 'E2E');
    await Promise.all([buyer.waitForNavigation(), buyer.locator('#cancelLandedCost button').click()]);
    ok('hủy chi phí mua hàng', (await buyer.locator('#landedCostCancelled').count()) === 1);
  } else ok('phiếu nhận có nút chi phí mua hàng', false, grHref);

  // ----- sổ tài sản: ghi tăng tay, bàn giao -----
  await buyer.goto(B + '/FixedAssets/Create');
  await buyer.fill('#Name', 'E2E tài sản'); await buyer.fill('#Cost', '5000000'); await buyer.fill('#Department', 'Phòng CNTT');
  await Promise.all([buyer.waitForNavigation(), buyer.locator('#assetForm button.btn-primary').click()]);
  ok('ghi tăng tài sản', /FixedAssets\/Details\/\d+/.test(buyer.url()) && (await buyer.locator('#assetCode').innerText()).length > 0, buyer.url());
  const holder = await buyer.locator('#handoverForm select[name=holderId] option').nth(1).getAttribute('value');
  await buyer.selectOption('#handoverForm select[name=holderId]', holder);
  await Promise.all([buyer.waitForNavigation(), buyer.locator('#handoverForm button').click()]);
  ok('bàn giao tài sản cho người dùng', (await buyer.locator('#assetEvents tbody tr').count()) === 2 && (await buyer.locator('#assetHolder').innerText()).trim().length > 0);
  await buyer.goto(B + '/Reports/Show/fixed-assets');
  ok('báo cáo tài sản & khấu hao mở được', (await buyer.locator('body').innerText()).includes('Khấu hao theo phòng ban'));
  await buyer.goto(B + '/Reports/Show/inventory-health');
  ok('báo cáo tồn kho có chọn kho', (await buyer.locator('#healthWarehouse').count()) === 1 && (await buyer.locator('#includeOutflows').count()) === 1);

  // ----- kiểm tra trước khi mua: gợi ý trên form đề nghị, phân quyền, báo cáo chi tiêu lẻ -----
  await buyer.goto(B + '/PurchaseRequests/Create');
  const sel = buyer.locator('select.item-select').first();
  const itemVal = await sel.locator('option').nth(1).getAttribute('value');
  const hintJson = await (await buyer.request.get(B + '/PurchaseRequests/ItemHint?itemId=' + itemVal)).json();
  await sel.selectOption(itemVal);
  const expectBox = (hintJson.messages || []).length > 0 || !!hintJson.price;
  if (expectBox) await buyer.waitForSelector('.item-hint', { timeout: 5000 }).catch(() => null);
  ok('form đề nghị hiện gợi ý khi chọn hàng (nếu có dữ liệu)', !expectBox || (await buyer.locator('.item-hint').count()) === 1, JSON.stringify(hintJson));
  const reqP = await login('requester');
  const reqHint = await reqP.request.get(B + '/PurchaseRequests/ItemHint?itemId=' + itemVal);
  ok('người đề nghị không thấy giá mua / NCC trong gợi ý', reqHint.status() === 200 && (await reqHint.json()).price === null);
  const reqPo = await reqP.request.get(B + '/PurchaseOrders/ItemHint?itemId=' + itemVal + '&price=1', { maxRedirects: 0 });
  ok('người đề nghị không gọi được gợi ý giá đơn hàng', reqPo.status() !== 200, String(reqPo.status()));
  // thiết lập: bắt buộc lý do → form đề nghị có ô lý do; khôi phục mặc định sau khi kiểm
  const adm = await login('admin');
  await adm.goto(B + '/Settings/PurchaseChecks');
  await adm.selectOption('#prPolicy', 'RequireReason');
  await Promise.all([adm.waitForNavigation(), adm.locator('#purchaseChecksForm button.btn-primary').click()]);
  await buyer.goto(B + '/PurchaseRequests/Create');
  ok('thiết lập bắt buộc lý do: form đề nghị có ô lý do', (await buyer.locator('#checkReason').count()) === 1);
  await adm.goto(B + '/Settings/PurchaseChecks');
  await Promise.all([adm.waitForNavigation(), adm.locator('#purchaseChecksForm button[name=reset]').click()]);
  await buyer.goto(B + '/PurchaseRequests/Create');
  ok('khôi phục mặc định: chỉ cảnh báo, không có ô lý do', (await buyer.locator('#checkReason').count()) === 0);
  await adm.goto(B + '/Settings/PurchaseChecks');
  ok('thiết lập có ngưỡng giá bất thường khi chào giá', (await adm.locator('input[name=AbnormalLowPercent]').count()) === 1);
  ok('thiết lập có rủi ro / xếp loại NCC khi chọn kết quả', (await adm.locator('input[name=ConcernGrades]').count()) === 1);
  await buyer.goto(B + '/Items/Create');
  ok('form mặt hàng có ô quy đổi đơn vị tính', (await buyer.locator('#unitConversions').count()) === 1);
  // phân công & tải việc, chu kỳ mua sắm
  await buyer.goto(B + '/BuyerDesk');
  ok('trang phân công & tải việc mở được', (await buyer.locator('#buyerLoads tbody tr').count()) > 0 && (await buyer.locator('#categoryBuyers').count()) === 1);
  await buyer.goto(B + '/PurchaseRequests?scope=assigned');
  ok('danh sách đề nghị có thẻ Tôi phụ trách', (await buyer.locator('#tabAssigned.active').count()) === 1);
  await buyer.goto(B + '/Reports/Show/cycle-time');
  ok('báo cáo thời gian chu kỳ mua sắm mở được', (await buyer.locator('body').innerText()).includes('Thời gian từng khâu'));
  await buyer.goto(B + '/Reports/Show/tail-spend');
  const ts = await buyer.locator('body').innerText();
  ok('báo cáo chi tiêu lẻ mở được', ts.includes('Nhóm hàng nên gom') && ts.includes('Nhà cung cấp chi tiêu lẻ'), ts.slice(0, 200));
  console.log('STOCKTAKE_ID=' + made.body.id);
  await api.dispose();

  ok('không có lỗi JavaScript', errs.length === 0, errs.join(' | '));
  await br.close();
  console.log(res.every(Boolean) ? '\nops: TẤT CẢ ĐẠT' : '\nops: CÓ LỖI'); process.exit(res.every(Boolean) ? 0 : 1);
})();

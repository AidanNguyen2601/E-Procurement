// Nhận hàng bằng quét mã: API điện thoại (đơn chờ nhận, tra mã QR / mã vạch, lập phiếu nhận) + mã vạch ở danh mục hàng + mã QR in trên đơn.
// Dữ liệu thử do seed-receiving.sql tạo (run.sh nạp trước khi chạy); cleanup.sql dọn.
const { request, chromium } = require('playwright'); const B = process.env.EPROC_URL || 'http://host.docker.internal:8110';
const res = []; const ok = (n, c, d) => { res.push(c); console.log((c ? '  OK    ' : '  FAIL  ') + n + (c ? '' : '  → ' + d)); };
(async () => {
  const api = await request.newContext({ baseURL: B });
  const call = async (token, method, path, data, lang) => {
    const headers = token ? { Authorization: 'Bearer ' + token } : {}; if (lang) headers['Accept-Language'] = lang;
    const r = await api.fetch('/api/mobile/' + path, { method, data, maxRedirects: 0, headers });
    let body = null; try { body = await r.json(); } catch { /* không phải JSON */ }
    return { status: r.status(), body };
  };
  const login = async u => { for (let i = 0; i < 4; i++) { const r = await call(null, 'POST', 'auth/login', { username: u, password: 'Abc@123', device: 'e2e' }); if (r.status !== 429) return r; await new Promise(x => setTimeout(x, 20000)); } };
  const buyer = (await login('buyer')).body.token, dir = (await login('director')).body.token;

  ok('/me cho biết người mua hàng được nhận hàng', (await call(buyer, 'GET', 'me')).body.canReceive === true);
  ok('/me cho biết giám đốc không lập phiếu nhận', (await call(dir, 'GET', 'me')).body.canReceive === false);
  const noList = await call(dir, 'GET', 'receiving/orders');
  ok('giám đốc: danh sách rỗng, canReceive=false', noList.status === 200 && noList.body.canReceive === false && noList.body.items.length === 0);
  ok('giám đốc không xem / lập được phiếu nhận', (await call(dir, 'GET', 'receiving/orders/1')).status === 403 && (await call(dir, 'POST', 'receiving/orders/1', { lines: [] })).status === 403 && (await call(dir, 'GET', 'receiving/lookup?code=x')).status === 403);
  ok('không có phiên thì bị từ chối', (await call(null, 'GET', 'receiving/orders')).status === 401);

  const list = await call(buyer, 'GET', 'receiving/orders');
  const rc1 = list.body.items.find(o => o.number === 'E2E-PO-RC1'), rc2 = list.body.items.find(o => o.number === 'E2E-PO-RC2');
  ok('đơn chờ nhận có cả hai đơn thử, đơn quá hạn giao được đánh dấu trễ', !!rc1 && !!rc2 && rc1.late === true && rc2.late === false && rc1.open === 3, JSON.stringify(list.body.items.slice(0, 3)));
  ok('đơn đã nhận đủ / nháp không có trong danh sách', list.body.items.every(o => !['Đã nhận đủ', 'Nháp'].includes(o.status)));
  const byQr = await call(buyer, 'GET', 'receiving/orders?q=' + encodeURIComponent('EPROC:PO:E2E-PO-RC1'));
  ok('tìm bằng nội dung mã QR của đơn', byQr.body.items.length === 1 && byQr.body.items[0].number === 'E2E-PO-RC1', JSON.stringify(byQr.body.items.map(o => o.number)));

  const d = await call(buyer, 'GET', `receiving/orders/${rc1.id}`);
  const L = n => d.body.lines.find(l => l.description.includes(n));
  ok('chi tiết đơn: dòng hàng kèm mã vạch, số còn lại', d.status === 200 && d.body.lines.length === 3 && L('Giấy').barcode === 'E2E8934000001' && L('Giấy').remaining === 5 && L('Bút').itemCode === 'E2E-RC-2', JSON.stringify(d.body).slice(0, 300));
  ok('dòng dịch vụ không gắn hàng thì không có mã vạch', L('Dịch vụ').barcode === null && L('Dịch vụ').itemId === null);

  // tra mã
  const q = (code, extra = '') => call(buyer, 'GET', `receiving/lookup?code=${encodeURIComponent(code)}${extra}`);
  let r = await q('EPROC:PO:E2E-PO-RC1');
  ok('mã QR của đơn → mở đúng đơn', r.status === 200 && r.body.kind === 'order' && r.body.orderId === rc1.id, JSON.stringify(r));
  r = await q('E2E-PO-RC2');
  ok('gõ tay số đơn cũng nhận ra', r.body.kind === 'order' && r.body.orderId === rc2.id);
  r = await q('E2E8934000001');
  ok('mã vạch hàng → mặt hàng kèm các dòng còn phải nhận ở mọi đơn đang chờ', r.body.kind === 'item' && r.body.code === 'E2E-RC-1' && r.body.lines.length === 2, JSON.stringify(r));
  r = await q('E2E8934000001', '&orderId=' + rc1.id);
  ok('giới hạn trong một đơn', r.body.lines.length === 1 && r.body.lines[0].orderId === rc1.id && r.body.lines[0].remaining === 5);
  r = await q('  e2e-rc-2 ');
  ok('mã hàng (không phải mã vạch) gõ tay, không phân biệt hoa thường, bỏ khoảng trắng', r.body.kind === 'item' && r.body.name.includes('Bút bi'), JSON.stringify(r));
  r = await q('khong-co-ma-nay');
  ok('mã lạ → 404 "không nhận ra"', r.status === 404 && /nhận ra/.test(r.body.error), JSON.stringify(r));
  r = await q('EPROC:PO:KHONG-CO-DON');
  ok('mã QR của đơn không tồn tại → 404', r.status === 404);
  r = await q('   ');
  ok('mã rỗng → 400', r.status === 400);
  r = await call(buyer, 'GET', 'receiving/lookup?code=' + encodeURIComponent('khong-co-ma-nay'), null, 'en');
  ok('tiếng Anh: thông báo dịch theo Accept-Language', r.status === 404 && /not recognised/.test(r.body.error), JSON.stringify(r));

  // lập phiếu nhận
  const post = (lines, extra = {}) => call(buyer, 'POST', `receiving/orders/${rc1.id}`, { deliveryNoteNo: 'E2E-PGH-1', note: 'E2E nhận hàng', lines, ...extra });
  r = await post([{ lineId: L('Giấy').id, accepted: 6, rejected: 0 }]);
  ok('nhận quá số còn lại bị từ chối, không ghi gì', r.status === 400 && /vượt/.test(r.body.error), JSON.stringify(r));
  r = await post([]);
  ok('không có dòng nào thì báo lỗi', r.status === 400, JSON.stringify(r));
  r = await post([{ lineId: 999999999, accepted: 1, rejected: 0 }]);
  ok('dòng không thuộc đơn bị bỏ qua (không nhận nhầm)', r.status === 400, JSON.stringify(r));
  r = await post([{ lineId: L('Giấy').id, accepted: 2, rejected: 1, lotNo: 'E2E-LOT-1', note: 'E2E một hộp rách' }, { lineId: L('Bút').id, accepted: 3, rejected: 0 }]);
  ok('lập phiếu nhận một phần', r.status === 200 && /^GRN-/.test(r.body.number) && r.body.complete === false && /một phần/.test(r.body.status), JSON.stringify(r));
  const after = (await call(buyer, 'GET', `receiving/orders/${rc1.id}`)).body;
  const A = n => after.lines.find(l => l.description.includes(n));
  ok('số đã nhận / còn lại cập nhật (không đạt không tính vào số nhận)', A('Giấy').received === 2 && A('Giấy').remaining === 3 && A('Bút').remaining === 0, JSON.stringify(after.lines.map(l => [l.received, l.remaining])));
  r = await post([{ lineId: L('Bút').id, accepted: 1, rejected: 0 }]);
  ok('dòng đã nhận đủ không nhận thêm được', r.status === 400, JSON.stringify(r));
  r = await post([{ lineId: L('Giấy').id, accepted: 3, rejected: 0 }, { lineId: L('Dịch vụ').id, accepted: 1, rejected: 0 }]);
  ok('nhận nốt: đơn chuyển "đã nhận đủ"', r.status === 200 && r.body.complete === true && /đủ/.test(r.body.status), JSON.stringify(r));
  ok('đơn đã nhận đủ không còn nhận được nữa', (await call(buyer, 'GET', `receiving/orders/${rc1.id}`)).status === 409 && (await post([{ lineId: L('Giấy').id, accepted: 1, rejected: 0 }])).status === 409);
  ok('đơn đã nhận đủ biến khỏi danh sách', !(await call(buyer, 'GET', 'receiving/orders')).body.items.some(o => o.number === 'E2E-PO-RC1'));
  r = await q('E2E-PO-RC1');
  ok('tra số đơn đã nhận đủ → báo "không còn chờ nhận hàng"', r.status === 409 || r.body.kind !== 'order', JSON.stringify(r));
  r = await q('EPROC:PO:E2E-PO-RC1');
  ok('mã QR của đơn đã nhận đủ → nói rõ lý do', r.status === 409 && /không còn/.test(r.body.error), JSON.stringify(r));

  // web: mã vạch ở danh mục hàng + mã QR in trên đơn
  const br = await chromium.launch(); const p = await (await br.newContext({ viewport: { width: 1366, height: 800 } })).newPage();
  const errs = []; p.on('pageerror', e => errs.push(String(e)));
  await p.goto(B + '/Account/Login'); await p.fill('[name=Username]', 'admin'); await p.fill('[name=Password]', 'Abc@123');
  await Promise.all([p.waitForURL(x => !x.pathname.includes('Login')), p.press('[name=Password]', 'Enter')]);
  await p.goto(B + '/Items/Create');
  ok('form hàng hóa có ô Mã vạch', (await p.locator('input[name=Barcode]').count()) === 1);
  await p.fill('input[name=Code]', 'E2E-BC-1'); await p.fill('input[name=Name]', 'E2E hàng trùng mã vạch');
  await p.selectOption('select[name=CategoryId]', { index: 1 }); await p.selectOption('select[name=Unit]', { index: 1 });
  await p.fill('input[name=Barcode]', 'E2E8934000001');
  await Promise.all([p.waitForNavigation(), p.locator('form[action*="Save"] button.btn-primary').first().click()]);
  ok('trùng mã vạch với hàng khác bị từ chối kèm lý do', (await p.content()).includes('đã gán cho mặt hàng khác'), p.url());
  await p.fill('input[name=Barcode]', 'E2E8934000099');
  await Promise.all([p.waitForNavigation(), p.locator('form[action*="Save"] button.btn-primary').first().click()]);
  ok('mã vạch mới lưu được và hiện ở danh sách', p.url().includes('/Items') && (await p.content()).includes('E2E8934000099'), p.url());
  await p.goto(B + `/PurchaseOrders/Print/${rc2.id}`);
  ok('đơn in ra có mã QR của chính đơn đó', (await p.locator('.po-qr svg').count()) === 1 && (await p.content()).includes('Quét khi nhận hàng'));
  ok('không có lỗi JavaScript', errs.length === 0, errs.join(' | '));
  await br.close();
  console.log(res.every(Boolean) ? '\nmobile-receiving: TẤT CẢ ĐẠT' : '\nmobile-receiving: CÓ LỖI');
  process.exit(res.every(Boolean) ? 0 : 1);
})();

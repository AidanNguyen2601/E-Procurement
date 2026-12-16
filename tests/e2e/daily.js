// Luồng hằng ngày: đính kèm tệp vào đề nghị, sao chép, lặp định kỳ; điều chỉnh đơn đã gửi NCC (duyệt web + điện thoại, NCC xác nhận lại); đóng đơn giao thiếu.
// Dữ liệu thử do seed-daily.sql tạo (run.sh nạp trước khi chạy); cleanup.sql dọn.
const autoConfirm = require('./auto-confirm');
const { chromium, request } = require('playwright'); const B = process.env.EPROC_URL || 'http://host.docker.internal:8110'; const PASS = 'Abc@123';
const res = []; const ok = (n, c, d) => { res.push(!!c); console.log((c ? '  OK    ' : '  FAIL  ') + n + (c ? '' : '  → ' + d)); };
const day = n => new Date(Date.now() + n * 864e5).toISOString().slice(0, 10);
(async () => {
  const br = await chromium.launch(); const errs = [];
  async function login(u, portal) {
    const ctx = await br.newContext({ viewport: { width: 1366, height: 900 } }); const p = await ctx.newPage(); p.on('pageerror', e => errs.push(String(e)));
    await p.goto(B + (portal ? '/PortalAccount/Login' : '/Account/Login')); await p.fill(portal ? '[name=Email]' : '[name=Username]', u); await p.fill('[name=Password]', PASS);
    await Promise.all([p.waitForURL(x => !x.pathname.includes('Login')), p.press('[name=Password]', 'Enter')]); await autoConfirm(p); return p;
  }
  const go = (p, act) => Promise.all([p.waitForNavigation({ timeout: 30000 }), act()]);
  const text = p => p.locator('main, .content, body').first().innerText();
  const req = await login('requester'), appr = await login('approver'), req2 = await login('requester2'), buyer = await login('buyer'), dir = await login('director'), ncc = await login('ncc1@ncc-mau.vn', true);

  console.log('[1] Đính kèm, sao chép, lặp định kỳ đề nghị');
  await req.goto(B + '/PurchaseRequests/Create');
  const fillLine = async () => {
    await req.fill('[name=Title]', 'E2E đề nghị có tệp'); await req.fill('[name=NeededDate]', day(14));
    if ((await req.locator('tr.line').count()) === 0) await req.click('[data-add-line]');
    const row = req.locator('tr.line').first(); await row.locator('[data-f=Description]').fill('E2E hàng tự nhập'); await row.locator('[data-f=Quantity]').fill('3'); await row.locator('input[data-f=Price][type=number]').fill('5000');
  };
  await fillLine();
  await req.setInputFiles('#prFiles', { name: 'virus.exe', mimeType: 'application/octet-stream', buffer: Buffer.from('x') });
  await go(req, () => req.click('button[name=submit][value=false]'));
  ok('tệp sai định dạng bị từ chối, đề nghị chưa được tạo', !/Details/.test(req.url()) && (await text(req)).includes('virus.exe'), req.url());
  await fillLine();
  await req.setInputFiles('#prFiles', [{ name: 'bao-gia.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF-1.4 e2e') }, { name: 'anh.png', mimeType: 'image/png', buffer: Buffer.from('png') }]);
  await go(req, () => req.click('button[name=submit][value=false]'));
  const prUrl = new URL(req.url()).pathname, prId = prUrl.split('/').pop();
  ok('đề nghị lưu nháp kèm hai tệp', /Details\/\d+/.test(prUrl) && (await req.locator('a[href*="/Attachments/Download/"]').count()) === 2, req.url());
  const fileUrl = await req.locator('a:has-text("bao-gia.pdf")').getAttribute('href');
  const get = async (p, u) => { const r = await p.request.get(B + u, { maxRedirects: 0 }); return r.status(); };
  ok('người đề nghị tải được tệp', await get(req, fileUrl) === 200, '');
  ok('trưởng bộ phận cùng phòng tải được tệp', await get(appr, fileUrl) === 200, '');
  ok('người đề nghị phòng khác không tải được', await get(req2, fileUrl) !== 200, '');
  await go(req, () => req.locator('li:has-text("anh.png") button:has-text("Xóa")').click());
  ok('xóa được tệp khi còn nháp', (await req.locator('a[href*="/Attachments/Download/"]').count()) === 1, '');
  const api = await request.newContext({ baseURL: B });
  const mlogin = async u => { for (let i = 0; i < 5; i++) { const r = await api.post('/api/mobile/auth/login', { data: { username: u, password: PASS, device: 'e2e' } }); if (r.status() !== 429) return (await r.json()).token; await new Promise(x => setTimeout(x, 15000)); } };
  const mob = async (t, m, path, data) => { const r = await api.fetch('/api/mobile/' + path, { method: m, data, headers: { Authorization: 'Bearer ' + t } }); let b = null; try { b = await r.json(); } catch { /* không phải JSON */ } return { status: r.status(), body: b }; };
  const tReq2 = await mlogin('requester2'), tAppr = await mlogin('approver'), tDir = await mlogin('director');
  ok('điện thoại: trưởng bộ phận thấy tệp, phòng khác thì không', (await mob(tAppr, 'GET', `attachments?type=pr&id=${prId}`)).body.length === 1 && (await mob(tReq2, 'GET', `attachments?type=pr&id=${prId}`)).body.length === 0, '');

  await go(req, () => req.click('a:has-text("Sao chép")'));
  ok('sao chép: form mới có sẵn nội dung', (await req.inputValue('[name=Title]')) === 'E2E đề nghị có tệp' && (await req.locator('tr.line [data-f=Description]').first().inputValue()) === 'E2E hàng tự nhập' && (await req.inputValue('[name=Id]')) === '0', '');
  await go(req, () => req.click('button[name=submit][value=false]'));
  ok('lưu bản sao thành đề nghị khác', /Details\/\d+/.test(req.url()) && !req.url().endsWith('/' + prId), req.url());
  await req2.goto(B + '/PurchaseRequests/Create?copyFrom=' + prId);
  ok('phòng khác không sao chép được', !(await req2.content()).includes('E2E hàng tự nhập'), '');

  await req.goto(B + prUrl); await req.click('button:has-text("Lặp định kỳ")'); await req.waitForTimeout(500);
  await req.fill('#prSchedule [name=startDate]', day(3)); await go(req, () => req.click('#prSchedule button:has-text("Đặt lịch")'));
  const row = req.locator('tr:has-text("E2E đề nghị có tệp")');
  ok('đặt được lịch hằng tháng', req.url().includes('Schedules') && (await row.count()) === 1 && (await row.innerText()).includes('Hằng tháng'), req.url());
  await go(req, () => row.locator('button:has-text("Tạo ngay")').click());
  ok('tạo ngay: ra đề nghị nháp, không kèm tệp', /Details\/\d+/.test(req.url()) && (await req.locator('a[href*="/Attachments/Download/"]').count()) === 0 && (await text(req)).includes('Tạo nháp từ lịch định kỳ'), req.url());
  await req2.goto(B + '/PurchaseRequests/Schedules'); ok('người khác không thấy lịch', !(await text(req2)).includes('E2E đề nghị có tệp'), '');
  await req.goto(B + '/PurchaseRequests/Schedules'); await go(req, () => row.locator('button:has-text("Tạm dừng")').click());
  ok('tạm dừng lịch', (await row.innerText()).includes('Đã dừng'), '');
  await go(req, () => row.locator('button:has-text("Xóa")').click()); ok('xóa lịch', (await row.count()) === 0, '');

  console.log('[2] Điều chỉnh đơn đã gửi nhà cung cấp');
  const find = async n => { await buyer.goto(B + '/PurchaseOrders?keyword=' + n); return new URL(await buyer.locator(`a:has-text("${n}")`).first().getAttribute('href'), B).pathname; };
  const dl1 = await find('E2E-PO-DL1'), id1 = dl1.split('/').pop();
  const adjust = async (q, price, reason) => {
    await buyer.goto(B + '/PurchaseOrders/Adjust/' + id1); if (q !== null) await buyer.locator('.adj-q').first().fill(String(q)); if (price !== null) await buyer.locator('.adj-p').first().fill(String(price));
    await buyer.fill('[name=reason]', reason); await go(buyer, () => buyer.click('button:has-text("Lưu điều chỉnh")'));
  };
  await adjust(null, null, 'E2E không đổi gì'); ok('không đổi gì thì báo lỗi', buyer.url().includes('/Adjust/') && (await text(buyer)).includes('Chưa có thay đổi'), buyer.url());
  await adjust(8, null, 'E2E giảm nhu cầu');
  ok('giảm số lượng: áp dụng ngay, tính lại tiền', buyer.url().includes('/Details/') && (await text(buyer)).includes('1.430.000') && (await text(buyer)).includes('DC01'), (await text(buyer)).slice(0, 300));
  await ncc.goto(B + '/PortalOrders/Details/' + id1);
  ok('cổng NCC: thấy điều chỉnh và phải xác nhận lại, không lộ lý do nội bộ', (await ncc.locator('button:has-text("Xác nhận đơn hàng")').count()) === 1 && (await text(ncc)).includes('DC01') && !(await text(ncc)).includes('E2E giảm nhu cầu'), '');
  await go(ncc, () => ncc.click('button:has-text("Xác nhận đơn hàng")')); ok('NCC xác nhận lại', (await text(ncc)).includes('Đã xác nhận lúc'), '');

  await adjust(null, 120000, 'E2E NCC tăng giá');
  ok('tăng giá: chờ Giám đốc, đơn giữ nguyên', (await text(buyer)).includes('chờ Giám đốc duyệt') && (await text(buyer)).includes('1.430.000') && (await buyer.locator('a.btn:has-text("Điều chỉnh đơn")').count()) === 0, JSON.stringify([(await text(buyer)).includes('chờ Giám đốc duyệt'), (await text(buyer)).includes('1.430.000'), await buyer.locator('a.btn:has-text("Điều chỉnh đơn")').count(), buyer.url()]));
  await ncc.goto(B + '/PortalOrders/Details/' + id1); ok('NCC chưa thấy phiếu chờ duyệt', !(await text(ncc)).includes('DC02'), '');
  await dir.goto(B + '/Approvals'); ok('hộp duyệt của Giám đốc có phiếu', (await text(dir)).includes('E2E-PO-DL1'), '');
  await dir.goto(B + dl1); await dir.locator('form[action*="DecideChange"] [name=signPassword]').fill('sai-mat-khau'); await go(dir, () => dir.locator('form[action*="DecideChange"] button[value=true]').click());
  ok('sai mật khẩu ký thì không duyệt', (await text(dir)).includes('chờ Giám đốc duyệt'), '');
  await dir.locator('form[action*="DecideChange"] [name=signPassword]').fill(PASS); await go(dir, () => dir.locator('form[action*="DecideChange"] button[value=true]').click());
  ok('duyệt: giá mới có hiệu lực và có chữ ký', (await text(dir)).includes('1.606.000') && (await text(dir)).includes('điều chỉnh đơn'), (await text(dir)).slice(0, 400));

  await adjust(null, 130000, 'E2E tăng giá lần nữa');
  const pend = (await mob(tDir, 'GET', 'approvals')).body.items.find(i => i.type === 'po-change' && i.number.includes('E2E-PO-DL1'));
  ok('điện thoại: danh sách chờ duyệt có điều chỉnh đơn', !!pend, '');
  const doc = await mob(tDir, 'GET', 'documents/po-change/' + pend.id); ok('điện thoại: xem được thay đổi', doc.status === 200 && doc.body.canDecide && doc.body.lines.length === 1, JSON.stringify(doc.body));
  ok('điện thoại: từ chối phải có lý do', (await mob(tDir, 'POST', `documents/po-change/${pend.id}/decision`, { approve: false, password: PASS })).status === 400, '');
  const rej = await mob(tDir, 'POST', `documents/po-change/${pend.id}/decision`, { approve: false, comment: 'E2E giá cao', password: PASS }); ok('điện thoại: từ chối', rej.status === 200, JSON.stringify(rej.body));
  await buyer.goto(B + dl1); ok('đơn giữ nguyên sau khi bị từ chối', (await text(buyer)).includes('1.606.000') && (await text(buyer)).includes('Không duyệt') && (await text(buyer)).includes('E2E giá cao'), '');
  await adjust(null, 140000, 'E2E rút'); await go(buyer, () => buyer.click('button:has-text("Rút điều chỉnh")')); ok('người mua rút được phiếu', (await text(buyer)).includes('Đã rút'), '');
  const blocked = await req.request.get(B + '/PurchaseOrders/Adjust/' + id1, { maxRedirects: 0 }); ok('người đề nghị không mở được màn điều chỉnh', blocked.status() !== 200, blocked.status());
  await buyer.goto(B + '/PurchaseOrders/Print/' + id1); ok('bản in ghi lần điều chỉnh', (await text(buyer)).includes('DC02'), '');

  console.log('[2b] Thêm mặt hàng vào đơn');
  await buyer.goto(B + '/PurchaseOrders/Adjust/' + id1); await buyer.click('#adjAdd summary');
  const nl = buyer.locator('#adjAdd tr.line').first(); await nl.locator('[data-f=Description]').fill('E2E Kệ sách'); await nl.locator('[data-f=Unit]').fill('Cái'); await nl.locator('[data-f=Quantity]').fill('2'); await nl.locator('[data-f=Price]').fill('50000');
  ok('tổng tiền trên form tính cả hàng thêm', (await buyer.innerText('#adjTotal')).includes('1.716.000'), await buyer.innerText('#adjTotal'));
  await buyer.click('#adjAdd [data-add-line]');   // dòng trống thừa không được gửi
  await buyer.fill('[name=reason]', 'E2E cần thêm kệ'); await go(buyer, () => buyer.click('button:has-text("Lưu điều chỉnh")'));
  ok('thêm mặt hàng: luôn chờ Giám đốc', (await text(buyer)).includes('chờ Giám đốc duyệt') && (await text(buyer)).includes('E2E Kệ sách') && (await text(buyer)).includes('1.606.000'), (await text(buyer)).slice(0, 500));
  const decide = async (url) => { await dir.goto(B + url); await dir.locator('form[action*="DecideChange"] [name=signPassword]').fill(PASS); await go(dir, () => dir.locator('form[action*="DecideChange"] button[value=true]').click()); return text(dir); };
  ok('duyệt: mặt hàng vào đơn, tổng đúng', (await decide(dl1)).includes('1.716.000') && (await dir.locator('td:has-text("E2E Kệ sách")').count()) >= 1, '');

  console.log('[2c] Đổi giá hàng đã nhận, đã có hóa đơn');
  const acc = await login('ketoan.tt');
  const reprice = async (n, price) => { const u = await find(n); await buyer.goto(B + u); await go(buyer, () => buyer.click('a[href*="/PurchaseOrders/Adjust/"]')); await buyer.locator('.adj-p').first().fill(String(price)); await buyer.fill('[name=reason]', 'E2E đổi giá'); await go(buyer, () => buyer.click('button:has-text("Lưu điều chỉnh")')); return u; };
  const dl3 = await reprice('E2E-PO-DL3', 90000);
  ok('giảm giá đơn đã nhận đủ: vẫn chờ Giám đốc', (await text(buyer)).includes('chờ Giám đốc duyệt'), (await text(buyer)).slice(0, 400));
  ok('duyệt giảm giá: báo chờ hóa đơn ghi có 100.000', (await decide(dl3)).includes('ghi có 100.000'), '');
  await acc.goto(B + '/Invoices?keyword=E2E-DL3'); ok('hóa đơn giá cũ chuyển sang lệch', (await text(acc)).includes('Lệch'), '');
  await acc.goto(B + dl3); await go(acc, () => acc.click('a:has-text("Ghi nhận hóa đơn ghi có")'));
  ok('form ghi có điền sẵn chênh lệch và VAT', (await acc.inputValue('[name=SubTotal]')) === '100000' && (await acc.inputValue('[name=VatAmount]')) === '10000', await acc.inputValue('[name=SubTotal]'));
  await acc.fill('[name=CreditNoteNo]', 'E2E-GC-1'); await go(acc, () => acc.click('button:has-text("Ghi nhận")'));
  await acc.goto(B + dl3); ok('ghi nhận xong thì hết chênh lệch', !(await text(acc)).includes('chờ nhà cung cấp xuất'), '');

  const dl4 = await reprice('E2E-PO-DL4', 110000);
  ok('duyệt tăng giá: báo chờ hóa đơn điều chỉnh tăng 100.000', (await decide(dl4)).includes('điều chỉnh tăng 100.000'), '');
  await ncc.goto(B + '/PortalOrders/Details/' + dl4.split('/').pop());
  await ncc.fill('#adjInvoice [name=InvoiceNo]', 'E2E-DC-4'); await ncc.setInputFiles('#adjInvoice [name=file]', { name: 'hd.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF e2e') });
  await go(ncc, () => ncc.click('#adjInvoice button')); ok('NCC gửi hóa đơn điều chỉnh tăng qua cổng: khớp', (await text(ncc)).includes('khớp') && (await ncc.locator('#adjInvoice').count()) === 0, (await text(ncc)).slice(0, 500));
  await acc.goto(B + '/Invoices?keyword=E2E-DC-4'); ok('kế toán thấy hóa đơn điều chỉnh đã khớp, số tiền 110.000', (await text(acc)).includes('110.000') && (await text(acc)).includes('Khớp 3 bên'), '');
  await go(acc, () => acc.locator('tbody a[href*="/Invoices/Details/"]').first().click()); ok('trang hóa đơn điều chỉnh mở được, có đề nghị thanh toán', (await text(acc)).includes('Hóa đơn điều chỉnh tăng') && (await text(acc)).includes('Số tiền theo hóa đơn'), acc.url());

  console.log('[3] Đóng đơn giao thiếu');
  const dl2 = await find('E2E-PO-DL2'); await buyer.goto(B + dl2);
  ok('đơn nhận một phần có nút đóng, không có nút hủy', (await buyer.locator('form[action*="CloseShort"]').count()) === 1 && (await buyer.locator('form[action*="/Cancel"]').count()) === 0, '');
  await buyer.fill('form[action*="CloseShort"] [name=reason]', 'E2E NCC hết hàng'); await go(buyer, () => buyer.click('form[action*="CloseShort"] button'));
  const t2 = await text(buyer); ok('đóng: đơn kết thúc theo số đã nhận', t2.includes('Đóng – giao thiếu') && t2.includes('440.000') && (await buyer.locator('a[href*="GoodsReceipts/Create"]').count()) === 0, t2.slice(0, 400));
  ok('số đặt ban đầu vẫn tra được', t2.includes('SL 10 → 4'), '');

  ok('không có lỗi JavaScript', errs.length === 0, errs.slice(0, 3).join('|'));
  await br.close(); console.log('daily: ' + (res.every(x => x) ? 'TẤT CẢ ĐẠT' : 'CÓ LỖI')); process.exit(res.every(x => x) ? 0 : 1);
})();

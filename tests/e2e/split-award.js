// Chia kết quả chào giá cho nhiều NCC: mời có nêu trước → NCC chào một phần qua cổng → so phương án → chỉnh tay → Giám đốc ký → mỗi NCC một đơn;
// phương án tốt nhất thì duyệt ngay; các đơn cùng RFQ cộng dồn khi xét ngưỡng. Tự tạo dữ liệu (tiền tố E2E), cleanup.sql dọn.
const autoConfirm = require('./auto-confirm');
const { chromium, request } = require('playwright'); const B = process.env.EPROC_URL || 'http://host.docker.internal:8110'; const PASS = 'Abc@123';
const res = []; const ok = (n, c, d) => { res.push(!!c); console.log((c ? '  OK    ' : '  FAIL  ') + n + (c ? '' : '  → ' + d)); };
(async () => {
  const br = await chromium.launch(); const errs = [];
  async function login(u, portal) {
    const ctx = await br.newContext({ viewport: { width: 1366, height: 900 } }); const p = await ctx.newPage(); p.on('pageerror', e => errs.push(String(e)));
    await p.goto(B + (portal ? '/PortalAccount/Login' : '/Account/Login')); await p.fill(portal ? '[name=Email]' : '[name=Username]', u); await p.fill('[name=Password]', PASS);
    await Promise.all([p.waitForURL(x => !x.pathname.includes('Login')), p.press('[name=Password]', 'Enter')]); await autoConfirm(p); return p;
  }
  const go = (p, act) => Promise.all([p.waitForNavigation({ timeout: 30000 }), act()]);
  const text = p => p.locator('body').innerText();
  const buyer = await login('buyer'), dir = await login('director'), ncc = await login('ncc1@ncc-mau.vn', true), ncc4 = await login('ncc2@ncc-mau.vn', true);

  async function create(title, lines, allow) {
    await buyer.goto(B + '/Rfqs/Create'); await buyer.fill('[name=Title]', title);
    if (allow) await buyer.check('#AllowSplitAward');
    for (let i = 0; i < lines.length; i++) {
      if ((await buyer.locator('tr.line').count()) <= i) await buyer.click('[data-add-line]');
      const row = buyer.locator('tr.line').nth(i); await row.locator('[data-f=Description]').fill(lines[i][0]); await row.locator('[data-f=Unit]').fill('Cái'); await row.locator('[data-f=Quantity]').fill(String(lines[i][1]));
    }
    for (const c of await buyer.locator('[name=VendorIds]').all()) await c.setChecked(['1', '2', '3'].includes(await c.getAttribute('value')));
    await go(buyer, () => buyer.click('button[name=publish][value=true]')); return new URL(buyer.url()).pathname;
  }
  const addTier = async (p, line, from, price) => {
    if (!(await p.locator('#quoteTiers').getAttribute('open') !== null)) await p.click('#quoteTiers summary');
    await p.click('#addTier'); const row = p.locator('.tier-row:not(.tier-template)').last();
    await row.locator('select').selectOption({ index: line }); await row.locator('[data-t=MinQuantity]').fill(String(from)); await row.locator('[data-t=UnitPrice]').fill(String(price));
  };
  async function quote(rfq, vendorId, prices, lead, tier) {
    await buyer.goto(B + rfq); await go(buyer, () => buyer.locator(`tr:has(a[href$="/Vendors/Details/${vendorId}"]) a[href*="EnterQuote"]`).click());
    for (let i = 0; i < prices.length; i++) await buyer.locator('.price').nth(i).fill(String(prices[i]));
    if (tier) await addTier(buyer, ...tier);
    await buyer.fill('[name=LeadTimeDays]', String(lead)); await buyer.selectOption('[name=VatPercent]', '10'); await go(buyer, () => buyer.click('button:has-text("Lưu báo giá")'));
  }
  async function openAndPass(rfq) {
    await buyer.goto(B + rfq); await go(buyer, () => buyer.click('form[action*="OpenQuotes"] button'));
    for (const r of await buyer.locator('input[type=radio][value=true]').all()) await r.check();
    await go(buyer, () => buyer.click('button:has-text("Lưu đánh giá")'));
  }

  console.log('[1] Mời có nêu trước việc chia, NCC chào một phần');
  let a = await create('E2E chia kết quả cũ', [['E2E Màn hình', 10]], false);
  await buyer.fill('form[action*="Recall"] [name=reason]', 'E2E thiếu mặt hàng'); await go(buyer, () => buyer.click('form[action*="Recall"] button'));
  ok('thu hồi RFQ chưa có báo giá: mở thẳng form sửa', /Rfqs\/Edit\/\d+/.test(buyer.url()) && (await buyer.inputValue('[name=Title]')) === 'E2E chia kết quả cũ', buyer.url());
  await buyer.fill('[name=Title]', 'E2E chia kết quả A'); await buyer.check('#AllowSplitAward');
  for (const [n, q] of [['E2E Bàn phím', 20], ['E2E Chuột', 30]]) { await buyer.click('[data-add-line]'); const row = buyer.locator('tr.line').last(); await row.locator('[data-f=Description]').fill(n); await row.locator('[data-f=Unit]').fill('Cái'); await row.locator('[data-f=Quantity]').fill(String(q)); }
  await go(buyer, () => buyer.click('#saveRfq'));
  ok('sửa xong: ba mặt hàng, nhật ký ghi thay đổi', (await text(buyer)).includes('E2E Chuột') && (await text(buyer)).includes('danh mục hàng'), buyer.url());
  await go(buyer, () => buyer.click('form[action*="Publish"] button')); a = new URL(buyer.url()).pathname;
  ok('tạo và phát hành RFQ cho phép chia', /Rfqs\/Details\/\d+/.test(a) && (await text(buyer)).includes('đã nêu trong thư mời'), buyer.url());
  await buyer.goto(B + a.replace('Details', 'Invitation') + '?vendorId=1'); ok('thư mời ghi rõ kết quả có thể chia', (await text(buyer)).includes('có thể chia cho nhiều nhà cung cấp'), '');
  await buyer.goto(B + a.replace('Details', 'Split')); ok('chưa mở báo giá thì không vào được trang chia', !buyer.url().includes('/Split'), buyer.url());
  const pa = '/PortalRfqs/Details/' + a.split('/').pop();
  const submit = async (prices, full) => { await ncc.goto(B + pa); for (let i = 0; i < 3; i++) await ncc.locator('[name=prices]').nth(i).fill(String(prices[i])); await ncc.fill('[name=leadTimeDays]', '5'); if (full) await ncc.check('#fullAwardOnly'); await go(ncc, () => ncc.click('button:has-text("Nộp báo giá")')); };
  await submit([3000000, 0, 100000], true); ok('chỉ nhận trọn gói mà chào thiếu thì bị chặn', (await text(ncc)).includes('phải chào đủ mọi mặt hàng'), '');
  await ncc.goto(B + pa); await ncc.locator('[name=prices]').nth(0).fill('3000000'); await ncc.fill('[name=leadTimeDays]', '5'); await addTier(ncc, 0, 5, 2900000); await go(ncc, () => ncc.click('button:has-text("Nộp báo giá")'));
  ok('giá theo số lượng: mua ít lại rẻ hơn thì bị chặn', (await text(ncc)).includes('mua nhiều hơn thì đơn giá không được cao hơn'), '');
  await submit([3000000, 0, 100000], false); ok('NCC nộp báo giá một phần qua cổng', (await text(ncc)).includes('Biên nhận báo giá online'), (await text(ncc)).slice(0, 300));
  await quote(a, 2, [3200000, 400000, 150000], 9); await quote(a, 3, [3500000, 450000, 90000], 2, [0, 3, 3700000]);
  await openAndPass(a);
  ok('bảng so sánh có mời chào giá cuối và rủi ro / xếp loại NCC', (await buyer.locator('#bafoStart').count()) === 1 && (await buyer.locator('.vendor-standing').count()) >= 1, buyer.url());

  console.log('[2] So sánh phương án và chỉnh tay');
  await go(buyer, () => buyer.click('a:has-text("Chia cho nhiều NCC")'));
  const sc = await buyer.locator('#scenarios').innerText();
  ok('có phương án tốt nhất từng mặt hàng 44.770.000 và một NCC 48.950.000', sc.includes('Tốt nhất từng mặt hàng') && sc.includes('44.770.000') && sc.includes('48.950.000') && sc.includes('-4.180.000'), sc);
  ok('có phương án tối đa hai NCC', sc.includes('Tối đa 2 nhà cung cấp'), sc);
  ok('bảng phân bổ điền sẵn phương án tốt nhất, tổng khớp', (await buyer.innerText('#splitSum')) === '44.770.000', await buyer.innerText('#splitSum'));
  const qty = (line, vendor) => buyer.locator(`.split-line:has-text("${line}") .split-qty[data-vendor="${vendor}"]`);
  ok('NCC không chào thì không có ô nhập', (await qty('Bàn phím', 1).count()) === 0, '');
  await qty('Màn hình', 1).fill('6'); ok('phân bổ thiếu: khóa nút, hiện số còn lại', await buyer.locator('#splitSubmit').isDisabled() && (await buyer.locator('.split-line').first().locator('.split-left').innerText()) === '4', '');
  await qty('Màn hình', 2).fill('4'); ok('chia số lượng một mặt hàng: tổng tính lại 45.650.000', (await buyer.innerText('#splitSum')) === '45.650.000' && await buyer.locator('#splitSubmit').isEnabled(), await buyer.innerText('#splitSum'));
  await go(buyer, () => buyer.click('#splitSubmit')); ok('thiếu lý do thì báo lỗi và giữ số đã nhập', (await text(buyer)).includes('Nhập lý do') && (await qty('Màn hình', 1).inputValue()) === '6', buyer.url());
  await buyer.fill('#reason', 'E2E chia rủi ro giao hàng'); await go(buyer, () => buyer.click('#splitSubmit'));
  let t = await text(buyer); ok('trình Giám đốc vì không chọn báo giá tốt nhất và thiếu báo giá', t.includes('không chọn báo giá tốt nhất') && t.includes('E2E Bàn phím (2/3)') && t.includes('chờ duyệt'), t.slice(0, 600));

  console.log('[3] Giám đốc duyệt');
  const api = await request.newContext({ baseURL: B }); const id = a.split('/').pop(); let tok;
  for (let i = 0; i < 5 && !tok; i++) { const r = await api.post('/api/mobile/auth/login', { data: { username: 'director', password: PASS, device: 'e2e' } }); if (r.status() === 429) await new Promise(x => setTimeout(x, 15000)); else tok = (await r.json()).token; }
  const doc = await (await api.get('/api/mobile/documents/rfq/' + id, { headers: { Authorization: 'Bearer ' + tok } })).text();
  ok('điện thoại hiện từng phần giao cho từng NCC', doc.includes('E2E Màn hình') && (doc.match(/E2E M/g) || []).length >= 2 && doc.includes('3.200.000'), doc.slice(0, 500));
  await dir.goto(B + '/Approvals'); ok('hộp duyệt hiện tổng của mọi NCC', (await text(dir)).includes('45.650.000'), '');
  const decide = async (yes, note) => { await dir.goto(B + a); const f = dir.locator('form[action*="DecideResult"]'); await f.locator('[name=comment]').fill(note); await f.locator('[name=signPassword]').fill(PASS); await go(dir, () => f.locator(`button[value=${yes}]`).click()); return text(dir); };
  ok('trả lại: xóa phân bổ, quay về bước đánh giá', !(await decide(false, 'E2E xem lại')).includes('Kết quả chia cho nhiều nhà cung cấp'), '');
  await buyer.goto(B + a.replace('Details', 'Split') + '?scenario=best'); await buyer.fill('#reason', 'E2E giá tốt nhất'); await go(buyer, () => buyer.click('#splitSubmit'));
  t = await decide(true, ''); ok('duyệt: có bảng kết quả và ba đơn hàng', t.includes('Kết quả chia cho nhiều nhà cung cấp') && (await dir.locator('.toolbar a[href*="/PurchaseOrders/Details/"]').count()) === 3 && t.includes('44.770.000'), t.slice(0, 600));
  await ncc.goto(B + pa); t = await text(ncc); ok('NCC thấy đúng phần mình trúng, không thấy phần của NCC khác', t.includes('E2E Màn hình: 10') && !t.includes('E2E Chuột: 30') && t.includes('Chúc mừng'), t.slice(0, 500));
  await ncc4.goto(B + '/PortalQuotes'); ok('quản lý chào giá của NCC nhận phần nhỏ cũng báo Được chọn', (await ncc4.locator('tr:has-text("E2E chia kết quả A")').first().innerText()).includes('Được chọn'), '');
  await ncc4.goto(B + '/Portal'); ok('NCC khác cũng thấy được chọn', (await ncc4.locator('tr:has-text("E2E chia kết quả A")').innerText()).includes('Được chọn'), '');
  await buyer.goto(B + a.replace('Details', 'ResultNotice') + '?vendorId=2'); t = await text(buyer); ok('thông báo kết quả liệt kê mặt hàng trúng', t.includes('E2E Bàn phím') && !t.includes('E2E Chuột'), '');
  await buyer.goto(B + a.replace('Details', 'Report')); ok('biên bản có bảng chia và đủ tên NCC', (await buyer.locator('#splitResult tbody tr').count()) === 3, '');
  await buyer.goto(B + a.replace('Details', 'Compare'));
  ok('bảng so sánh có dòng giá đánh giá', (await buyer.locator('#evaluatedRow').count()) === 1, '');
  await buyer.goto(B + '/Rfqs/Create');
  ok('form lập RFQ có giá đánh giá và hiệu lực tối thiểu', (await buyer.locator('#evaluatedPriceBox input[name=UseEvaluatedPrice]').count()) === 1 && (await buyer.locator('input[name=MinValidityDays]').count()) === 1, '');
  for (const u of ['/Rfqs', '/Quotes/Competitive', '/Quotes/Evaluations', '/Tenders/EvaluationReports', '/Vendors/Details/2', a.replace('Details', 'Compare')]) { const r = await buyer.goto(B + u); ok('mở được ' + u.replace(/\d+$/, '…'), r.status() === 200, r.status()); }
  for (const u of ['/Reports/Show/competition', '/Reports/Show/vendors', '/Reports/Show/risk']) { const r = await dir.request.get(B + u); ok('báo cáo mở được: ' + u, r.status() === 200 && !/Error/.test(r.url()), r.status()); }

  console.log('[3b] NCC từ chối đơn → chuyển cho NCC kế tiếp, giá theo số lượng, RFQ bổ sung');
  await buyer.goto(B + a); const po1 = await (async () => { for (const h of await buyer.locator('.toolbar a[href*="/PurchaseOrders/Details/"]').evaluateAll(x => x.map(e => e.getAttribute('href')))) { await buyer.goto(B + h); if ((await text(buyer)).includes('E2E Màn hình')) return h; } })();
  await go(buyer, () => buyer.click('form[action*="/PurchaseOrders/Submit"] button')); await go(buyer, () => buyer.click('form[action*="/PurchaseOrders/Issue"] button'));
  await ncc.goto(B + '/PortalOrders/Details/' + po1.split('/').pop()); await ncc.fill('form:has([name=accept][value=false]) [name=response]', 'E2E hết hàng'); await go(ncc, () => ncc.click('[name=accept][value=false]'));
  await buyer.goto(B + po1); ok('đơn bị từ chối: nhắc chuyển phần hàng', (await text(buyer)).includes('chuyển phần hàng cho nhà cung cấp khác'), '');
  await buyer.fill('form[action*="/PurchaseOrders/Cancel"] [name=reason]', 'E2E NCC từ chối'); await go(buyer, () => buyer.click('form[action*="/PurchaseOrders/Cancel"] button'));
  await buyer.goto(B + a); ok('RFQ báo phần chưa có nhà cung cấp', (await buyer.innerText('#remainder')).includes('E2E Màn hình: 10'), '');
  await go(buyer, () => buyer.click('#remainder a:has-text("Chuyển cho nhà cung cấp khác")'));
  ok('chỉ còn mặt hàng thiếu, bỏ NCC đã từ chối, điền sẵn NCC kế tiếp', (await buyer.locator('.split-line').count()) === 1 && (await qty('Màn hình', 1).count()) === 0 && (await qty('Màn hình', 2).inputValue()) === '10', '');
  await qty('Màn hình', 2).fill('8'); await qty('Màn hình', 3).fill('2'); ok('dưới số lượng tối thiểu thì khóa nút', await buyer.locator('#splitSubmit').isDisabled() && (await buyer.innerText('#splitNote')).includes('tối thiểu'), await buyer.innerText('#splitNote'));
  await qty('Màn hình', 2).fill('7'); await qty('Màn hình', 3).fill('3'); ok('tính theo giá của mức số lượng: 36.850.000', (await buyer.innerText('#splitSum')) === '36.850.000', await buyer.innerText('#splitSum'));
  await qty('Màn hình', 3).fill(''); ok('để lại một phần phải tích chọn', await buyer.locator('#splitSubmit').isDisabled(), ''); await buyer.check('#allowRemainder'); ok('tích để lại thì đề xuất được', await buyer.locator('#splitSubmit').isEnabled(), '');
  await buyer.fill('#reason', 'E2E NCC 1 từ chối'); await go(buyer, () => buyer.click('#splitSubmit'));
  await ncc4.goto(B + '/PortalRfqs/Details/' + id); ok('trong lúc chờ duyệt, NCC khác vẫn thấy phần đã trúng', (await text(ncc4)).includes('E2E Bàn phím: 20') && !(await text(ncc4)).includes('E2E Màn hình: 7'), '');
  t = await decide(true, ''); ok('Giám đốc duyệt chuyển: bảng kết quả giữ dấu vết đơn đã hủy, còn lại 3', t.includes('Đơn đã hủy') && (await dir.innerText('#remainder')).includes('E2E Màn hình: 3'), t.slice(0, 600));
  ok('có ba đơn đang hiệu lực (hai đơn cũ, một đơn mới)', (await dir.locator('.toolbar a[href*="/PurchaseOrders/Details/"]').count()) === 3, '');
  await ncc.goto(B + pa); ok('NCC đã từ chối không còn phần được chọn', !(await text(ncc)).includes('Chúc mừng'), '');
  await buyer.goto(B + a); await go(buyer, () => buyer.click('form[action*="FollowUp"] button'));
  ok('RFQ bổ sung: mở form sửa, đúng 3 cái, không mời lại NCC đã từ chối', Number(await buyer.locator('tr.line [data-f=Quantity]').inputValue()) === 3 && !(await buyer.isChecked('[name=VendorIds][value="1"]')) && await buyer.isChecked('[name=VendorIds][value="2"]'), buyer.url());
  const child = new URL(buyer.url()).pathname.replace('Edit', 'Details'); await buyer.goto(B + child); ok('RFQ bổ sung ghi RFQ gốc', (await text(buyer)).includes('Bổ sung cho RFQ'), '');
  await buyer.fill('form[action*="/Rfqs/Cancel"] [name=reason]', 'E2E thôi'); await go(buyer, () => buyer.click('form[action*="/Rfqs/Cancel"] button'));
  await buyer.goto(B + a); await buyer.fill('form[action*="CloseRemainder"] [name=reason]', 'E2E hết nhu cầu'); await go(buyer, () => buyer.click('form[action*="CloseRemainder"] button'));
  ok('hủy RFQ bổ sung thì phần hàng quay lại; đóng thì hết phần thiếu', (await buyer.locator('#remainder').count()) === 0 && (await text(buyer)).includes('E2E hết nhu cầu'), '');

  console.log('[4] Phương án tốt nhất duyệt ngay; cộng dồn ngưỡng duyệt đơn');
  const b = await create('E2E chia kết quả B', [['E2E Máy in', 1], ['E2E Máy quét', 1]], true);
  await quote(b, 1, [60000000, 61000000], 5); await quote(b, 2, [61000000, 60000000], 5); await quote(b, 3, [62000000, 62000000], 5); await openAndPass(b);
  await buyer.goto(B + b.replace('Details', 'Split')); ok('phương án tốt nhất ghi Duyệt ngay', (await buyer.locator('#scenarios').innerText()).includes('Duyệt ngay'), '');
  await buyer.fill('#reason', 'E2E tốt nhất'); await go(buyer, () => buyer.click('#splitSubmit'));
  const pos = await buyer.locator('.toolbar a[href*="/PurchaseOrders/Details/"]').evaluateAll(x => x.map(e => e.getAttribute('href')));
  ok('không qua Giám đốc, sinh hai đơn nháp', pos.length === 2 && (await text(buyer)).includes('báo giá tốt nhất từng mặt hàng'), (await text(buyer)).slice(0, 400));
  await buyer.goto(B + pos[0]); await go(buyer, () => buyer.click('form[action*="/PurchaseOrders/Submit"] button'));
  t = await text(buyer); ok('đơn 66 triệu vẫn trình Giám đốc vì cộng dồn 132 triệu', t.includes('132.000.000') && t.includes('cộng các đơn cùng RFQ'), t.slice(0, 600));

  ok('không có lỗi JavaScript', errs.length === 0, errs.slice(0, 3).join('|'));
  await br.close(); console.log('split-award: ' + (res.every(x => x) ? 'TẤT CẢ ĐẠT' : 'CÓ LỖI')); process.exit(res.every(x => x) ? 0 : 1);
})().catch(e => { console.log('  FAIL  ' + e.message); process.exit(1); });

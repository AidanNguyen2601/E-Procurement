// Kiểm thử trình duyệt: nhập Excel cho hợp đồng, đơn hàng đang mở và tồn kho đầu kỳ (dữ liệu tiền tố E2E, dọn bằng cleanup.sql).
const autoConfirm = require('./auto-confirm');
const { chromium } = require('playwright'); const fs = require('fs'), zlib = require('zlib');
function crc32(buf) { let c, crc = 0xFFFFFFFF; for (let n = 0; n < buf.length; n++) { c = (crc ^ buf[n]) & 0xFF; for (let k = 0; k < 8; k++) c = c & 1 ? (c >>> 1) ^ 0xEDB88320 : c >>> 1; crc = (crc >>> 8) ^ c; } return (crc ^ 0xFFFFFFFF) >>> 0; }
function zip(files) {
  const parts = [], central = []; let offset = 0;
  for (const [name, text] of Object.entries(files)) {
    const data = Buffer.from(text, 'utf8'), comp = zlib.deflateRawSync(data), nm = Buffer.from(name), crc = crc32(data);
    const h = Buffer.alloc(30); h.writeUInt32LE(0x04034b50, 0); h.writeUInt16LE(20, 4); h.writeUInt16LE(0, 6); h.writeUInt16LE(8, 8); h.writeUInt16LE(0, 10); h.writeUInt16LE(0x21, 12);
    h.writeUInt32LE(crc, 14); h.writeUInt32LE(comp.length, 18); h.writeUInt32LE(data.length, 22); h.writeUInt16LE(nm.length, 26); h.writeUInt16LE(0, 28);
    parts.push(h, nm, comp);
    const c = Buffer.alloc(46); c.writeUInt32LE(0x02014b50, 0); c.writeUInt16LE(20, 4); c.writeUInt16LE(20, 6); c.writeUInt16LE(0, 8); c.writeUInt16LE(8, 10); c.writeUInt16LE(0, 12); c.writeUInt16LE(0x21, 14);
    c.writeUInt32LE(crc, 16); c.writeUInt32LE(comp.length, 20); c.writeUInt32LE(data.length, 24); c.writeUInt16LE(nm.length, 28); c.writeUInt32LE(offset, 42);
    central.push(c, nm); offset += 30 + nm.length + comp.length;
  }
  const cd = Buffer.concat(central), end = Buffer.alloc(22); end.writeUInt32LE(0x06054b50, 0); end.writeUInt16LE(central.length / 2, 8); end.writeUInt16LE(central.length / 2, 10); end.writeUInt32LE(cd.length, 12); end.writeUInt32LE(offset, 16);
  return Buffer.concat([...parts, cd, end]);
}
function xlsx(rows) {
  const esc = s => String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
  const sheet = '<?xml version="1.0" encoding="UTF-8"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>' +
    rows.map((r, i) => `<row r="${i + 1}">` + r.map((c, j) => `<c r="${String.fromCharCode(65 + j)}${i + 1}" t="inlineStr"><is><t>${esc(c)}</t></is></c>`).join('') + '</row>').join('') + '</sheetData></worksheet>';
  return zip({
    '[Content_Types].xml': '<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="xml" ContentType="application/xml"/><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>',
    '_rels/.rels': '<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>',
    'xl/workbook.xml': '<?xml version="1.0" encoding="UTF-8"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets></workbook>',
    'xl/_rels/workbook.xml.rels': '<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>',
    'xl/worksheets/sheet1.xml': sheet
  });
}

const B = process.env.EPROC_URL || 'http://host.docker.internal:8110';
const res = []; const ok = (n, c, d) => { res.push(c); console.log((c ? '  OK    ' : '  FAIL  ') + n + (c ? '' : '  → ' + d)); };
const TAX = process.env.E2E_TAX || '0312345671', ITEM = process.env.E2E_ITEM || 'IT-MON-24';
(async () => {
  const br = await chromium.launch();
  async function login(u) { const ctx = await br.newContext({ viewport: { width: 1366, height: 900 } }); const p = await ctx.newPage();
    await p.goto(B + '/Account/Login'); await p.fill('[name=Username]', u); await p.fill('[name=Password]', 'Abc@123');
    await Promise.all([p.waitForURL(x => !x.pathname.includes('Login')), p.press('[name=Password]', 'Enter')]); return p; }
  const adm = await login('admin'), buyer = await login('buyer');
  const stamp = String(Date.now() % 1000000);
  async function run(p, kind, rows, commit, skip) {
    const file = '/tmp/e2e-' + kind + '.xlsx'; fs.writeFileSync(file, xlsx(rows));
    await p.goto(B + '/DataImport'); const f = p.locator(`form:has(input[name=kind][value="${kind}"])`);
    await f.locator('input[type=file]').setInputFiles(file); if (skip) await f.locator('input[name=skipErrors]').check();
    await autoConfirm(p);
    await Promise.all([p.waitForNavigation({ timeout: 30000 }), f.locator(`button[name=commit][value=${commit}]`).click()]);
    return { badges: (await p.locator('.badge.fs-6').allInnerTexts()).map(t => parseInt(t.split(':')[1])), text: await p.locator('tbody').first().innerText().catch(() => '') };
  }
  // quyền
  await buyer.goto(B + '/DataImport'); ok('người mua hàng không thấy ô nhập hợp đồng / đơn hàng', (await buyer.locator('form:has(input[name=kind][value="Contracts"])').count()) === 0 && (await buyer.locator('form:has(input[name=kind][value="Pos"])').count()) === 0 && (await buyer.locator('form:has(input[name=kind][value="Stock"])').count()) === 1);
  // hợp đồng
  const cn = 'E2E-HD-' + stamp;
  const ch = ['Số hợp đồng', 'Tên hợp đồng', 'Mã số thuế NCC', 'Giá trị (trước VAT)', 'Ngày ký', 'Hiệu lực đến', 'Trạng thái', 'Phạt chậm giao (%/ngày)', 'Mức phạt tối đa (%)', 'Bắt đầu thu hồi tạm ứng (% lũy kế)', 'Thu hồi hết tạm ứng (% lũy kế)'];
  const crows = [ch, [cn, 'Hợp đồng nhập thử E2E', TAX, '1.200.000.000', '05/01/2026', '31/12/2027', '', '0.5', '10', '20', '80'], [cn + 'X', 'HĐ sai MST', '0999999990', '1', '05/01/2026', '31/12/2027', '', '', '', '', ''], [cn + 'L', 'HĐ đã thanh lý E2E', TAX, '1', '05/01/2025', '31/12/2025', 'Đã thanh lý', '', '', '', '']];
  let r = await run(adm, 'Contracts', crows, 'false', false); ok('hợp đồng – kiểm tra: 2 hợp lệ (gồm 1 đã thanh lý), 1 lỗi (NCC chưa có)', r.badges[0] === 2 && r.badges[2] === 1 && r.text.includes('Chưa có NCC'), r.badges + ' ' + r.text.slice(0, 200));
  await adm.goto(B + '/Contracts?keyword=' + cn); ok('kiểm tra chưa ghi gì', !(await adm.content()).includes('Hợp đồng nhập thử E2E'));
  r = await run(adm, 'Contracts', crows, 'true', true); await adm.goto(B + '/Contracts?keyword=' + cn);
  ok('hợp đồng đã vào hệ thống', (await adm.content()).includes('Hợp đồng nhập thử E2E'));
  r = await run(adm, 'Contracts', crows, 'true', true); ok('nhập lại: không nhân đôi', r.badges[0] === 0 && r.badges[1] === 2, r.badges);
  // mốc thanh toán của hợp đồng vừa nhập
  const mh = ['Số hợp đồng', 'Tên đợt', 'Loại', 'Tỷ lệ (% giá trị HĐ)', 'Dự kiến'];
  const mrows = [mh, [cn, 'Đợt tạm ứng E2E', 'Tạm ứng', '30', '31/03/2027'], [cn, 'Đợt hai E2E', '', '60', ''], [cn, 'Đợt ba E2E', '', '20', ''], ['KHONG-CO-HD', 'x', '', '10', '']];
  r = await run(adm, 'Milestones', mrows, 'false', false); ok('mốc – kiểm tra: 2 hợp lệ, 2 lỗi (vượt 100% và hợp đồng không có)', r.badges[0] === 2 && r.badges[2] === 2 && r.text.includes('vượt 100%'), r.badges + ' ' + r.text.slice(0, 160));
  r = await run(adm, 'Milestones', mrows, 'true', true);
  await adm.goto(B + '/Contracts?keyword=' + cn); await adm.locator('a', { hasText: cn }).first().click(); await adm.waitForLoadState();
  const cdet = adm.url();                                   // trang chi tiết hợp đồng vừa nhập
  const cbody = await adm.locator('body').innerText();
  ok('chi tiết hợp đồng có 2 đợt, số tiền = % × giá trị gồm VAT', cbody.includes('Đợt tạm ứng E2E') && cbody.includes('Đợt hai E2E') && !cbody.includes('Đợt ba E2E') && cbody.includes('396.000.000'), cbody.slice(0, 200));
  r = await run(adm, 'Milestones', mrows, 'true', true); ok('nhập lại mốc: không nhân đôi', r.badges[0] === 0 && r.badges[1] === 2, r.badges);
  // bảo lãnh tạm ứng
  const gh = ['Số hợp đồng', 'Loại bảo lãnh', 'Giá trị', 'Số bảo lãnh', 'Ngân hàng phát hành', 'Hiệu lực đến'];
  const grows = [gh, [cn, 'Bảo lãnh tạm ứng', '150.000.000', 'BL-E2E-01', 'Vietcombank', '30/06/2027'], [cn, 'Bảo lãnh lạ', '1', 'BL-X', '', '30/06/2027']];
  r = await run(adm, 'Guarantees', grows, 'true', true); ok('bảo lãnh – nhập 1, lỗi 1 (loại lạ)', r.badges[0] === 1 && r.badges[2] === 1, r.badges);
  r = await run(adm, 'Guarantees', grows, 'true', true); ok('bảo lãnh – nhập lại: bỏ qua', r.badges[0] === 0 && r.badges[1] === 1, r.badges);
  await adm.goto(cdet); const gb = await adm.locator('body').innerText();
  ok('chi tiết hợp đồng hiện bảo lãnh tạm ứng (số, ngân hàng)', gb.includes('BL-E2E-01') && gb.includes('Vietcombank'), gb.slice(0, 120));
  // điều khoản phạt chi tiết
  r = await run(adm, 'Clauses', [['Số hợp đồng', 'Tiêu đề điều khoản', 'Nội dung'], [cn, 'Phạt vi phạm chất lượng E2E', 'Hàng không đạt phải đổi trong 7 ngày; quá hạn phạt 0,5% giá trị lô mỗi ngày, tối đa 8%.'], [cn, 'Phạt vi phạm chất lượng E2E', 'trùng tiêu đề']], 'true', true);
  ok('điều khoản – nhập 1, trùng tiêu đề bị bỏ qua / lỗi', r.badges[0] === 1, r.badges);
  await adm.goto(cdet.replace('/Details/', '/Manage/')); ok('màn quản lý hợp đồng hiện điều khoản phạt', (await adm.locator('body').innerText()).includes('Phạt vi phạm chất lượng E2E'));
  // công thức điều chỉnh giá: 0,4 + 0,3 hợp lệ, +0,5 vượt 1
  const fh = ['Số hợp đồng', 'Thành phần', 'Tỷ trọng (0–1)', 'Chỉ số gốc'];
  r = await run(adm, 'PriceFormula', [fh, [cn, 'Vật liệu E2E', '0.4', '100'], [cn, 'Nhân công E2E', '0.3', '100'], [cn, 'Máy E2E', '0.5', '100']], 'true', true);
  ok('công thức – nhập 2 thành phần, thành phần vượt tổng 1 bị lỗi', r.badges[0] === 2 && r.badges[2] === 1, r.badges);
  // kỳ điều chỉnh: hệ số = 0,3 + 0,4×1,12 + 0,3×1,05 = 1,063 → 200.000.000 × 0,063 = 12.600.000; chỉ Giám đốc được nhập
  await buyer.goto(B + '/DataImport'); ok('người mua hàng không thấy ô nhập kỳ điều chỉnh giá', (await buyer.locator('form:has(input[name=kind][value="PriceAdjustments"])').count()) === 0);
  const ah = ['Số hợp đồng', 'Kỳ điều chỉnh', 'Giá trị kỳ (trước VAT)', 'Chỉ số kỳ'];
  const arows = [ah, [cn, 'Quý 1 E2E', '200.000.000', 'Vật liệu E2E=112; Nhân công E2E=105'], [cn, 'Quý 2 E2E', '1', 'Vật liệu E2E=112']];
  r = await run(adm, 'PriceAdjustments', arows, 'false', false); ok('kỳ điều chỉnh – kiểm tra: 1 hợp lệ (có hệ số), 1 lỗi (thiếu chỉ số nhân công)', r.badges[0] === 1 && r.badges[2] === 1 && r.text.includes('Thiếu chỉ số'), r.badges + ' ' + r.text.slice(0, 200));
  r = await run(adm, 'PriceAdjustments', arows, 'true', true);
  await adm.goto(cdet.replace('/Details/', '/PriceAdjustment/')); const ab = await adm.locator('body').innerText();
  ok('kỳ điều chỉnh đã vào hệ thống: hệ số 1,063 và tiền điều chỉnh 12.600.000, chờ duyệt', ab.includes('Quý 1 E2E') && ab.includes('12.600.000') && /1[.,]063/.test(ab), ab.slice(0, 300));
  r = await run(adm, 'PriceAdjustments', arows, 'true', true); ok('nhập lại kỳ điều chỉnh: không nhân đôi', r.badges[0] === 0 && r.badges[1] === 1, r.badges);
  // nghĩa vụ / KPI / kết quả đo / nghiệm thu dịch vụ
  const oh = ['Số hợp đồng', 'Nghĩa vụ', 'Bên thực hiện', 'Hạn', 'Lặp lại (tháng)', 'Người phụ trách (tên đăng nhập)'];
  r = await run(adm, 'Obligations', [oh, [cn, 'Nghĩa vụ E2E nộp báo cáo', 'Nhà cung cấp', '30/09/2027', '3', 'buyer'], [cn, 'Nghĩa vụ E2E sai người', '', '30/09/2027', '', 'khong.co.nguoi.nay'], [cn + 'L', 'Nghĩa vụ hợp đồng đã đóng', '', '30/09/2027', '', '']], 'true', true);
  ok('nghĩa vụ – nhập 1; lỗi người phụ trách và hợp đồng đã thanh lý', r.badges[0] === 1 && r.badges[2] === 2 && r.text.includes('đã thanh lý'), r.badges + ' ' + r.text.slice(0, 220));
  r = await run(adm, 'Kpis', [['Số hợp đồng', 'Chỉ tiêu', 'Đơn vị', 'Mục tiêu', 'Càng cao càng tốt', 'Phạt mỗi kỳ không đạt (%)'], [cn, 'KPI E2E giao đúng hạn', '%', '95', 'Có', '0.5']], 'true', true);
  ok('KPI – nhập 1 chỉ tiêu', r.badges[0] === 1, r.badges);
  r = await run(adm, 'KpiReadings', [['Số hợp đồng', 'Chỉ tiêu', 'Kỳ đo', 'Kết quả'], [cn, 'KPI E2E giao đúng hạn', '2026-10', '92'], [cn, 'KPI không có', '2026-10', '1']], 'true', true);
  ok('kết quả đo KPI – nhập 1, lỗi 1 (chỉ tiêu chưa có)', r.badges[0] === 1 && r.badges[2] === 1, r.badges);
  await adm.goto(cdet.replace('/Details/', '/Manage/')); const mb = await adm.locator('body').innerText();
  ok('màn quản lý hợp đồng hiện nghĩa vụ, KPI và kết quả đo', mb.includes('Nghĩa vụ E2E nộp báo cáo') && mb.includes('KPI E2E giao đúng hạn') && mb.includes('2026-10'), mb.slice(0, 160));
  const sn = 'E2E-NT-' + stamp; const seh = ['Số biên bản', 'Số hợp đồng', 'Kỳ từ ngày', 'Kỳ đến ngày', 'Tiêu đề', 'Đợt thanh toán', 'Mô tả hạng mục', 'Số lượng', 'Đơn giá', 'Đạt yêu cầu'];
  const srows = [seh, [sn, cn, '01/10/2027', '31/10/2027', 'Nghiệm thu E2E tháng 10', 'Đợt tạm ứng E2E', 'Bảo trì mạng', '1', '12.000.000', 'Có'], [sn, cn, '01/10/2027', '31/10/2027', 'Nghiệm thu E2E tháng 10', 'Đợt tạm ứng E2E', 'Thay thiết bị lỗi', '2', '500.000', 'Không'],
    [sn + 'B', cn, '01/10/2027', '31/10/2027', 'Biên bản lỗi', 'Đợt không có', 'x', '1', '1', '']];
  r = await run(adm, 'ServiceEntries', srows, 'true', true);
  ok('nghiệm thu – nhập 1 biên bản (2 dòng), biên bản có đợt không tồn tại bị lỗi', r.badges[0] === 2 && r.badges[2] === 1, r.badges);
  await adm.goto(B + '/ServiceEntries?keyword=' + sn); const sb = await adm.locator('body').innerText();
  ok('biên bản nghiệm thu đã xác nhận, giá trị chỉ tính dòng đạt (12.000.000)', sb.includes(sn) && sb.includes('12.000.000') && !sb.includes(sn + 'B'), sb.slice(0, 200));
  r = await run(adm, 'ServiceEntries', srows, 'true', true); ok('nhập lại nghiệm thu: không nhân đôi', r.badges[0] === 0 && r.badges[1] === 2, r.badges);
  await buyer.goto(B + '/DataImport'); ok('người mua hàng không thấy ô nhập nghiệm thu dịch vụ nhưng thấy nghĩa vụ / KPI', (await buyer.locator('form:has(input[name=kind][value="ServiceEntries"])').count()) === 0 && (await buyer.locator('form:has(input[name=kind][value="Obligations"])').count()) === 1 && (await buyer.locator('form:has(input[name=kind][value="Kpis"])').count()) === 1);
  // đơn hàng 2 dòng + 1 PO lỗi
  const pn = 'E2E-PO-' + stamp;
  const ph = ['Số PO', 'Mã số thuế NCC', 'Ngày đặt', 'Ngày giao', 'Mã hàng', 'Diễn giải', 'Số lượng đặt', 'Đơn giá (trước VAT)', 'Số lượng đã nhận'];
  const prows = [ph, [pn, TAX, '10/11/2026', '30/12/2026', ITEM, 'Màn hình E2E', '10', '3000000', '4'], [pn, TAX, '10/11/2026', '30/12/2026', '', 'Dây cáp E2E', '5', '100000', ''],
    [pn + 'B', TAX, '10/11/2026', '30/12/2026', '', 'Hàng A', '2', '1000', ''], [pn + 'B', TAX, '10/11/2026', '30/12/2026', '', 'Hàng B', 'x', '1000', '']];
  r = await run(adm, 'Pos', prows, 'false', false); ok('PO – kiểm tra: PO1 hợp lệ (2 dòng), PO2 lỗi nguyên PO', r.badges[0] === 2 && r.badges[2] === 2, r.badges);
  r = await run(adm, 'Pos', prows, 'true', false); await adm.goto(B + '/PurchaseOrders?keyword=' + pn); ok('còn lỗi, không bỏ qua → không ghi PO nào', !(await adm.content()).includes(pn + 'B') && !(await adm.content()).includes('>' + pn + '<'), '');
  r = await run(adm, 'Pos', prows, 'true', true); await adm.goto(B + '/PurchaseOrders?keyword=' + pn);
  const html = await adm.content(); ok('PO1 vào hệ thống, PO2 không', html.includes(pn) && !html.includes(pn + 'B'));
  await adm.locator('a', { hasText: pn }).first().click(); await adm.waitForLoadState();
  const body = await adm.locator('body').innerText();
  ok('PO có 2 dòng, tổng đúng (10×3.000.000 + 5×100.000 = 30.500.000) và trạng thái nhận một phần', body.includes('Màn hình E2E') && body.includes('Dây cáp E2E') && body.includes('30.500.000') && /nhận một phần|Nhận một phần|đã nhận một phần/i.test(body), body.slice(0, 300));
  // tồn kho đầu kỳ
  const sh = ['Mã hàng', 'Tồn đầu kỳ', 'Theo dõi từ ngày', 'Điểm đặt hàng lại'];
  r = await run(buyer, 'Stock', [sh, [ITEM, '250', '01/01/2027', '100'], ['KHONG-CO-' + stamp, '5', '', '']], 'true', true);
  ok('tồn kho: nhập 1, lỗi 1 (mặt hàng chưa có)', r.badges[0] === 1 && r.badges[2] === 1, r.badges);
  await buyer.goto(B + '/Inventory'); ok('mặt hàng hiện trong màn Tồn kho', (await buyer.content()).includes(ITEM));
  r = await run(buyer, 'Stock', [sh, [ITEM, '999', '', '']], 'true', true); ok('nhập lại tồn kho: bỏ qua, không ghi đè', r.badges[0] === 0 && r.badges[1] === 1, r.badges);
  // hàng hóa kèm mã vạch (cleanup.sql xóa mặt hàng E2E-*)
  const ih = ['Mã hàng', 'Tên hàng', 'Nhóm', 'ĐVT', 'Mã vạch'], bc = '0' + stamp + '123';
  const irows = [ih, ['E2E-IB-' + stamp, 'Hàng nhập mã vạch E2E', 'VPP', 'Cái', bc], ['E2E-IB2-' + stamp, 'Hàng trùng mã vạch E2E', 'VPP', 'Cái', bc]];
  let ir = await run(adm, 'Items', irows, 'true', true); ok('hàng hóa – nhập 1, mã vạch trùng trong file bị lỗi', ir.badges[0] === 1 && ir.badges[2] === 1, ir.badges + ' ' + ir.text);
  await adm.goto(B + '/Items?keyword=E2E-IB-' + stamp); ok('mã vạch lưu đúng, giữ số 0 đầu', (await adm.content()).includes(bc), bc);
  ir = await run(adm, 'Items', [ih, ['E2E-IB3-' + stamp, 'Hàng mã vạch đã gán E2E', 'VPP', 'Cái', bc]], 'false', false); ok('mã vạch đã gán cho mặt hàng khác bị lỗi', ir.badges[0] === 0 && ir.badges[2] === 1, ir.badges + ' ' + ir.text);
  await br.close(); process.exit(res.every(x => x) ? 0 : 1);
})();

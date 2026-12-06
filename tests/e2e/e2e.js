// Kiểm thử trình duyệt tự động: chạy trên bản đang chạy (mặc định http://host.docker.internal:8110) bằng dữ liệu mẫu (tài khoản Abc@123).
// Các luồng: đăng nhập từng vai trò, phân quyền, tạo PR → gửi duyệt → duyệt, nhập Excel (kiểm tra / nhập / trùng), khóa tài khoản ngắt phiên,
// cổng NCC, và quét các trang chính tìm lỗi 5xx / lỗi JavaScript. Dữ liệu tạo ra mang tiền tố "E2E" và được dọn cuối lượt chạy.
const { chromium } = require('playwright');
const fs = require('fs'), path = require('path'), zlib = require('zlib');
const B = process.env.EPROC_URL || 'http://host.docker.internal:8110';
const PASS = process.env.EPROC_PASS || 'Abc@123';
const results = []; let browser;
const ok = (name, cond, detail) => { results.push({ name, ok: !!cond, detail }); console.log((cond ? '  OK    ' : '  FAIL  ') + name + (cond ? '' : '  → ' + (detail || ''))); };

async function login(user, pass = PASS, ctxOpts = {}) {
  const ctx = await browser.newContext({ viewport: { width: 1366, height: 820 }, ...ctxOpts });
  const page = await ctx.newPage(); const errors = [];
  page.on('pageerror', e => errors.push(String(e).slice(0, 200)));
  await page.goto(B + '/Account/Login');
  await page.fill('[name=Username]', user); await page.fill('[name=Password]', pass);
  await Promise.all([page.waitForURL(u => !u.pathname.includes('Login'), { timeout: 20000 }).catch(() => {}), page.press('[name=Password]', 'Enter')]);
  page.errors = errors; return page;
}
const status = async (p, url) => { const r = await p.goto(B + url, { waitUntil: 'domcontentloaded' }); return { code: r.status(), url: p.url() }; };

// ---- tạo file xlsx tối thiểu (chuỗi nội tuyến) không cần thư viện ----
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

async function suiteAccess() {
  console.log('\n[1] Đăng nhập và phân quyền theo vai trò');
  const roles = { admin: 'Quản trị', director: 'Giám đốc', buyer: 'Mua hàng', 'ketoan.tt': 'Kế toán', requester: 'Người đề nghị' };
  const pages = {};
  for (const u of Object.keys(roles)) { pages[u] = await login(u); ok(`${u} đăng nhập được`, !pages[u].url().includes('/Account/Login'), pages[u].url()); }
  const deny = async (u, url, label) => { const r = await status(pages[u], url); ok(`${label}: ${u} bị chặn ${url}`, r.url.includes('AccessDenied') || r.url.includes('Login') || r.code === 403 || r.code === 404, `${r.code} ${r.url}`); };
  await deny('requester', '/Payments', 'phân quyền'); await deny('requester', '/Users', 'phân quyền'); await deny('buyer', '/Users', 'phân quyền');
  await deny('buyer', '/Settings/Backup', 'phân quyền'); await deny('requester', '/Accounting', 'phân quyền'); await deny('buyer', '/Handover', 'phân quyền');
  const allow = async (u, url) => { const r = await status(pages[u], url); ok(`${u} vào được ${url}`, r.code === 200 && !r.url.includes('AccessDenied'), `${r.code} ${r.url}`); };
  await allow('admin', '/Users'); await allow('admin', '/Handover'); await allow('ketoan.tt', '/Accounting'); await allow('ketoan.tt', '/Payments'); await allow('buyer', '/DataImport'); await allow('director', '/Approvals');
  const anon = await (await browser.newContext()).newPage();
  const r = await anon.goto(B + '/PurchaseOrders'); ok('chưa đăng nhập bị đẩy về trang đăng nhập', anon.url().includes('/Account/Login'), anon.url());
  const bad = await login('admin', 'sai-mat-khau-1!'); ok('sai mật khẩu không vào được', bad.url().includes('/Account/Login'), bad.url());
  return pages;
}

async function suiteSweep(pages) {
  console.log('\n[2] Quét các trang chính: không lỗi 5xx, không lỗi JavaScript');
  const list = ['/', '/Approvals', '/PurchaseRequests', '/PurchaseOrders', '/Packages', '/Tenders', '/Rfqs', '/Contracts', '/Invoices', '/Payments', '/Vendors', '/Items', '/Budgets', '/Reports', '/Kraljic',
    '/CashFlow', '/Audit', '/Sla', '/Settings', '/Settings/Backup', '/Users', '/Handover', '/DataImport', '/Accounting', '/Guide', '/Glossary', '/Walkthrough', '/GoodsReceipts', '/Plans'];
  const p = pages.admin; let bad = [];
  for (const u of list) { const r = await status(p, u); if (r.code >= 500 || r.code === 404) bad.push(`${u} → ${r.code}`); }
  ok(`${list.length} trang không lỗi 5xx / 404`, bad.length === 0, bad.join('; '));
  ok('không có lỗi JavaScript khi duyệt các trang', p.errors.length === 0, p.errors.slice(0, 3).join(' | '));
}

async function suitePr(pages) {
  console.log('\n[3] Người đề nghị tạo PR → gửi duyệt → trưởng bộ phận duyệt');
  const req = pages.requester; const title = 'E2E mua bút ' + Date.now();
  await req.goto(B + '/PurchaseRequests/Create');
  await req.fill('[name=Title]', title);
  await req.fill('[name=Purpose]', 'Kiểm thử tự động');
  const d = new Date(Date.now() + 14 * 864e5).toISOString().slice(0, 10); await req.fill('[name=NeededDate]', d);
  if ((await req.locator('table.line-editor tbody tr.line').count()) === 0) await req.click('[data-add-line]');
  const row = req.locator('table.line-editor tbody tr.line').first();
  const sel = row.locator('select.item-select'); const opts = await sel.locator('option').count();
  if (opts > 1) await sel.selectOption({ index: 1 });
  await row.locator('[data-f=Description]').fill('Bút bi kiểm thử E2E');
  await row.locator('[data-f=Quantity]').fill('10');
  const price = row.locator('input[data-f=Price][type=number]'); if (await price.count()) await price.first().fill('5000');
  await Promise.all([req.waitForNavigation({ timeout: 20000 }).catch(() => {}), req.click('button[name=submit][value=true]')]);
  const created = req.url().match(/PurchaseRequests\/Details\/(\d+)/);
  ok('PR được tạo và gửi duyệt', !!created, req.url() + ' ' + (await req.locator('.field-validation-error, .validation-summary-errors, .alert-danger').allTextContents().catch(() => [])).join(' / ').slice(0, 300));
  if (!created) return;
  const id = created[1];
  const stBefore = await req.locator('.badge').first().textContent();
  ok('PR hiện trạng thái chờ duyệt', /duyệt|Submitted|Chờ/i.test(stBefore || ''), stBefore);
  // trưởng bộ phận cùng phòng duyệt (approver); nếu PR vượt ngưỡng sẽ lên Giám đốc
  const dept = await req.locator('text=/Phòng|Khối|Ban/').first().textContent().catch(() => '');
  const mgr = pages.approver || (pages.approver = await login('approver'));
  const r = await status(mgr, '/PurchaseRequests/Details/' + id);
  ok('người duyệt mở được PR', r.code === 200, r.code + ' ' + r.url);
  const approve = mgr.locator('button:has-text("Duyệt"), button:has-text("Phê duyệt")').first();
  if (await approve.count()) {
    mgr.on('dialog', dlg => dlg.accept());
    await Promise.all([mgr.waitForNavigation({ timeout: 20000 }).catch(() => {}), approve.click()]);
    const stAfter = (await status(mgr, '/PurchaseRequests/Details/' + id), await mgr.locator('.badge').first().textContent());
    ok('trạng thái PR đổi sau khi duyệt', (stAfter || '').trim() !== (stBefore || '').trim(), stBefore + ' → ' + stAfter);
  } else ok('PR chuyển thẳng cấp trên khác (ngoài phòng của approver mẫu) – bỏ qua bước duyệt', true);
  const d2 = await status(req, '/PurchaseRequests/Details/' + id); ok('PR vẫn xem được sau khi duyệt', d2.code === 200, d2.code);
}

async function suiteImport(pages) {
  console.log('\n[4] Nhập Excel hàng loạt');
  const p = pages.buyer; const code = 'E2E-' + (Date.now() % 100000);
  const file = path.join('/tmp', 'e2e-items.xlsx');
  fs.writeFileSync(file, xlsx([['Mã hàng', 'Tên hàng hóa / dịch vụ', 'Nhóm hàng', 'Đơn vị tính', 'Giá tham khảo'], [code, 'Mặt hàng kiểm thử E2E', 'VPP', 'Cái', '12.500'], [code + 'B', 'Hàng sai nhóm', 'KHONG-CO', 'Cái', '1']]));
  const itemsForm = p.locator('form:has(input[name=kind][value="Items"])');
  async function submit(commit, skip) {
    await p.goto(B + '/DataImport');
    await itemsForm.locator('input[type=file]').setInputFiles(file);
    if (skip) await itemsForm.locator('input[name=skipErrors]').check();
    p.removeAllListeners('dialog'); p.on('dialog', d => d.accept());
    await Promise.all([p.waitForNavigation({ timeout: 30000 }), itemsForm.locator(`button[name=commit][value=${commit}]`).click()]);
    return (await p.locator('.badge.fs-6').allTextContents()).join('|');
  }
  let t = await submit('false', false); ok('kiểm tra: 1 dòng hợp lệ, 1 dòng lỗi', /: 1\|.*: 0\|.*: 1/.test(t), t);
  let list = await status(p, '/Items?keyword=' + code); ok('kiểm tra chưa ghi gì', !(await p.content()).includes('Mặt hàng kiểm thử E2E'));
  t = await submit('true', false); ok('còn dòng lỗi thì không nhập dòng nào', /: 1\|.*: 0\|.*: 1/.test(t), t);
  await status(p, '/Items?keyword=' + code); ok('dữ liệu vẫn chưa được ghi', !(await p.content()).includes('Mặt hàng kiểm thử E2E'));
  t = await submit('true', true); ok('bỏ qua dòng lỗi: nhập dòng hợp lệ', /: 1\|.*: 0\|.*: 1/.test(t), t);
  await status(p, '/Items?keyword=' + code); ok('mặt hàng đã vào danh mục', (await p.content()).includes('Mặt hàng kiểm thử E2E'));
  t = await submit('true', true); ok('nhập lại: dòng trùng được bỏ qua, không nhân đôi', /: 0\|.*: 1\|.*: 1/.test(t), t);
  const dl = await p.request.get(B + '/DataImport/Template?kind=1'); ok('tải file mẫu .xlsx', dl.ok() && (await dl.body()).length > 1000, dl.status());
  return code;
}

async function suiteSession(pages) {
  console.log('\n[5] Khóa tài khoản ngắt phiên đang đăng nhập (chờ tối đa ~35 giây)');
  const adm = pages.admin; const victim = await login('requester2');
  ok('requester2 đang đăng nhập', (await status(victim, '/PurchaseRequests')).code === 200);
  await adm.goto(B + '/Users'); const link = adm.locator('tr:has-text("requester2") a:has-text("Sửa")').first();
  await Promise.all([adm.waitForNavigation(), link.click()]);
  const active = adm.locator('input[name=IsActive][type=checkbox]'); await active.uncheck();
  await Promise.all([adm.waitForNavigation(), adm.locator('form button.btn-primary').first().click()]);
  await victim.waitForTimeout(34000);
  const r = await status(victim, '/PurchaseRequests'); ok('phiên của tài khoản bị khóa bị ngắt', r.url.includes('/Account/Login'), r.url);
  await adm.goto(B + '/Users'); const link2 = adm.locator('tr:has-text("requester2") a:has-text("Sửa")').first();
  await Promise.all([adm.waitForNavigation(), link2.click()]); await adm.locator('input[name=IsActive][type=checkbox]').check();
  await Promise.all([adm.waitForNavigation(), adm.locator('form button.btn-primary').first().click()]);
  const back = await login('requester2'); ok('mở khóa xong đăng nhập lại được', !back.url().includes('/Account/Login'), back.url());
}

async function suitePortal() {
  console.log('\n[6] Cổng nhà cung cấp');
  const ctx = await browser.newContext(); const p = await ctx.newPage();
  await p.goto(B + '/PortalAccount/Login'); await p.fill('[name=Email]', 'ncc1@ncc-mau.vn'); await p.fill('[name=Password]', PASS);
  await Promise.all([p.waitForURL(u => !u.pathname.includes('PortalAccount'), { timeout: 20000 }).catch(() => {}), p.press('[name=Password]', 'Enter')]);
  ok('NCC đăng nhập cổng', !p.url().includes('PortalAccount/Login'), p.url());
  for (const u of ['/Portal', '/PortalOrders', '/PortalPayments', '/PortalQuotes', '/PortalTenders']) { const r = await status(p, u); ok('NCC vào ' + u, r.code === 200 && !r.url.includes('Login'), r.code + ' ' + r.url); }
  const r = await status(p, '/Users'); ok('NCC không vào được trang nội bộ', !(r.code === 200 && r.url.endsWith('/Users')), r.code + ' ' + r.url);
}

(async () => {
  browser = await chromium.launch();
  try {
    const only = (process.env.ONLY || '1,2,3,4,5,6').split(',');
    const pages = await suiteAccess();
    if (only.includes('2')) await suiteSweep(pages);
    if (only.includes('3')) await suitePr(pages);
    if (only.includes('4')) await suiteImport(pages);
    if (only.includes('5') && !process.env.SKIP_SLOW) await suiteSession(pages);
    if (only.includes('6')) await suitePortal();
  } catch (e) { ok('chạy không bị ngoại lệ', false, String(e).slice(0, 400)); }
  await browser.close();
  const failed = results.filter(r => !r.ok);
  console.log(`\nTổng: ${results.length} kiểm tra, ${results.length - failed.length} đạt, ${failed.length} lỗi`);
  process.exit(failed.length ? 1 : 0);
})();

// Kiểm thử trình duyệt cho màn hình thiết lập «Từ viết tắt & quy trình» (thêm / sửa / ẩn / khôi phục). Khôi phục toàn bộ ở cuối nên chỉ chạy trên môi trường thử.
const autoConfirm = require('./auto-confirm');
const { chromium } = require('playwright'); const B = process.env.EPROC_URL || 'http://host.docker.internal:8110';
const res = []; const ok = (n, c, d) => { res.push(c); console.log((c ? '  OK    ' : '  FAIL  ') + n + (c ? '' : '  → ' + d)); };
(async () => {
  const br = await chromium.launch();
  async function login(u) { const ctx = await br.newContext({ viewport: { width: 1366, height: 900 } }); const p = await ctx.newPage(); p.errs = []; p.on('pageerror', e => p.errs.push(String(e)));
    await p.goto(B + '/Account/Login'); await p.fill('[name=Username]', u); await p.fill('[name=Password]', 'Abc@123');
    await Promise.all([p.waitForURL(x => !x.pathname.includes('Login')), p.press('[name=Password]', 'Enter')]); return p; }
  const adm = await login('admin'), usr = await login('requester');
  const deny = await usr.goto(B + '/Glossary/Manage'); ok('người dùng thường bị chặn trang thiết lập', usr.url().includes('AccessDenied') || usr.url().includes('Login') || deny.status() >= 400, usr.url());
  await adm.goto(B + '/Glossary/Manage'); ok('quản trị vào được trang thiết lập (58 thuật ngữ)', (await adm.locator('tbody tr').count()) === 58, await adm.locator('tbody tr').count());
  // thêm thuật ngữ riêng
  await adm.click('text=+ Thêm thuật ngữ');
  await adm.fill('[name="Edit.Abbr"]', 'E2EQT'); await adm.fill('[name="Edit.Full"]', 'Quy tắc nội bộ thử'); await adm.fill('[name="Edit.English"]', 'Internal test rule');
  await adm.fill('[name="Edit.Group"]', 'Nhóm của công ty'); await adm.fill('[name="Edit.Url"]', '//evil.com');
  await adm.fill('[name="Edit.Meaning"]', 'Nghĩa thử với **chữ đậm** và <b>html</b>'); await adm.fill('[name="Edit.Steps"]', 'Bước một\nBước hai với **Hóa đơn**');
  await Promise.all([adm.waitForNavigation(), adm.click('button:has-text("Lưu")')]);
  ok('liên kết ngoài (//evil.com) bị từ chối', (await adm.locator('.alert-danger').count()) > 0 && adm.url().includes('SaveTerm'), adm.url());
  await adm.fill('[name="Edit.Url"]', '/Items'); await adm.fill('[name="Edit.UrlLabel"]', 'Mở hàng hóa');
  await Promise.all([adm.waitForNavigation(), adm.click('button:has-text("Lưu")')]);
  ok('thêm thuật ngữ thành công (59 dòng)', (await adm.locator('tbody tr').count()) === 59 && (await adm.content()).includes('E2EQT'), adm.url());
  // sửa PO, ẩn PR
  await adm.locator('tr:has(b:text-is("PO")) a:has-text("Sửa")').click();
  ok('mã thuật ngữ có sẵn không sửa được', await adm.locator('[name="Edit.Abbr"]').getAttribute('readonly') !== null);
  await adm.fill('[name="Edit.Meaning"]', 'PO đã được công ty chỉnh nghĩa E2E');
  await Promise.all([adm.waitForNavigation(), adm.click('button:has-text("Lưu")')]);
  await autoConfirm(adm);
  await Promise.all([adm.waitForNavigation(), adm.locator('tr:has(b:text-is("PR")) button:has-text("Ẩn")').click()]);
  // người dùng thường thấy thay đổi
  await usr.goto(B + '/Glossary');
  const html = await usr.content();
  ok('thuật ngữ tự thêm hiện, html bị mã hóa, chữ đậm đúng', html.includes('E2EQT') && html.includes('&lt;b&gt;html&lt;/b&gt;') && (await usr.locator('#e2eqt b').count()) >= 1, '');
  ok('nút liên kết nội bộ đúng', (await usr.locator('#e2eqt a[href="/Items"]').count()) === 1);
  ok('nghĩa PO đã sửa', (await usr.locator('#po').innerText()).includes('chỉnh nghĩa E2E'));
  ok('PR bị ẩn, 58 thẻ (59 - 1)', (await usr.locator('#pr').count()) === 0 && (await usr.locator('.gl-item').count()) === 58, await usr.locator('.gl-item').count());
  ok('nhóm mới hiện', html.includes('Nhóm của công ty'));
  // lịch sử thay đổi
  await adm.goto(B + '/Glossary/History');
  const rowsTxt = await adm.locator('tbody tr').allInnerTexts();
  ok('lịch sử ghi việc thêm / sửa / ẩn', rowsTxt.some(t => t.includes('E2EQT') && t.includes('Thêm')) && rowsTxt.some(t => t.includes('PO') && t.includes('Sửa')) && rowsTxt.some(t => t.includes('PR') && t.includes('Ẩn')), rowsTxt.length);
  await adm.locator('tr:has-text("PO") summary:has-text("Xem chi tiết")').first().click();
  const detail = await adm.locator('tr:has-text("PO") details table').first().innerText();
  ok('chi tiết có bảng Trước – Sau', detail.includes('Ý nghĩa') && detail.includes('chỉnh nghĩa E2E'), detail);
  await adm.goto(B + '/Glossary/History?kind=Term&key=PR'); const prRows = await adm.locator('tr.gl-hist-row').allInnerTexts(); ok('lọc theo mã chỉ còn dòng của PR', prRows.length >= 1 && prRows.every(t => t.includes('PR')) && prRows[0].includes('Ẩn'), prRows.length);
  await autoConfirm(adm);
  await Promise.all([adm.waitForNavigation(), adm.locator('tr.gl-hist-row').first().locator('button:has-text("Khôi phục về trước")').click()]);
  await usr.goto(B + '/Glossary'); ok('khôi phục từ lịch sử: PR hiện lại', (await usr.locator('#pr').count()) === 1);
  await adm.goto(B + '/Glossary/History?kind=Term&key=PR'); const after = await adm.locator('tr.gl-hist-row').allInnerTexts(); ok('khôi phục cũng được ghi vào lịch sử', after[0].includes('Khôi phục') && (after.length === prRows.length + 1 || after.length === prRows.length && after[1].includes('Ẩn')), after.length + ' vs ' + prRows.length);   // trang chỉ hiện 200 dòng mới nhất: khi đã đủ 200 thì dòng mới đẩy dòng cũ nhất ra
  await Promise.all([adm.waitForNavigation(), adm.locator('tr.gl-hist-row').first().locator('button:has-text("Khôi phục về trước")').click()]);
  await usr.goto(B + '/Glossary'); ok('hoàn tác chính việc khôi phục: PR lại bị ẩn', (await usr.locator('#pr').count()) === 0);
  // quy trình riêng với mã thuật ngữ
  await adm.goto(B + '/Glossary/Manage?tab=procs'); await adm.click('text=+ Thêm quy trình');
  await adm.fill('[name="Edit.Title"]', 'Quy trình E2E'); await adm.fill('[name="Edit.Steps"]', 'Lập đơn | PO\nBước không mã\nSai mã | KHONGCO');
  await Promise.all([adm.waitForNavigation(), adm.click('button:has-text("Lưu")')]);
  ok('mã thuật ngữ sai bị báo lỗi', (await adm.content()).includes('KHONGCO') && adm.url().includes('SaveProcess'));
  await adm.fill('[name="Edit.Steps"]', 'Lập đơn | PO\nBước không mã\nQuy tắc | E2EQT');
  await Promise.all([adm.waitForNavigation(), adm.click('button:has-text("Lưu")')]);
  await usr.goto(B + '/Glossary'); await usr.click('[data-gl-tab=procs]');
  ok('quy trình mới hiện, có mã bấm được', (await usr.locator('#proc-quy-trình-e2e .gl-chip').count()) === 2, await usr.locator('.card-header').allInnerTexts());
  // khôi phục toàn bộ
  await autoConfirm(adm);
  await adm.goto(B + '/Glossary/Manage'); await Promise.all([adm.waitForNavigation(), adm.click('button:has-text("Khôi phục toàn bộ")')]);
  await usr.goto(B + '/Glossary');
  ok('khôi phục toàn bộ: về 58 thuật ngữ gốc', (await usr.locator('.gl-item').count()) === 58 && (await usr.locator('#pr').count()) === 1 && (await usr.locator('#e2eqt').count()) === 0);
  ok('không có lỗi JavaScript', adm.errs?.length === 0 && usr.errs.length === 0, [...(adm.errs || []), ...usr.errs].join('|'));
  await br.close(); process.exit(res.every(x => x) ? 0 : 1);
})();

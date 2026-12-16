// Tìm kiếm toàn cục, email NCC, báo cáo gửi email, kho nhiều điểm + kiểm kê (giao diện web). cleanup.sql dọn kho E2E-WH.
const { chromium } = require('playwright'); const autoConfirm = require('./auto-confirm'); const B = process.env.EPROC_URL || 'http://host.docker.internal:8110';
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
  ok('không có lỗi JavaScript', errs.length === 0, errs.join(' | '));
  await br.close();
  console.log(res.every(Boolean) ? '\nops: TẤT CẢ ĐẠT' : '\nops: CÓ LỖI'); process.exit(res.every(Boolean) ? 0 : 1);
})();

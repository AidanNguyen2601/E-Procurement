// Tiêu chí mẫu theo lĩnh vực, tiến độ từng bước gói thầu, trường tùy biến (giao diện web). cleanup.sql dọn trường "E2E" và ghi chú bước "E2E".
const { chromium } = require('playwright'); const autoConfirm = require('./auto-confirm'); const B = process.env.EPROC_URL || 'http://host.docker.internal:8110';
const res = []; const ok = (n, c, d) => { res.push(c); console.log((c ? '  OK    ' : '  FAIL  ') + n + (c ? '' : '  → ' + d)); };
(async () => {
  const br = await chromium.launch(); const errs = [];
  const login = async u => {
    const p = await (await br.newContext({ viewport: { width: 1366, height: 800 } })).newPage(); p.on('pageerror', e => errs.push(String(e)));
    await p.goto(B + '/Account/Login'); await p.fill('[name=Username]', u); await p.fill('[name=Password]', 'Abc@123');
    await Promise.all([p.waitForURL(x => !x.pathname.includes('Login')), p.press('[name=Password]', 'Enter')]); await autoConfirm(p); return p;
  };
  const go = async (p, action) => { await Promise.all([p.waitForLoadState('load'), p.waitForNavigation(), action()]); };
  const admin = await login('admin'), buyer = await login('buyer');

  // ---------------------------------------------------------------- tiêu chí mẫu theo lĩnh vực
  await buyer.goto(B + '/CriteriaSets?group=tender&field=' + encodeURIComponent('Xây lắp'));
  const crit = await buyer.locator('.card-header').allInnerTexts();
  ok('lọc bộ tiêu chí theo lĩnh vực Xây lắp', crit.some(t => t.includes('Kỹ thuật – Xây lắp')) && !crit.some(t => t.includes('Kỹ thuật – Hàng hóa')), crit.join(' | '));
  ok('có bộ tiêu chí tài chính', crit.some(t => t.includes('Đánh giá HSDT – tài chính')), crit.join(' | '));
  const pick = await (await buyer.request.get(B + '/CriteriaSets/Pick?kinds=TenderTechnical&fields=' + encodeURIComponent('Xây lắp'))).json();
  ok('danh sách chèn xếp bộ đúng lĩnh vực lên đầu', pick.length > 1 && pick[0].match === 0 && pick[0].fields.includes('Xây lắp') && pick[pick.length - 1].match >= pick[0].match, JSON.stringify(pick.map(s => [s.name, s.match])));

  // ---------------------------------------------------------------- trường tùy biến (nhà cung cấp)
  await admin.goto(B + '/CustomFields/Create?target=Vendor');
  await admin.fill('[name=Label]', 'Hạng NCC E2E'); await admin.selectOption('[name=Type]', '5');
  await admin.fill('[name=Options]', 'A\nB'); await admin.check('[name=IsRequired]'); await admin.check('[name=ShowInList]');
  await go(admin, () => admin.locator('form button.btn-primary').click());
  ok('quản trị thêm trường tùy biến', (await admin.locator('tbody').innerText()).includes('Hạng NCC E2E'), admin.url());
  await buyer.goto(B + '/Vendors');
  // NCC đã có nhóm hàng (form NCC bắt buộc chọn ít nhất một nhóm)
  let vid = null;
  for (const href of (await buyer.locator('a[href*="/Vendors/Details/"]').evaluateAll(as => as.map(a => a.getAttribute('href')))).slice(0, 15)) {
    const id = href.split('/').pop(); await buyer.goto(B + '/Vendors/Edit/' + id);
    if (await buyer.locator('[name=categoryIds]:checked').count()) { vid = id; break; }
  }
  const sel = buyer.locator('select[name^="cf."]');
  ok('form NCC có thẻ Thông tin bổ sung', (await sel.count()) === 1 && (await buyer.content()).includes('Thông tin bổ sung'));
  await sel.evaluate(e => e.removeAttribute('required'));          // bỏ kiểm tra của trình duyệt để thử kiểm tra phía máy chủ
  await go(buyer, () => buyer.locator('form button.btn-primary').first().click());
  ok('bắt buộc nhập được kiểm tra khi lưu', (await buyer.locator('.invalid-feedback').allInnerTexts()).some(t => t.includes('Hạng NCC E2E')), buyer.url());
  await buyer.locator('select[name^="cf."]').selectOption('B');
  await go(buyer, () => buyer.locator('form button.btn-primary').first().click());
  const det = await buyer.locator('.custom-fields-view').innerText().catch(() => '');
  ok('trang NCC hiện giá trị trường tùy biến', buyer.url().includes('/Vendors/Details/') && det.includes('Hạng NCC E2E') && det.includes('B'), det || buyer.url());
  // danh sách: cột + bộ lọc theo trường tùy biến
  await buyer.goto(B + '/Vendors');
  ok('danh sách NCC có cột trường tùy biến', (await buyer.locator('thead th.cf-col').allInnerTexts()).some(t => t.includes('Hạng NCC E2E')));
  const fid = await buyer.locator('#cf-pick option:has-text("Hạng NCC E2E")').getAttribute('value');
  await go(buyer, () => buyer.selectOption('#cf-pick', fid));
  await buyer.selectOption('select[name=cfv]', 'B');
  await go(buyer, () => buyer.locator('.cf-filter button').click());
  const vrows = await buyer.locator('tbody tr:has(a[href*="/Vendors/Details/"])').count();
  ok('lọc danh sách theo trường tùy biến', vrows === 1 && (await buyer.locator('tbody tr td.cf-col').first().innerText()).trim() === 'B', vrows + ' dòng');
  // báo cáo động: trường có trong nguồn Nhà cung cấp
  await admin.goto(B + '/ReportBuilder/Designer?dataset=vendors');
  ok('báo cáo động có trường tùy biến', (await admin.content()).includes('Hạng NCC E2E'));
  // thiết kế form kéo thả: đổi độ rộng và nhóm, xem trước, lưu
  await admin.goto(B + '/CustomFields/Designer?target=Vendor');
  const item = admin.locator('.fd-item:has-text("Hạng NCC E2E")');
  await item.locator('.fd-width').selectOption('12'); await item.locator('.fd-section').fill('Xếp hạng E2E');
  ok('xem trước bố cục theo nhóm', (await admin.locator('#fd-preview').innerText()).includes('Xếp hạng E2E') && (await admin.locator('#fd-preview .col-md-12').count()) >= 1);
  await go(admin, () => admin.locator('#fd-form button.btn-primary').click());
  await buyer.goto(B + '/Vendors/Edit/' + vid);
  ok('form NCC theo bố cục mới', (await buyer.locator('.card-header:has-text("Xếp hạng E2E")').count()) === 1 && (await buyer.locator('.col-md-12:has(select[name^="cf."])').count()) === 1);
  await admin.goto(B + '/CustomFields?target=Vendor');
  await go(admin, () => admin.locator('tr:has-text("Hạng NCC E2E") form[action*="Delete"] button').click());
  ok('xóa trường đã có dữ liệu chỉ ngừng dùng', (await admin.locator('tr:has-text("Hạng NCC E2E")').innerText()).includes('Ngừng dùng'));
  await buyer.goto(B + '/Vendors/Details/' + vid);
  ok('giá trị cũ vẫn xem được', (await buyer.locator('.custom-fields-view').innerText().catch(() => '')).includes('Hạng NCC E2E'));
  await buyer.goto(B + '/Vendors/Edit/' + vid);
  ok('form không còn trường ngừng dùng', (await buyer.locator('select[name^="cf."]').count()) === 0);

  // ---------------------------------------------------------------- tiến độ từng bước gói thầu
  await admin.goto(B + '/Settings/ProcessSteps?kind=tender');
  await admin.locator('input[placeholder="Thêm bước bổ sung…"]').first().fill('Họp hội đồng E2E');
  await go(admin, () => admin.locator('form button.btn-primary').click());
  ok('quản trị thêm bước bổ sung', (await admin.content()).includes('Họp hội đồng E2E') && (await admin.locator('.alert-success, .toast').count()) >= 0, admin.url());
  await buyer.goto(B + '/Tenders/Steps');
  const rows = buyer.locator('tbody tr a[href*="/Tenders/Details/"]');
  ok('trang tiến độ từng bước liệt kê gói thầu', (await rows.count()) > 0 && (await buyer.locator('.step-dot').count()) > 0);
  const tid = (await rows.first().getAttribute('href')).split('#')[0].split('/').pop();
  await buyer.goto(B + '/Tenders/Details/' + tid);
  const card = buyer.locator('#steps');
  ok('trang gói thầu có thẻ tiến độ từng bước', (await card.count()) === 1 && (await card.innerText()).includes('Họp hội đồng E2E'));
  const custom = card.locator('tr[data-step^="c-"]');
  const key = await custom.getAttribute('data-step');
  await custom.locator('button:has-text("Cập nhật")').click();
  const f = card.locator('#st-' + key + ' form');
  await f.locator('[name=completedOn]').fill(new Date().toISOString().slice(0, 10)); await f.locator('[name=note]').fill('E2E đã họp');
  await go(buyer, () => f.locator('button').click());
  const after = await buyer.locator('#steps tr[data-step="' + key + '"]').innerText();
  ok('đánh dấu hoàn thành bước bổ sung', !after.includes('Chưa tới') && after.includes('E2E đã họp'), after);
  const award = buyer.locator('#steps tr[data-step="award"]');
  if (await award.count()) {
    await award.locator('button:has-text("Cập nhật")').click();
    const fa = buyer.locator('#st-award form');
    const d = new Date(); d.setDate(d.getDate() + 40);
    await fa.locator('[name=plannedDate]').fill(d.toISOString().slice(0, 10)); await fa.locator('[name=note]').fill('E2E hạn riêng');
    await go(buyer, () => fa.locator('button').click());
    ok('đặt hạn riêng cho một bước', (await buyer.locator('#steps tr[data-step="award"]').innerText()).includes('✎'));
  }
  // dọn: khôi phục các bước mặc định
  await admin.goto(B + '/Settings/ProcessSteps?kind=tender');
  await go(admin, () => admin.locator('button[name=reset]').click());
  ok('khôi phục các bước mặc định', !(await admin.content()).includes('Họp hội đồng E2E'));

  // tiến độ từng bước chào giá cạnh tranh
  await buyer.goto(B + '/Rfqs/Steps');
  const rq = buyer.locator('tbody tr a[href*="/Rfqs/Details/"]');
  ok('trang tiến độ chào giá liệt kê RFQ', (await rq.count()) > 0 && (await buyer.locator('.step-dot').count()) > 0);
  await buyer.goto(B + (await rq.first().getAttribute('href')).split('#')[0]);
  const rc = await buyer.locator('#steps').innerText().catch(() => '');
  ok('trang RFQ có thẻ tiến độ từng bước', rc.includes('Nhận báo giá') && rc.includes('Đặt hàng'), rc.slice(0, 200));
  await admin.goto(B + '/Settings/ProcessSteps?kind=rfq');
  ok('thiết lập các bước chào giá', (await admin.content()).includes('Chào giá cuối'));
  // luồng duyệt: chọn được đề nghị thanh toán
  await admin.goto(B + '/ApprovalFlows/Edit');
  ok('luồng duyệt có loại đề nghị thanh toán', (await admin.locator('select[name=DocumentType] option[value=Payment]').count()) === 1);
  // luồng duyệt cho tờ trình chỉ định, kế hoạch mua sắm, KHLCNT
  const types = await admin.locator('select[name=DocumentType] option').evaluateAll(o => o.map(x => x.value));
  ok('luồng duyệt có tờ trình, kế hoạch, KHLCNT', ['DirectAward', 'Plan', 'SelectionPlan'].every(t => types.includes(t)), types.join(','));
  await admin.goto(B + '/ApprovalFlows/Edit?type=Plan');
  ok('thêm luồng kế hoạch chọn sẵn loại', (await admin.locator('select[name=DocumentType]').inputValue()) === 'Plan');
  await admin.goto(B + '/ApprovalFlows');
  ok('nút thêm luồng chứng từ khác', (await admin.locator('a.dropdown-item[href*="type=SelectionPlan"]').count()) === 1);
  const inbox = await admin.goto(B + '/Approvals');
  ok('hộp chờ duyệt mở được', inbox.status() === 200 && (await admin.content()).includes('Tờ trình chỉ định thầu'));
  ok('không có lỗi JavaScript', errs.length === 0, errs.join(' | '));
  await br.close();
  const fail = res.filter(x => !x).length;
  console.log(fail ? `lowcode: CÓ LỖI (${fail})` : 'lowcode: TẤT CẢ ĐẠT');
  process.exit(fail ? 1 : 0);
})().catch(e => { console.error(e); process.exit(1); });

// Luồng duyệt cấu hình được: Quản trị tạo luồng trên giao diện → đề nghị chạy nhiều cấp, song song, từ chối và trình lại;
// đơn hàng giao đích danh cho người không có quyền xem đơn; duyệt trên web và điện thoại.
// Luồng thử chỉ khớp khoảng giá trị hẹp nên không ảnh hưởng các bài khác. Đơn thử do seed-daily.sql tạo; cleanup.sql dọn.
const autoConfirm = require('./auto-confirm');
const { chromium, request } = require('playwright'); const B = process.env.EPROC_URL || 'http://host.docker.internal:8110'; const PASS = 'Abc@123';
const res = []; const ok = (n, c, d) => { res.push(!!c); console.log((c ? '  OK    ' : '  FAIL  ') + n + (c ? '' : '  → ' + d)); };
const day = n => new Date(Date.now() + n * 864e5).toISOString().slice(0, 10);
(async () => {
  const br = await chromium.launch(); const errs = [];
  async function login(u) {
    const ctx = await br.newContext({ viewport: { width: 1366, height: 900 } }); const p = await ctx.newPage(); p.on('pageerror', e => errs.push(String(e)));
    await p.goto(B + '/Account/Login'); await p.fill('[name=Username]', u); await p.fill('[name=Password]', PASS);
    await Promise.all([p.waitForURL(x => !x.pathname.includes('Login')), p.press('[name=Password]', 'Enter')]); await autoConfirm(p); return p;
  }
  const go = (p, act) => Promise.all([p.waitForNavigation({ timeout: 30000 }), act()]);
  const text = p => p.locator('body').innerText();
  const adm = await login('admin'), req = await login('requester'), appr = await login('approver'), acc = await login('ketoan.tt'), dir = await login('director'), buyer = await login('buyer');
  const api = await request.newContext({ baseURL: B });
  const mlogin = async u => { for (let i = 0; i < 5; i++) { const r = await api.post('/api/mobile/auth/login', { data: { username: u, password: PASS, device: 'e2e' } }); if (r.status() !== 429) return (await r.json()).token; await new Promise(x => setTimeout(x, 15000)); } };
  const mob = async (t, m, path, data) => { const r = await api.fetch('/api/mobile/' + path, { method: m, data, headers: { Authorization: 'Bearer ' + t } }); let b = null; try { b = await r.json(); } catch { /* không phải JSON */ } return { status: r.status(), body: b }; };
  const tAcc = await mlogin('ketoan.tt'), tAppr = await mlogin('approver');
  const apprName = (await mob(tAppr, 'GET', 'me')).body.fullName;

  console.log('[1] Cấu hình luồng');
  ok('chưa có luồng nào gán: kế toán không có mục Chờ tôi duyệt', (await acc.locator('.sidebar a[href="/Approvals"]').count()) === 0, '');
  const r403 = await dir.request.get(B + '/ApprovalFlows', { maxRedirects: 0 }); ok('Giám đốc không cấu hình được luồng', r403.status() !== 200, r403.status());
  // steps: [thứ tự, tên, mã hoặc nhãn người duyệt, tất cả?, hạn, chuyển cấp]
  async function create(type, name, min, max, steps, dept) {
    await adm.goto(B + '/ApprovalFlows/Edit?type=' + type); await adm.fill('[name=Name]', name); await adm.fill('[name=MinAmount]', String(min)); await adm.fill('[name=MaxAmount]', String(max));
    if (dept) await adm.selectOption('[name=Department]', dept);
    for (let i = 0; i < steps.length; i++) {
      if (i > 0) await adm.click('#addStep');
      const row = adm.locator('.flow-step').nth(i), [order, title, who, all, sla, esc] = steps[i];
      await row.locator('[data-s=Order]').fill(String(order)); await row.locator('[data-s=Name]').fill(title);
      if (who.includes(':') || who === 'dept') await row.locator('[data-s=Approver]').selectOption(who);
      else await row.locator('[data-s=Approver]').selectOption({ label: (await row.locator('[data-s=Approver] option').allInnerTexts()).find(t => t.startsWith(who)) });
      await row.locator('[data-s=RequireAll]').selectOption(String(all)); await row.locator('[data-s=SlaHours]').fill(String(sla)); if (esc) await row.locator('[data-s=EscalateTo]').selectOption(esc);
    }
    await go(adm, () => adm.click('button:has-text("Lưu luồng")'));
  }
  await create('PR', 'E2E luồng sai', 7000000, 7100000, [[1, 'E2E TBP', 'dept', true, 0, 'role:Director']], 'Phòng CNTT');
  ok('chuyển cấp mà không có hạn thì báo lỗi, giữ dữ liệu đã nhập', (await text(adm)).includes('nhập hạn duyệt') && (await adm.inputValue('[name=Name]')) === 'E2E luồng sai', adm.url());
  await create('PR', 'E2E luồng đề nghị', 7000000, 7100000, [[1, 'E2E Trưởng bộ phận', 'dept', true, 24, 'role:Director'], [2, 'E2E Kế toán', 'role:Accountant', true, 0], [2, 'E2E Giám đốc', 'role:Director', true, 0]], 'Phòng CNTT');
  ok('lưu luồng ba bước, hai bước song song', (await text(adm)).includes('E2E luồng đề nghị') && (await text(adm)).includes('sau 24 giờ chuyển'), adm.url());
  await create('PO', 'E2E luồng đơn hàng', 7700000, 7710000, [[1, 'E2E Chuyên môn', apprName, true, 0], [2, 'E2E Giám đốc', 'role:Director', true, 0]]);
  ok('lưu luồng đơn hàng giao đích danh', (await text(adm)).includes(apprName), apprName);
  await adm.selectOption('#simForm [name=simDepartment]', 'Phòng CNTT'); await adm.fill('#simForm [name=simAmount]', '7050000'); await go(adm, () => adm.click('#simForm button'));
  ok('thử luồng: chỉ ra đúng luồng và tên người duyệt', (await adm.innerText('#simResult')).includes('E2E luồng đề nghị') && (await text(adm)).includes(apprName), '');
  await adm.selectOption('#simForm [name=simDepartment]', 'Phòng CNTT'); await adm.fill('#simForm [name=simAmount]', '100'); await go(adm, () => adm.click('#simForm button'));
  ok('thử luồng: ngoài phạm vi thì theo mặc định', (await adm.innerText('#simResult')).includes('mặc định'), '');

  console.log('[2] Đề nghị chạy theo luồng');
  await req.goto(B + '/PurchaseRequests/Create'); await req.fill('[name=Title]', 'E2E đề nghị theo luồng'); await req.fill('[name=NeededDate]', day(14));
  if ((await req.locator('tr.line').count()) === 0) await req.click('[data-add-line]');
  const row = req.locator('tr.line').first(); await row.locator('[data-f=Description]').fill('E2E hàng theo luồng'); await row.locator('[data-f=Quantity]').fill('10'); await row.locator('input[data-f=Price][type=number]').fill('700500');
  await go(req, () => req.click('button[name=submit][value=true]')); const pr = new URL(req.url()).pathname, prId = pr.split('/').pop();
  ok('gửi duyệt: vào luồng, hiện bảng các bước', (await req.locator('#approvalSteps tbody tr').count()) === 3 && (await text(req)).includes('Đang duyệt theo luồng'), (await text(req)).slice(0, 300));
  const decide = async (p, url, approve, note) => { await p.goto(B + url); const f = p.locator('form[action*="/Decide/"]').first(); if (!await f.count()) return false; if (note) await f.locator('[name=comment]').fill(note); await f.locator('[name=signPassword]').fill(PASS); await go(p, () => f.locator(`button[value=${approve}]`).click()); return true; };
  ok('chưa tới lượt: Giám đốc không có nút duyệt', !await decide(dir, pr, true), '');
  await appr.goto(B + '/Approvals'); ok('hộp duyệt của trưởng bộ phận ghi bước 1/2', (await text(appr)).includes('Bước 1/2 · E2E Trưởng bộ phận'), '');
  ok('trưởng bộ phận duyệt', await decide(appr, pr, true), ''); ok('chuyển sang hai bước song song', (await appr.locator('#approvalSteps tr.table-warning').count()) === 2, '');
  await acc.goto(B + '/'); ok('kế toán được giao duyệt: có mục Chờ tôi duyệt và việc cần làm', (await acc.locator('.sidebar a[href="/Approvals"]').count()) === 1 && (await text(acc)).includes('Chứng từ chờ tôi duyệt'), '');
  await acc.goto(B + '/Approvals'); ok('hộp duyệt của kế toán chỉ có việc của mình', (await text(acc)).includes('E2E đề nghị theo luồng') && !(await text(acc)).includes('Tờ trình chỉ định thầu ('), '');
  const ma = (await mob(tAcc, 'GET', 'approvals')).body.items.find(i => i.type === 'pr' && String(i.id) === prId);
  ok('điện thoại của kế toán: có tab duyệt và thấy đề nghị kèm bước', (await mob(tAcc, 'GET', 'me')).body.canApprove === true && !!ma && ma.subtitle.includes('2/2'), JSON.stringify(ma));
  const md = await mob(tAcc, 'POST', `purchase-requests/${prId}/decision`, { approve: true, password: PASS }); ok('kế toán duyệt trên điện thoại', md.status === 200, JSON.stringify(md.body));
  ok('duyệt hai lần bị chặn', (await mob(tAcc, 'POST', `purchase-requests/${prId}/decision`, { approve: true, password: PASS })).status === 409, '');
  await req.goto(B + pr); ok('song song «tất cả»: còn chờ Giám đốc', (await req.locator('#approvalSteps tr.table-warning').count()) === 1 && (await text(req)).includes('Đang duyệt theo luồng'), '');
  ok('Giám đốc từ chối có lý do', await decide(dir, pr, false, 'E2E xem lại giá'), '');
  await req.goto(B + pr); ok('đề nghị bị từ chối', (await text(req)).includes('E2E xem lại giá') && (await req.locator('form[action*="/Submit/"]').count()) === 0, '');
  await go(req, () => req.click('a[href*="/PurchaseRequests/Edit/"]')); await go(req, () => req.click('button[name=submit][value=true]'));
  ok('sửa và gửi lại: chạy lại từ bước đầu', (await text(req)).includes('lần trình 2') && (await req.locator('#approvalSteps tr.table-warning').count()) === 1, req.url() + ' ' + (await text(req)).match(/(Chứng từ vừa|Đã gửi|không)[^\n]*/g));
  await decide(appr, pr, true); await decide(dir, pr, true); ok('thứ tự trong nhóm song song không quan trọng: Giám đốc trước', (await text(dir)).includes('Đang duyệt theo luồng'), ''); await decide(acc, pr, true);
  await req.goto(B + pr); ok('đủ các bước: đề nghị được duyệt, đủ chữ ký', (await req.locator('#approvalSteps .badge.bg-success').count()) === 3 && !(await text(req)).includes('Đang duyệt theo luồng'), '');

  console.log('[3] Đơn hàng giao đích danh');
  await buyer.goto(B + '/PurchaseOrders?keyword=E2E-PO-DL5'); const po = new URL(await buyer.locator('a:has-text("E2E-PO-DL5")').first().getAttribute('href'), B).pathname, poId = po.split('/').pop();
  const st = async (p, u) => (await p.request.get(B + u, { maxRedirects: 0 })).status();
  ok('trước khi trình: trưởng bộ phận không xem được đơn', await st(appr, po) !== 200, '');
  await buyer.goto(B + po); await go(buyer, () => buyer.click('form[action*="/Submit/"] button')); ok('trình: đơn vào luồng', (await buyer.locator('#approvalSteps tbody tr').count()) === 2, (await text(buyer)).slice(0, 300));
  ok('người được giao mở được đúng đơn này, không mở được danh sách hay bản in', await st(appr, po) === 200 && await st(appr, '/PurchaseOrders') !== 200 && await st(appr, '/PurchaseOrders/Print/' + poId) !== 200, '');
  ok('Giám đốc chưa tới lượt', !await decide(dir, po, true), '');
  const mp = await mob(tAppr, 'POST', `purchase-orders/${poId}/decision`, { approve: true, password: PASS }); ok('duyệt đơn trên điện thoại bằng quyền được giao', mp.status === 200, JSON.stringify(mp.body));
  ok('Giám đốc duyệt bước cuối', await decide(dir, po, true), ''); ok('đơn được duyệt', (await text(dir)).includes('Đã duyệt') && (await dir.locator('#approvalSteps .badge.bg-success').count()) === 2, '');

  console.log('[4] Tắt luồng');
  for (const n of ['E2E luồng đề nghị', 'E2E luồng đơn hàng']) { await adm.goto(B + '/ApprovalFlows'); await go(adm, () => adm.locator(`tr:has-text("${n}") button:has-text("Tắt")`).click()); }
  ok('tắt luồng', (await adm.locator('tr:has-text("E2E luồng") .badge:has-text("Đang tắt")').count()) === 2, '');
  await acc.goto(B + '/'); ok('kế toán không còn mục Chờ tôi duyệt', (await acc.locator('.sidebar a[href="/Approvals"]').count()) === 0, '');
  ok('không có lỗi JavaScript', errs.length === 0, errs.slice(0, 3).join('|'));
  await br.close(); console.log('approval-flow: ' + (res.every(x => x) ? 'TẤT CẢ ĐẠT' : 'CÓ LỖI')); process.exit(res.every(x => x) ? 0 : 1);
})();

// API điện thoại cho các loại chứng từ tài chính – hợp đồng – kế hoạch + khóa ký thiết bị + phiên bản + báo lỗi.
// Dữ liệu thử do seed-mobile-more.sql tạo (run.sh nạp trước khi chạy); cleanup.sql dọn.
const { request } = require('playwright'); const B = process.env.EPROC_URL || 'http://host.docker.internal:8110';
const res = []; const ok = (n, c, d) => { res.push(c); console.log((c ? '  OK    ' : '  FAIL  ') + n + (c ? '' : '  → ' + d)); };
(async () => {
  const api = await request.newContext({ baseURL: B });
  const call = async (token, method, path, data) => {
    const r = await api.fetch('/api/mobile/' + path, { method, data, maxRedirects: 0, headers: token ? { Authorization: 'Bearer ' + token } : {} });
    let body = null; try { body = await r.json(); } catch { /* không phải JSON */ }
    return { status: r.status(), body };
  };
  const login = async u => { for (let i = 0; i < 4; i++) { const r = await call(null, 'POST', 'auth/login', { username: u, password: 'Abc@123', device: 'e2e' }); if (r.status !== 429) return r; await new Promise(x => setTimeout(x, 20000)); } };
  const dir = (await login('director')).body.token, buyer = (await login('buyer')).body.token;
  const me = await call(dir, 'GET', 'me');
  const sign = me.body.requireSignature;

  const v = await call(null, 'GET', 'version');
  ok('phiên bản: không cần đăng nhập, có số tối thiểu', v.status === 200 && typeof v.body.min === 'string', JSON.stringify(v));

  const list = (await call(dir, 'GET', 'approvals')).body.items;
  const find = (type, pred) => list.find(i => i.type === type && pred(i));
  const kinds = {
    payment: find('payment', i => i.number === 'E2E-TT-1'), invoice: find('invoice', i => i.number === 'E2E-HDN-1'),
    'bank-change': find('bank-change', i => (i.subtitle || '').includes('E2E Bank')), plan: find('plan', i => (i.title || '').includes('E2E Phòng')),
    'budget-transfer': find('budget-transfer', i => i.number === 'E2E-CNS-1'), 'contract-amendment': find('contract-amendment', i => i.number === 'E2E-PL-1'),
    'contract-settlement': find('contract-settlement', i => i.number === 'E2E-QT-1'), 'contract-price': find('contract-price', i => i.number === 'E2E-DG-1')
  };
  for (const [k, item] of Object.entries(kinds)) ok(`danh sách chờ duyệt có ${k}`, !!item, k);

  ok('người mua không xem được danh sách chờ duyệt các loại này', !(await call(buyer, 'GET', 'approvals')).body.items.some(i => Object.keys(kinds).includes(i.type)));
  for (const k of Object.keys(kinds)) {
    if (!kinds[k]) continue;
    const id = kinds[k].id;
    const d = await call(dir, 'GET', `documents/${k}/${id}`);
    ok(`${k}: xem tóm tắt, được quyết định`, d.status === 200 && d.body.canDecide === true && d.body.id === id && Array.isArray(d.body.fields), JSON.stringify(d).slice(0, 220));
    ok(`${k}: người mua không xem/duyệt được`, (await call(buyer, 'GET', `documents/${k}/${id}`)).status === 403 && (await call(buyer, 'POST', `documents/${k}/${id}/decision`, { approve: false, comment: 'x', password: 'Abc@123' })).status === 403);
    ok(`${k}: từ chối phải có lý do`, (await call(dir, 'POST', `documents/${k}/${id}/decision`, { approve: false, password: 'Abc@123' })).status === 400);
    if (k === 'payment' && sign && d.body.needsSignature) ok(`${k}: sai mật khẩu ký không ghi nhận`, (await call(dir, 'POST', `documents/${k}/${id}/decision`, { approve: false, comment: 'E2E mobile-more', password: 'sai' })).status === 400);
  }
  ok('chuyển ngân sách không đòi chữ ký', !kinds['budget-transfer'] || (await call(dir, 'GET', `documents/budget-transfer/${kinds['budget-transfer'].id}`)).body.needsSignature === false);

  // khóa ký thiết bị: cấp bằng mật khẩu, ký bằng khóa (không gửi mật khẩu); khóa bịa bị từ chối; thu hồi thì mất hiệu lực
  const k1 = await call(dir, 'POST', 'auth/signing-key', { password: 'sai' });
  ok('cấp khóa ký cần đúng mật khẩu', k1.status === 400 && !k1.body.key, k1.status);
  const key = (await call(dir, 'POST', 'auth/signing-key', { password: 'Abc@123' })).body;
  ok('cấp khóa ký thiết bị', !!key && typeof key.key === 'string' && key.key.length >= 20, JSON.stringify(key));
  const pay = kinds.payment;
  if (pay) {
    ok('khóa ký bịa bị từ chối', (await call(dir, 'POST', `documents/payment/${pay.id}/decision`, { approve: false, comment: 'E2E mobile-more', signKey: 'bia' })).status === 400);
    const other = (await login('approver')).body.token;
    ok('khóa ký của phiên này không dùng được ở phiên khác', (await call(other, 'POST', 'purchase-requests/0/decision', { approve: true, signKey: key.key })).status !== 200);
    const r = await call(dir, 'POST', `documents/payment/${pay.id}/decision`, { approve: false, comment: 'E2E mobile-more từ chối thanh toán', signKey: key.key });
    ok('từ chối thanh toán bằng khóa thiết bị (không gửi mật khẩu)', r.status === 200, JSON.stringify(r));
    const after = await call(dir, 'GET', `documents/payment/${pay.id}`);
    ok('thanh toán đã chuyển trạng thái và có lịch sử', after.body.canDecide === false && after.body.history.some(h => (h.comment || '').includes('E2E mobile-more')), JSON.stringify(after.body).slice(0, 200));
  }
  await call(dir, 'POST', 'auth/signing-key/clear');
  const inv = kinds.invoice;
  if (inv) ok('thu hồi khóa ký: khóa cũ vô hiệu', (await call(dir, 'POST', `documents/invoice/${inv.id}/decision`, { approve: false, comment: 'E2E mobile-more', signKey: key.key })).status === 400);

  // các loại còn lại: từ chối bằng mật khẩu
  for (const k of ['invoice', 'bank-change', 'plan', 'budget-transfer', 'contract-amendment', 'contract-settlement', 'contract-price']) {
    if (!kinds[k]) continue;
    const r = await call(dir, 'POST', `documents/${k}/${kinds[k].id}/decision`, { approve: false, comment: 'E2E mobile-more từ chối ' + k, password: 'Abc@123' });
    ok(`${k}: từ chối bằng mật khẩu`, r.status === 200, JSON.stringify(r));
    ok(`${k}: duyệt lần hai bị chặn`, [404, 409, 400].includes((await call(dir, 'POST', `documents/${k}/${kinds[k].id}/decision`, { approve: false, comment: 'E2E mobile-more', password: 'Abc@123' })).status));
  }

  // ủy quyền trên điện thoại
  const dl = await call(dir, 'GET', 'delegations');
  ok('ủy quyền: giám đốc xem được danh sách và được phép ủy quyền', dl.status === 200 && dl.body.canDelegate === true && Array.isArray(dl.body.items), JSON.stringify(dl));
  ok('ủy quyền: người mua không được phép', (await call(buyer, 'GET', 'delegations')).body.canDelegate === false && (await call(buyer, 'GET', 'delegations/candidates')).status === 403);
  const cands = (await call(dir, 'GET', 'delegations/candidates')).body;
  ok('ủy quyền: danh sách người nhận không có nhân viên mua hàng', Array.isArray(cands) && cands.length > 0 && !cands.some(c => c.role === 'Buyer'), JSON.stringify(cands).slice(0, 200));
  const today = new Date(), iso = d => d.toISOString().slice(0, 10), plus = n => new Date(today.getTime() + n * 864e5);
  const target = cands.find(c => c.role === 'Approver') || cands[0];
  ok('ủy quyền: quá 90 ngày bị từ chối', (await call(dir, 'POST', 'delegations', { toUserId: target.id, startDate: iso(today), endDate: iso(plus(200)), reason: 'E2E delegation' })).status === 400);
  ok('ủy quyền: cho người mua bị từ chối', (await call(dir, 'POST', 'delegations', { toUserId: (await call(buyer, 'GET', 'me')).body.id, startDate: iso(today), endDate: iso(plus(3)), reason: 'E2E delegation' })).status === 400);
  const made = await call(dir, 'POST', 'delegations', { toUserId: target.id, startDate: iso(today), endDate: iso(plus(3)), reason: 'E2E delegation' });
  ok('ủy quyền: tạo được', made.status === 200, JSON.stringify(made));
  const mine = (await call(dir, 'GET', 'delegations')).body.items.find(i => i.reason === 'E2E delegation' && i.mine && !i.revoked);
  ok('ủy quyền: xuất hiện trong danh sách, đang hiệu lực', !!mine && mine.active === true);
  if (mine) {
    ok('ủy quyền: thu hồi được', (await call(dir, 'POST', `delegations/${mine.id}/revoke`)).status === 200);
    ok('ủy quyền: sau thu hồi không còn hiệu lực', (await call(dir, 'GET', 'delegations')).body.items.find(i => i.id === mine.id).revoked === true);
  }

  // phân trang take
  const t1 = (await call(dir, 'GET', 'notifications?take=1')).body, tAll = (await call(dir, 'GET', 'notifications?take=500')).body;
  const arr = x => Array.isArray(x) ? x : (x.items || []);
  ok('phân trang: take=1 chỉ trả một dòng', arr(t1).length <= 1, arr(t1).length);
  ok('phân trang: take lớn hơn trả không ít hơn', arr(tAll).length >= arr(t1).length);

  // tiếng Anh theo Accept-Language
  const en = await api.fetch('/api/mobile/documents/rfq/0', { headers: { Authorization: 'Bearer ' + dir, 'Accept-Language': 'en' } });
  ok('tiếng Anh: thông báo lỗi dịch theo Accept-Language', ((await en.json().catch(() => ({}))).error || '').match(/not found/i) !== null, await en.text().catch(() => ''));
  const vi = await api.fetch('/api/mobile/documents/rfq/0', { headers: { Authorization: 'Bearer ' + dir } });
  ok('tiếng Việt là mặc định', ((await vi.json().catch(() => ({}))).error || '').includes('Không tìm thấy'));
  const homeEn = await api.fetch('/api/mobile/home', { headers: { Authorization: 'Bearer ' + dir, 'Accept-Language': 'en' } });
  const hb = await homeEn.json();
  ok('tiếng Anh: trang chủ dịch nhãn việc cần làm và số liệu', hb.stats.some(s => s.title === 'Approved PRs awaiting purchase') && !hb.tasks.some(t => t.label === 'Chứng từ chờ duyệt quá SLA'), JSON.stringify(hb).slice(0, 300));

  // báo lỗi từ ứng dụng
  ok('báo lỗi cần đăng nhập', (await call(null, 'POST', 'errors', { message: 'E2E x' })).status === 401);
  ok('nhận báo lỗi', (await call(dir, 'POST', 'errors', { version: '1.0.0', device: 'e2e', message: 'E2E lỗi thử', stack: 'a\nb' })).status === 200);
  console.log(res.every(Boolean) ? '\nmobile-more: TẤT CẢ ĐẠT' : '\nmobile-more: CÓ LỖI');
  process.exit(res.every(Boolean) ? 0 : 1);
})();

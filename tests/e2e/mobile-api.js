// Kiểm thử API cho ứng dụng điện thoại trên hệ thống thật: đăng nhập, phân quyền, duyệt / từ chối có ký, đăng xuất.
// Tự tạo hai đề nghị "E2E mobile …" qua web rồi duyệt qua API; cleanup.sql dọn sau.
const { chromium, request } = require('playwright'); const B = process.env.EPROC_URL || 'http://host.docker.internal:8110';
const res = []; const ok = (n, c, d) => { res.push(c); console.log((c ? '  OK    ' : '  FAIL  ') + n + (c ? '' : '  → ' + d)); };
(async () => {
  const br = await chromium.launch();
  const anon = await request.newContext({ baseURL: B });
  const call = async (token, method, path, data, headers = {}) => {
    const r = await anon.fetch('/api/mobile/' + path, { method, data, maxRedirects: 0, headers: { ...(token ? { Authorization: 'Bearer ' + token } : {}), ...headers } });
    let body = null; try { body = await r.json(); } catch { /* không phải JSON */ }
    return { status: r.status(), body };
  };
  const login = async u => (await call(null, 'POST', 'auth/login', { username: u, password: 'Abc@123', device: 'e2e' }));

  // đề nghị thử, tạo qua web bằng tài khoản người đề nghị
  const web = await (await br.newContext()).newPage();
  await web.goto(B + '/Account/Login'); await web.fill('[name=Username]', 'requester'); await web.fill('[name=Password]', 'Abc@123');
  await Promise.all([web.waitForURL(x => !x.pathname.includes('Login')), web.press('[name=Password]', 'Enter')]);
  const create = async title => {
    await web.goto(B + '/PurchaseRequests/Create');
    const token = await web.locator('input[name=__RequestVerificationToken]').first().getAttribute('value');
    const needed = new Date(Date.now() + 20 * 864e5).toISOString().slice(0, 10);
    await web.request.post(B + '/PurchaseRequests/Save?submit=true', { form: { __RequestVerificationToken: token, Id: '0', Title: title, NeededDate: needed,
      'Lines[0].Description': 'Chuột không dây (E2E)', 'Lines[0].Unit': 'cái', 'Lines[0].Quantity': '2', 'Lines[0].Price': '250000' } });
  };
  await create('E2E mobile duyệt'); await create('E2E mobile từ chối');

  ok('gọi không có mã bị từ chối', (await call(null, 'GET', 'me')).status === 401);
  ok('mã bịa bị từ chối', (await call('khong-co-that', 'GET', 'me')).status === 401);
  const bad = await call(null, 'POST', 'auth/login', { username: 'approver', password: 'sai' });
  ok('sai mật khẩu không cấp mã', bad.status === 401 && !bad.body.token, bad.status);
  const cookieOnly = await web.request.get(B + '/api/mobile/me', { maxRedirects: 0 });
  ok('cookie đăng nhập web không dùng được cho API điện thoại', cookieOnly.status() === 401, cookieOnly.status());

  const a = await login('approver'), r = await login('requester');
  ok('đăng nhập đúng nhận được mã', a.status === 200 && a.body.token && r.body.token, a.status + ' ' + JSON.stringify(a.body));
  const approver = a.body.token, requester = r.body.token;
  const webPage = await anon.get('/', { maxRedirects: 0, headers: { Authorization: 'Bearer ' + approver } });
  ok('mã điện thoại không mở được trang web', webPage.status() === 302, webPage.status());

  const me = await call(approver, 'GET', 'me');
  ok('hồ sơ: người duyệt, phải ký, có pháp nhân', me.body.canApprove === true && me.body.entities.length >= 1 && typeof me.body.requireSignature === 'boolean', JSON.stringify(me.body));
  const home = await call(approver, 'GET', 'home');
  ok('trang chủ trả việc cần làm và số liệu', home.status === 200 && Array.isArray(home.body.tasks) && home.body.stats.length > 0, home.status);

  const mine = await call(requester, 'GET', 'purchase-requests/mine');
  const pr1 = mine.body.find(x => x.title === 'E2E mobile duyệt'), pr2 = mine.body.find(x => x.title === 'E2E mobile từ chối');
  ok('người đề nghị thấy đề nghị của mình', !!pr1 && !!pr2, JSON.stringify(mine.body).slice(0, 200));
  ok('người đề nghị không có danh sách chờ duyệt', (await call(requester, 'GET', 'approvals')).body.items.length === 0);
  const self = await call(requester, 'POST', `purchase-requests/${pr1.id}/decision`, { approve: true, comment: 'x', password: 'Abc@123' });
  ok('người đề nghị không tự duyệt được', self.status === 409, self.status);
  ok('người đề nghị không xem được đơn mua hàng', (await call(requester, 'GET', 'purchase-orders/1')).status === 403);

  const inbox = await call(approver, 'GET', 'approvals');
  ok('đề nghị mới nằm trong danh sách chờ duyệt', inbox.body.items.some(i => i.type === 'pr' && i.id === pr1.id), JSON.stringify(inbox.body).slice(0, 200));
  const detail = await call(approver, 'GET', `purchase-requests/${pr1.id}`);
  ok('xem chi tiết: dòng hàng, được quyết định', detail.body.canDecide === true && detail.body.lines.length === 1 && detail.body.amount === 500000, JSON.stringify(detail.body).slice(0, 300));

  if (me.body.requireSignature) {
    const wrong = await call(approver, 'POST', `purchase-requests/${pr1.id}/decision`, { approve: true, comment: 'E2E', password: 'sai' });
    ok('sai mật khẩu ký: chưa ghi nhận', wrong.status === 400 && (await call(approver, 'GET', `purchase-requests/${pr1.id}`)).body.canDecide === true, wrong.status);
  }
  const noReason = await call(approver, 'POST', `purchase-requests/${pr2.id}/decision`, { approve: false, password: 'Abc@123' });
  ok('từ chối phải có lý do', noReason.status === 400, noReason.status);
  const yes = await call(approver, 'POST', `purchase-requests/${pr1.id}/decision`, { approve: true, comment: 'E2E đồng ý', password: 'Abc@123' });
  const no = await call(approver, 'POST', `purchase-requests/${pr2.id}/decision`, { approve: false, comment: 'E2E không cần', password: 'Abc@123' });
  ok('duyệt và từ chối thành công', yes.status === 200 && no.status === 200, JSON.stringify([yes, no]));
  const after = await call(approver, 'GET', `purchase-requests/${pr1.id}`);
  ok('trạng thái và lịch sử đã cập nhật', after.body.canDecide === false && after.body.history.some(h => h.comment && h.comment.includes('E2E đồng ý')), JSON.stringify(after.body.history));
  ok('duyệt lần hai bị chặn', (await call(approver, 'POST', `purchase-requests/${pr1.id}/decision`, { approve: true, comment: 'E2E', password: 'Abc@123' })).status === 409);

  // người đề nghị nhận thông báo, đánh dấu đã đọc
  const notes = await call(requester, 'GET', 'notifications');
  ok('người đề nghị nhận thông báo về đề nghị', notes.body.some(n => n.type === 'pr' && (n.documentId === pr1.id || n.documentId === pr2.id)), JSON.stringify(notes.body.slice(0, 2)));
  await call(requester, 'POST', 'notifications/0/read');
  ok('đánh dấu đã đọc tất cả', (await call(requester, 'GET', 'me')).body.unread === 0);

  // trang web thấy chữ ký của quyết định từ điện thoại
  await web.goto(B + '/PurchaseRequests/Details/' + pr1.id);
  ok('web hiển thị chữ ký của quyết định trên điện thoại', !me.body.requireSignature || (await web.content()).includes('Ký duyệt'));

  const forged = await call(approver, 'GET', 'me', undefined, { 'X-Entity': '99999' });
  ok('không chuyển được sang pháp nhân ngoài quyền', forged.body.entities.some(e => e.id === forged.body.entityId), JSON.stringify(forged.body));

  // lập đề nghị ngay trên điện thoại: lưu nháp, sửa, gửi duyệt
  const items = await call(requester, 'GET', 'items?q=');
  ok('tìm được mặt hàng trong danh mục', items.status === 200 && items.body.length > 0 && items.body[0].unit !== undefined, items.status);
  const needed = new Date(Date.now() + 20 * 864e5).toISOString().slice(0, 10);
  const line = { itemId: items.body[0].id, description: items.body[0].name, unit: items.body[0].unit, quantity: 3, price: 100000 };
  const empty = await call(requester, 'POST', 'purchase-requests', { id: 0, title: '', neededDate: needed, priority: 1, lines: [], submit: false });
  ok('thiếu nội dung / dòng hàng bị từ chối, báo rõ lý do', empty.status === 400 && empty.body.error.length > 10, empty.status + ' ' + JSON.stringify(empty.body));
  const past = await call(requester, 'POST', 'purchase-requests', { id: 0, title: 'E2E mobile quá hạn', neededDate: '2020-01-01', priority: 1, lines: [line], submit: false });
  ok('ngày cần hàng trong quá khứ bị từ chối', past.status === 400, past.status);
  const draft = await call(requester, 'POST', 'purchase-requests', { id: 0, title: 'E2E mobile nháp', neededDate: needed, priority: 3, purpose: 'thử', lines: [line], submit: false });
  ok('lưu nháp từ điện thoại', draft.status === 200 && draft.body.id > 0 && draft.body.submitted === false, JSON.stringify(draft.body));
  const opened = await call(requester, 'GET', 'purchase-requests/' + draft.body.id);
  ok('mở lại bản nháp có dữ liệu để sửa', opened.body.edit && opened.body.edit.lines[0].quantity === 3 && opened.body.edit.priority === 3, JSON.stringify(opened.body.edit));
  ok('người khác không nhận dữ liệu sửa', !(await call(approver, 'GET', 'purchase-requests/' + draft.body.id)).body.edit);
  const stolen = await call(approver, 'POST', 'purchase-requests', { id: draft.body.id, title: 'E2E mobile bị sửa', neededDate: needed, priority: 1, lines: [line], submit: false });
  ok('không sửa được đề nghị của người khác', stolen.status === 409, stolen.status);
  const sent = await call(requester, 'POST', 'purchase-requests', { id: draft.body.id, title: 'E2E mobile gửi duyệt', neededDate: needed, priority: 3, lines: [{ ...line, quantity: 2 }], submit: true });
  ok('sửa rồi gửi duyệt', sent.status === 200 && sent.body.submitted === true, JSON.stringify(sent.body));
  const waiting = (await call(approver, 'GET', 'approvals')).body.items.find(i => i.type === 'pr' && i.id === draft.body.id);
  ok('đề nghị vừa gửi đến người duyệt, đánh dấu khẩn', waiting && waiting.urgent === true && waiting.amount === 200000, JSON.stringify(waiting));

  // đổi mật khẩu (kể cả khi bị buộc đổi) bằng một tài khoản tạm do quản trị tạo
  const adm = await (await br.newContext()).newPage();
  await adm.goto(B + '/Account/Login'); await adm.fill('[name=Username]', 'admin'); await adm.fill('[name=Password]', 'Abc@123');
  await Promise.all([adm.waitForURL(x => !x.pathname.includes('Login')), adm.press('[name=Password]', 'Enter')]);
  await adm.goto(B + '/Users/Create');
  const t = await adm.locator('input[name=__RequestVerificationToken]').first().getAttribute('value');
  const dept = (await call(requester, 'GET', 'me')).body.department;
  await adm.request.post(B + '/Users/Save', { form: { __RequestVerificationToken: t, Id: '0', Username: 'e2e.mob', FullName: 'E2E mobile', Email: 'e2e.mob@example.vn',
    Department: dept, Role: 'Requester', IsActive: 'true', Password: 'Tam!Thoi#2026', MustChangePassword: 'true', EntityIds: '1', DefaultEntityId: '1' } });
  const forced = await call(null, 'POST', 'auth/login', { username: 'e2e.mob', password: 'Tam!Thoi#2026', device: 'e2e' });
  ok('tài khoản bị buộc đổi mật khẩu chưa được cấp mã', forced.status === 403 && forced.body.mustChange === true && !forced.body.token, forced.status + ' ' + JSON.stringify(forced.body));
  const weak = await call(null, 'POST', 'auth/password', { username: 'e2e.mob', currentPassword: 'Tam!Thoi#2026', newPassword: '123' });
  ok('mật khẩu mới yếu bị từ chối', weak.status === 400, weak.status);
  const wrongOld = await call(null, 'POST', 'auth/password', { username: 'e2e.mob', currentPassword: 'sai', newPassword: 'Moi!HonNhieu#77' });
  ok('sai mật khẩu hiện tại không đổi được', wrongOld.status === 401, wrongOld.status);
  const changed = await call(null, 'POST', 'auth/password', { username: 'e2e.mob', currentPassword: 'Tam!Thoi#2026', newPassword: 'Moi!HonNhieu#77' });
  ok('đổi mật khẩu thành công', changed.status === 200, changed.status + ' ' + JSON.stringify(changed.body));
  const fresh = await call(null, 'POST', 'auth/login', { username: 'e2e.mob', password: 'Moi!HonNhieu#77', device: 'e2e' });
  ok('đăng nhập bằng mật khẩu mới', fresh.status === 200 && !!fresh.body.token, fresh.status);
  await call(null, 'POST', 'auth/password', { username: 'e2e.mob', currentPassword: 'Moi!HonNhieu#77', newPassword: 'Lan!Nua#Doi88' });
  ok('đổi mật khẩu làm phiên cũ mất hiệu lực', (await call(fresh.body.token, 'GET', 'me')).status === 401);
  ok('xem hồ sơ đấu thầu: người thường bị chặn', (await call(requester, 'GET', 'documents/tender-plan/1')).status === 403);

  await call(approver, 'POST', 'auth/logout');
  ok('đăng xuất làm mã hết hiệu lực', (await call(approver, 'GET', 'me')).status === 401);
  await br.close(); process.exit(res.every(x => x) ? 0 : 1);
})();

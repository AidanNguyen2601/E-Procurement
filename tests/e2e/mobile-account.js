// API điện thoại: thiết bị đăng nhập, xác thực hai lớp (mã TOTP thật), phân quyền tệp đính kèm. Dùng tài khoản tạm e2e.mob2 (cleanup.sql xóa).
const { chromium, request } = require('playwright'); const crypto = require('crypto'); const B = process.env.EPROC_URL || 'http://host.docker.internal:8110';
const res = []; const ok = (n, c, d) => { res.push(c); console.log((c ? '  OK    ' : '  FAIL  ') + n + (c ? '' : '  → ' + d)); };
const PW = 'Kd9#mPq2vLx!';
function b32(s) { const A = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'; let bits = '', out = []; for (const c of s.replace(/=+$/, '').toUpperCase()) bits += A.indexOf(c).toString(2).padStart(5, '0'); for (let i = 0; i + 8 <= bits.length; i += 8) out.push(parseInt(bits.slice(i, i + 8), 2)); return Buffer.from(out); }
function totp(secret, step) { const msg = Buffer.alloc(8); msg.writeBigUInt64BE(BigInt(step)); const h = crypto.createHmac('sha1', b32(secret)).update(msg).digest(); const o = h[19] & 15; return String((h.readUInt32BE(o) & 0x7fffffff) % 1e6).padStart(6, '0'); }
const nowStep = () => Math.floor(Date.now() / 30000);
(async () => {
  const br = await chromium.launch(); const api = await request.newContext({ baseURL: B });
  const call = async (t, method, path, data) => { let r; for (let i = 0; i < 4; i++) { r = await api.fetch('/api/mobile/' + path, { method, data, headers: t ? { Authorization: 'Bearer ' + t } : {} }); if (r.status() !== 429) break; await new Promise(x => setTimeout(x, 20000)); }   // giới hạn 20 lần đăng nhập / phút: chờ rồi thử lại
    let b = null; try { b = await r.json(); } catch { /* không phải JSON */ } return { status: r.status(), body: b, raw: r }; };
  const login = (code) => call(null, 'POST', 'auth/login', { username: 'e2e.mob2', password: PW, device: 'e2e', code });

  const adm = await (await br.newContext()).newPage();
  await adm.goto(B + '/Account/Login'); await adm.fill('[name=Username]', 'admin'); await adm.fill('[name=Password]', 'Abc@123');
  await Promise.all([adm.waitForURL(x => !x.pathname.includes('Login')), adm.press('[name=Password]', 'Enter')]);
  await adm.goto(B + '/Users/Create'); const t = await adm.locator('input[name=__RequestVerificationToken]').first().getAttribute('value');
  const rq = await call(null, 'POST', 'auth/login', { username: 'requester', password: 'Abc@123', device: 'e2e' });
  const dept = (await call(rq.body.token, 'GET', 'me')).body.department;
  await adm.request.post(B + '/Users/Save', { form: { __RequestVerificationToken: t, Id: '0', Username: 'e2e.mob2', FullName: 'E2E mobile 2', Email: 'e2e.mob2@example.vn', Department: dept, Role: 'Requester', IsActive: 'true', Password: 'Tam!Thoi#2026', EntityIds: '1', DefaultEntityId: '1' } });
  await call(null, 'POST', 'auth/password', { username: 'e2e.mob2', currentPassword: 'Tam!Thoi#2026', newPassword: PW });   // mật khẩu quản trị đặt phải đổi ngay
  await adm.request.post(B + '/Users/Save', { form: { __RequestVerificationToken: t, Id: '0', Username: 'e2e.mob2', FullName: 'x', Email: 'x@example.vn', Department: dept, Role: 'Requester', IsActive: 'true', Password: PW, EntityIds: '1' } }); // trùng tên: bị từ chối, không tạo thêm

  // ---- thiết bị đăng nhập
  const a = await login(), b = await login();
  ok('hai thiết bị đăng nhập được', a.status === 200 && b.status === 200 && a.body.token !== b.body.token, a.status + ' ' + b.status);
  const list = await call(a.body.token, 'GET', 'sessions');
  ok('danh sách thiết bị: 2 máy, đánh dấu máy hiện tại', list.body.length === 2 && list.body.filter(s => s.current).length === 1 && list.body.every(s => s.device === 'e2e'), JSON.stringify(list.body));
  const otherId = list.body.find(s => !s.current).id;
  const other = await call(b.body.token, 'GET', 'sessions'); const mineB = other.body.find(s => s.current).id;
  const rev = await call(a.body.token, 'POST', `sessions/${mineB}/revoke`);
  ok('thu hồi thiết bị khác: máy đó bị đăng xuất ngay', rev.status === 200 && (await call(b.body.token, 'GET', 'me')).status === 401, rev.status);
  ok('máy còn lại vẫn dùng được; danh sách chỉ còn 1', (await call(a.body.token, 'GET', 'me')).status === 200 && (await call(a.body.token, 'GET', 'sessions')).body.length === 1);
  ok('không thu hồi được thiết bị của người khác', (await call(rq.body.token, 'POST', `sessions/${otherId}/revoke`)).status === 404 || (await call(rq.body.token, 'POST', `sessions/${mineB}/revoke`)).status === 404);

  // ---- xác thực hai lớp
  const T = a.body.token;
  ok('chưa bật 2FA', (await call(T, 'GET', 'auth/2fa')).body.enabled === false);
  const start = await call(T, 'POST', 'auth/2fa/start');
  ok('bắt đầu: có khóa và địa chỉ otpauth', start.status === 200 && /^[A-Z2-7]{16,}$/.test(start.body.secret) && start.body.uri.startsWith('otpauth://totp/'), JSON.stringify(start.body));
  ok('bắt đầu lần nữa: vẫn cùng khóa (cài dở)', (await call(T, 'POST', 'auth/2fa/start')).body.secret === start.body.secret);
  ok('xác nhận sai mã bị từ chối', (await call(T, 'POST', 'auth/2fa/confirm', { code: '000000' })).status === 400);
  // dùng một bước thời gian cố định cho cả bật, thử phát lại và bước kế tiếp; đang ở cuối bước 30 giây thì chờ sang bước mới
  // (trước đây gọi nowStep() mỗi lần nên khi vượt ranh giới, mã "phát lại" thành mã chưa dùng và bài thử hỏng ngẫu nhiên)
  if (30000 - Date.now() % 30000 < 10000) await new Promise(r => setTimeout(r, 30000 - Date.now() % 30000 + 200));
  const step = nowStep();
  const confirm = await call(T, 'POST', 'auth/2fa/confirm', { code: totp(start.body.secret, step) });
  ok('xác nhận đúng mã: nhận 10 mã khôi phục', confirm.status === 200 && confirm.body.recoveryCodes.length === 10, JSON.stringify(confirm.body).slice(0, 150));
  ok('phiên đang dùng không phải đăng nhập lại', (await call(T, 'GET', 'me')).status === 200);
  const st = await call(T, 'GET', 'auth/2fa'); ok('trạng thái: đang bật, còn 10 mã', st.body.enabled === true && st.body.recoveryLeft === 10, JSON.stringify(st.body));
  const noCode = await login(); ok('đăng nhập thiếu mã bị từ chối và đòi mã', noCode.status === 401 && noCode.body.needCode === true, JSON.stringify(noCode.body));
  ok('đăng nhập sai mã bị từ chối', (await login('000000')).status === 401);
  ok('mã vừa dùng để bật không dùng lại được (chống phát lại)', (await login(totp(start.body.secret, step))).status === 401);
  const withNext = await login(totp(start.body.secret, step + 1)); ok('mã bước kế tiếp đăng nhập được', withNext.status === 200, withNext.status + ' ' + JSON.stringify(withNext.body));
  const rc = confirm.body.recoveryCodes[0];
  const withRc = await login(rc); ok('mã khôi phục đăng nhập được', withRc.status === 200, withRc.status);
  ok('mã khôi phục chỉ dùng một lần', (await login(rc)).status === 401);
  ok('còn 9 mã khôi phục sau khi dùng một mã', (await call(T, 'GET', 'auth/2fa')).body.recoveryLeft === 9, JSON.stringify((await call(T, 'GET', 'auth/2fa')).body));
  const bad = await call(T, 'POST', 'auth/2fa/disable', { password: 'sai', code: confirm.body.recoveryCodes[1] });
  ok('tắt với sai mật khẩu bị từ chối', bad.status === 400, bad.status);
  const off = await call(T, 'POST', 'auth/2fa/disable', { password: PW, code: confirm.body.recoveryCodes[2] });
  ok('tắt với mật khẩu và mã khôi phục đúng', off.status === 200 && (await call(T, 'GET', 'auth/2fa')).body.enabled === false, off.status + ' ' + JSON.stringify(off.body));
  ok('tắt xong đăng nhập không cần mã', (await login()).status === 200);

  // ---- tệp đính kèm: quyền và kiểm tra đầu vào
  ok('người đề nghị không thấy tệp đính kèm', (await call(T, 'GET', 'attachments?type=da&id=1')).body.length === 0);
  const adminT = (await call(null, 'POST', 'auth/login', { username: 'admin', password: 'Abc@123', device: 'e2e' })).body.token;
  ok('loại hồ sơ lạ bị từ chối', (await call(adminT, 'GET', 'attachments?type=xyz&id=1')).status === 400);
  ok('quản trị xem được danh sách (có thể rỗng)', Array.isArray((await call(adminT, 'GET', 'attachments?type=tender-plan&id=1')).body));
  ok('tệp không tồn tại: 404', (await call(adminT, 'GET', 'attachments/999999999/download')).status === 404);
  // tìm một tệp có thật của tờ trình chỉ định thầu: lấy số hiệu từ danh sách trên web (số hiệu đổi sau khi gỡ / nạp lại dữ liệu mẫu, không đoán theo dải cố định)
  await adm.goto(B + '/DirectAwards?pageSize=200');
  const daIds = [...new Set((await adm.locator('a[href*="/DirectAwards/Details/"]').evaluateAll(as => as.map(a => a.getAttribute('href')))).map(h => +h.split('/').pop()).filter(Boolean))];
  let real = null; for (const i of daIds) { if (real) break; real = ((await call(adminT, 'GET', 'attachments?type=da&id=' + i)).body || [])[0]; }
  ok('có tệp của tờ trình chỉ định để thử quyền', !!real, 'thiếu dữ liệu mẫu');
  ok('người đề nghị không tải được tệp của tờ trình', !!real && (await call(T, 'GET', `attachments/${real.id}/download`)).status === 403);

  await br.close(); process.exit(res.every(x => x) ? 0 : 1);
})();

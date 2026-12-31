// ===== Song ngữ: chuỗi do JavaScript tạo (ngôn ngữ lấy từ <html lang>) =====
window.eprocT = (function () {
    const en = {
        '-- Hàng ngoài danh mục --': '-- Item not in catalog --', 'Mật khẩu ký': 'Signing password', 'Nhập mật khẩu để ký xác nhận quyết định': 'Enter your password to sign this decision',
        'Không tìm thấy chức năng': 'No matching function', 'Xem tất cả kết quả': 'See all results', 'Chưa có bộ tiêu chí phù hợp': 'No matching criteria set', 'tiêu chí': 'criteria',
        ' (bắt buộc – đạt / không đạt)': ' (mandatory – pass / fail)', 'Tối đa 5 file tài liệu khác.': 'Up to 5 other documents.', 'điểm': 'points', 'đã hết giờ': 'time is up', 'ngày': 'days'
    };
    const isEn = (document.documentElement.lang || 'vi') === 'en';
    return s => isEn && en[s] ? en[s] : s;
})();

// ===== Bộ soạn dòng chứng từ (PR / RFQ / PO) =====
(function () {
    const table = document.querySelector('table.line-editor');
    if (!table) return;
    const items = JSON.parse(table.getAttribute('data-items') || '[]');
    const showPrice = table.getAttribute('data-show-price') === '1';
    const tbody = table.querySelector('tbody');
    const fmt = n => Math.round(n).toLocaleString('vi-VN');
    const num = el => parseFloat(el && el.value ? el.value : '0') || 0;

    function fill(sel) {
        const cur = sel.getAttribute('data-value') || sel.value;
        sel.innerHTML = '<option value="">' + eprocT('-- Hàng ngoài danh mục --') + '</option>' +
            items.map(i => `<option value="${i.id}">${i.code} – ${i.name}</option>`).join('');
        if (cur) sel.value = cur;
    }
    function recalc() {
        let sum = 0;
        tbody.querySelectorAll('tr.line').forEach((tr, i) => {
            tr.querySelector('.idx').textContent = i + 1;
            if (!showPrice) return;
            const t = num(tr.querySelector('[data-f=Quantity]')) * num(tr.querySelector('[data-f=Price]'));
            tr.querySelector('.total').textContent = fmt(t);
            sum += t;
        });
        const s = table.querySelector('[data-sum]');
        if (s) s.textContent = fmt(sum);
        document.dispatchEvent(new CustomEvent('lines-changed', { detail: sum }));
    }
    tbody.querySelectorAll('select.item-select').forEach(fill);
    document.querySelector('[data-add-line]').addEventListener('click', () => {
        const tr = tbody.querySelector('tr.line').cloneNode(true);
        tr.querySelectorAll('input').forEach(i => i.value = i.getAttribute('data-f') === 'Quantity' ? '1' : (i.getAttribute('data-f') === 'Price' ? '0' : ''));
        const sel = tr.querySelector('select'); sel.removeAttribute('data-value'); fill(sel); sel.value = '';
        tbody.appendChild(tr); recalc();
    });
    tbody.addEventListener('click', e => {
        if (!e.target.classList.contains('remove-line')) return;
        if (tbody.querySelectorAll('tr.line').length > 1) e.target.closest('tr').remove();
        else e.target.closest('tr').querySelectorAll('input').forEach(i => i.value = '');
        recalc();
    });
    tbody.addEventListener('change', e => {
        if (!e.target.classList.contains('item-select')) return;
        const it = items.find(x => String(x.id) === e.target.value);
        if (!it) return;
        const tr = e.target.closest('tr');
        tr.querySelector('[data-f=Description]').value = it.name;
        tr.querySelector('[data-f=Unit]').value = it.unit;
        const p = tr.querySelector('[data-f=Price]');
        if (p && (!p.value || p.value === '0')) p.value = it.price;
        recalc();
    });
    document.addEventListener('input', e => { if (e.target.classList.contains('calc')) recalc(); });
    // Gợi ý khi chọn hàng / đổi đơn giá: trùng đề nghị, PO chưa giao, tồn kho, hợp đồng khung, giá mua trước đây
    const hintsUrl = table.getAttribute('data-hints-url');
    if (hintsUrl) {
        const docId = table.getAttribute('data-doc-id') || '';
        const timers = new WeakMap();
        async function hint(tr) {
            const item = tr.querySelector('select.item-select').value;
            let box = tr.querySelector('.item-hint');
            if (!item) { if (box) box.remove(); return; }
            const p = tr.querySelector('[data-f=Price]');
            const u = tr.querySelector('[data-f=Unit]');
            const url = hintsUrl + '?itemId=' + encodeURIComponent(item) + '&docId=' + encodeURIComponent(docId) + (p ? '&price=' + encodeURIComponent(p.value || '0') : '')
                + (u ? '&unit=' + encodeURIComponent(u.value || '') : '')
                + (document.querySelector('[name=NeededDate]') ? '&needed=' + encodeURIComponent(document.querySelector('[name=NeededDate]').value || '') : '');
            try {
                const r = await fetch(url, { headers: { Accept: 'application/json' } });
                if (!r.ok) return;
                const d = await r.json();
                if (!box) { box = document.createElement('div'); box.className = 'item-hint small mt-1'; tr.querySelector('[data-f=Description]').parentElement.appendChild(box); }
                box.innerHTML = '';
                (d.messages || []).forEach(m => { const el = document.createElement('div'); el.className = 'text-warning-emphasis'; el.textContent = '⚠ ' + m; box.appendChild(el); });
                if (d.price) { const el = document.createElement('div'); el.className = 'text-muted'; el.textContent = d.price; box.appendChild(el); }
            } catch (_) { /* gợi ý không bắt buộc */ }
        }
        tbody.addEventListener('change', e => { if (e.target.classList.contains('item-select')) hint(e.target.closest('tr')); });
        tbody.addEventListener('input', e => {
            const f = e.target.getAttribute('data-f');
            if (f !== 'Price' && f !== 'Unit') return;
            const tr = e.target.closest('tr'); clearTimeout(timers.get(tr)); timers.set(tr, setTimeout(() => hint(tr), 500));
        });
        tbody.querySelectorAll('tr.line').forEach(tr => { if (tr.querySelector('select.item-select').value) hint(tr); });
    }
    // Đặt tên Lines[i].Field liên tục trước khi gửi để model binding đọc đúng
    table.closest('form').addEventListener('submit', () => {
        tbody.querySelectorAll('tr.line').forEach((tr, i) =>
            tr.querySelectorAll('[data-f]').forEach(el => el.name = `Lines[${i}].${el.getAttribute('data-f')}`));
    });
    recalc();
})();

// Ký xác nhận quyết định: tự thêm ô mật khẩu vào mọi form duyệt / từ chối (máy chủ kiểm tra bắt buộc)
(function () {
    if (document.body.dataset.sign !== '1') return;
    document.querySelectorAll('form').forEach(f => {
        const action = (f.getAttribute('action') || '').split('?')[0];
        if (!/\/(Decide|DecidePlan|DecideResult|DecideAmendment|DecideChange|DecideSettlement|DecidePriceAdjustment|Appraise)(\/\d+)?$/.test(action) || f.querySelector('[name=signPassword]')) return;
        const input = document.createElement('input');
        input.type = 'password'; input.name = 'signPassword'; input.required = true; input.autocomplete = 'current-password';
        input.className = 'form-control form-control-sm sign-password'; input.placeholder = eprocT('Mật khẩu ký'); input.title = eprocT('Nhập mật khẩu để ký xác nhận quyết định');
        const btn = f.querySelector('button');
        btn ? btn.before(input) : f.appendChild(input);
    });
})();

// ===== Menu trái: rút gọn (chỉ icon) / mở rộng / ẩn, nhớ trạng thái nhóm, tìm nhanh =====
// Máy tính (≥ 992px): nút ☰ đổi đầy đủ ↔ rút gọn; nút « trên logo rút gọn; nút "Ẩn" ẩn hẳn; Ctrl+B ẩn / hiện. Điện thoại: ☰ mở menu trượt.
(function () {
    const body = document.body, sidebar = document.querySelector('.sidebar');
    if (!sidebar) return;
    const KEY = 'eproc.nav', GKEY = 'eproc.navGroups';
    const desktop = () => window.matchMedia('(min-width: 992px)').matches;
    const state = () => body.classList.contains('nav-hidden') ? 'hidden' : body.classList.contains('nav-mini') ? 'mini' : 'full';
    function set(s) {
        body.classList.remove('nav-mini', 'nav-hidden');
        if (s !== 'full') body.classList.add('nav-' + s);
        try { localStorage.setItem(KEY, s); } catch (e) { }
    }
    const on = (sel, fn) => document.querySelectorAll(sel).forEach(b => b.addEventListener('click', fn));
    on('[data-nav-toggle]', () => desktop() ? set(state() === 'full' ? 'mini' : 'full') : body.classList.toggle('nav-open'));
    on('[data-nav-mini]', () => desktop() ? set(state() === 'mini' ? 'full' : 'mini') : body.classList.remove('nav-open'));
    on('[data-nav-hide]', () => desktop() ? set('hidden') : body.classList.remove('nav-open'));
    document.querySelector('.nav-backdrop')?.addEventListener('click', () => body.classList.remove('nav-open'));
    document.addEventListener('keydown', e => {
        if (!(e.ctrlKey || e.metaKey) || e.key.toLowerCase() !== 'b' || e.target.closest('input, textarea, select, [contenteditable]')) return;
        e.preventDefault();
        if (desktop()) set(state() === 'hidden' ? 'full' : 'hidden'); else body.classList.toggle('nav-open');
    });

    // Nhóm menu: nhớ đóng / mở; nhóm chứa trang đang xem luôn mở
    const groups = [...sidebar.querySelectorAll('details[data-key]')];
    let saved = {};
    try { saved = JSON.parse(localStorage.getItem(GKEY) || '{}'); } catch (e) { }
    const save = () => { saved = Object.fromEntries(groups.map(d => [d.dataset.key, d.open])); try { localStorage.setItem(GKEY, JSON.stringify(saved)); } catch (e) { } };
    const hasActive = d => !!d.querySelector('a.active');
    // Chế độ gọn (accordion): chỉ mở một nhóm cấp 1; mở nhóm này thì các nhóm khác thu lại
    const accordion = () => document.documentElement.dataset.accordion === '1';
    groups.forEach(d => {
        if (hasActive(d)) d.open = true;
        else if (accordion() && d.classList.contains('nav-tree')) d.open = false;
        else if (d.dataset.key in saved) d.open = saved[d.dataset.key];
        d.addEventListener('toggle', () => {
            if (searching) return;
            if (accordion() && d.open && d.classList.contains('nav-tree'))
                groups.forEach(o => { if (o !== d && o.classList.contains('nav-tree') && o.open) o.open = false; });
            save();
        });
    });
    on('[data-nav-expand-all]', () => { groups.forEach(d => d.open = true); save(); });
    on('[data-nav-collapse-all]', () => { groups.forEach(d => d.open = hasActive(d)); save(); });

    // Chú thích khi menu rút gọn (chỉ còn icon)
    sidebar.querySelectorAll('nav a, nav summary').forEach(el => {
        const t = el.querySelector('span')?.textContent.trim();
        if (t && !el.title) el.title = t;
    });

    // Tìm nhanh chức năng: lọc mục, tự mở nhóm chứa mục khớp
    let searching = false;
    const box = document.getElementById('nav-search');
    box?.addEventListener('input', () => {
        const k = box.value.trim().toLocaleLowerCase('vi');
        searching = k.length > 0;
        const links = [...sidebar.querySelectorAll('nav a')];
        links.forEach(a => a.classList.toggle('nav-hit-hidden', searching && !a.textContent.toLocaleLowerCase('vi').includes(k)));
        // Gõ trúng tên nhóm → hiện cả nhóm
        if (searching) groups.forEach(d => { if (d.querySelector(":scope > summary").textContent.toLocaleLowerCase("vi").includes(k)) d.querySelectorAll("a").forEach(a => a.classList.remove("nav-hit-hidden")); });
        sidebar.querySelectorAll('nav .nav-group').forEach(g => g.classList.toggle('nav-hit-hidden', searching));
        [...groups].reverse().forEach(d => {
            const any = !!d.querySelector('a:not(.nav-hit-hidden)');
            d.classList.toggle('nav-hit-hidden', searching && !any);
            if (searching && any) d.open = true;
        });
        if (!searching) groups.forEach(d => d.open = hasActive(d) || (accordion() && d.classList.contains('nav-tree') ? false : d.dataset.key in saved ? saved[d.dataset.key] : true));
    });
    // Tìm chứng từ, nhà cung cấp, hàng hóa (gợi ý khi gõ từ 2 ký tự; Enter mở trang kết quả khi không có chức năng khớp)
    const docOut = document.getElementById('nav-doc-results');
    let docTimer = 0, docSeq = 0;
    const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
    function docSearch() {
        if (!docOut) return;
        const q = box.value.trim(), seq = ++docSeq;
        clearTimeout(docTimer);
        if (q.length < 2) { docOut.hidden = true; docOut.innerHTML = ''; return; }
        docTimer = setTimeout(async () => {
            try {
                const r = await fetch('/Search/Suggest?q=' + encodeURIComponent(q), { headers: { Accept: 'application/json' } });
                if (!r.ok || seq !== docSeq) return;
                const groups = await r.json();
                docOut.innerHTML = groups.map(g => '<div class="nav-doc-group">' + esc(g.label) + '</div>' + g.hits.map(h =>
                    '<a class="nav-doc-hit" href="' + esc(h.url) + '"><b>' + esc(h.number) + '</b> ' + esc(h.title) + (h.status ? ' <span class="nav-doc-status">' + esc(h.status) + '</span>' : '') + '</a>').join('')).join('')
                    + '<a class="nav-doc-all" href="/Search?q=' + encodeURIComponent(q) + '">' + esc(eprocT('Xem tất cả kết quả')) + '</a>';
                docOut.hidden = false;
            } catch { /* gợi ý không thiết yếu */ }
        }, 250);
    }
    box?.addEventListener('input', docSearch);
    box?.addEventListener('keydown', e => {
        if (e.key === 'Enter') {
            const first = sidebar.querySelector('nav a:not(.nav-hit-hidden)');
            if (first) { e.preventDefault(); location.href = first.href; }
            else if (box.value.trim().length >= 2) { e.preventDefault(); location.href = '/Search?go=true&q=' + encodeURIComponent(box.value.trim()); }
        }
        if (e.key === 'Escape') { box.value = ''; box.dispatchEvent(new Event('input')); if (docOut) docOut.hidden = true; }
    });
    document.addEventListener('click', e => { if (docOut && !e.target.closest('.nav-search')) docOut.hidden = true; });
    // Mục đang xem nằm ngoài vùng nhìn thấy của menu → cuộn tới giữa
    const act = sidebar.querySelector('nav a.active'), navEl = sidebar.querySelector('nav');
    if (act && navEl) {
        const a = act.getBoundingClientRect(), n = navEl.getBoundingClientRect();
        if (a.bottom > n.bottom || a.top < n.top) navEl.scrollTop += a.top - n.top - n.height / 2 + a.height / 2;
    }
})();

// ===== Giao diện: áp dụng tùy chọn (dùng cho xem trước ở trang Giao diện) + menu ngang trên / dưới =====
window.eprocUi = {
    apply(p) {
        const h = document.documentElement;
        if (p.nav) h.dataset.nav = p.nav;
        if (p.menu) h.dataset.menu = p.menu;
        if (p.accordion !== undefined) h.dataset.accordion = p.accordion ? '1' : '0';
        if (p.color) { h.style.setProperty('--accent', p.color); document.querySelector('meta[name=theme-color]')?.setAttribute('content', p.color); }
        if (p.fontStack) h.style.setProperty('--font', p.fontStack);
        if (p.size) h.style.fontSize = p.size + 'px';
        let link = document.getElementById('ui-font');
        if (p.fontHref) {
            if (!link) { link = document.createElement('link'); link.rel = 'stylesheet'; link.id = 'ui-font'; document.head.appendChild(link); }
            if (link.getAttribute('href') !== p.fontHref) link.href = p.fontHref;
        }
        this.dropDirection();
        if (typeof fitHorizontalNav === "function") requestAnimationFrame(fitHorizontalNav);   // xem trước giao diện: đổi vị trí menu, phông, cỡ chữ
    },
    // Menu ở dưới: danh sách thả lên trên
    dropDirection() {
        const up = document.documentElement.dataset.nav === 'bottom';
        document.querySelectorAll('.hnav .dropdown').forEach(d => { d.classList.toggle('dropup', up); d.classList.toggle('dropdown', !up); });
    }
};
// Menu ngang luôn một hàng: thu khoảng cách → lối tắt còn biểu tượng → đưa các nhóm cuối vào "Thêm"
function fitHorizontalNav() {
    const nav = document.querySelector('.hnav');
    if (!nav || !nav.offsetWidth) return;   // đang dùng menu dọc
    const menu = nav.querySelector('.hnav-menu'), more = menu.querySelector('.hnav-more'), cols = more.querySelector('.hnav-cols');
    const items = [...menu.children].filter(li => li !== more);
    nav.classList.remove('hnav-compact', 'hnav-iconic');
    items.forEach(li => li.classList.remove('d-none'));
    more.classList.add('d-none');
    cols.replaceChildren();
    const fits = () => {
        const last = [...menu.children].filter(li => !li.classList.contains('d-none')).pop();
        return !last || last.getBoundingClientRect().right <= menu.getBoundingClientRect().right + 0.5;
    };
    if (fits()) return;
    nav.classList.add('hnav-compact');
    if (fits()) return;
    nav.classList.add('hnav-iconic');
    if (fits()) return;
    more.classList.remove('d-none');
    const hidden = [];
    for (let i = items.length - 1; i >= 0 && !fits(); i--) {
        items[i].classList.add('d-none');
        if (items[i].classList.contains('dropdown') || items[i].classList.contains('dropup')) hidden.unshift(items[i]);
    }
    hidden.forEach(li => {
        const col = document.createElement('div'); col.className = 'hnav-col';
        const head = document.createElement('h6'); head.className = 'dropdown-header';
        head.textContent = li.querySelector(':scope > .hnav-link').textContent.trim();
        col.append(head, ...[...li.querySelectorAll('.dropdown-menu .dropdown-item')].map(a => a.cloneNode(true)));
        cols.append(col);
    });
    more.querySelector(':scope > .hnav-link').classList.toggle('active', hidden.some(li => li.querySelector(':scope > .hnav-link.active')));
}

(function () {
    const hnav = document.querySelector('.hnav');
    if (!hnav) return;
    window.eprocUi.dropDirection();
    // Tìm chức năng trong menu ngang
    const box = document.getElementById('hnav-search'), out = document.getElementById('hnav-results');
    const links = [...hnav.querySelectorAll('.hnav-menu a')];
    const btn = hnav.querySelector('.hnav-search-btn');
    btn?.addEventListener('shown.bs.dropdown', () => box.focus());
    box?.addEventListener('input', () => {
        const k = box.value.trim().toLocaleLowerCase('vi');
        out.innerHTML = '';
        if (!k) return;
        links.filter(a => a.textContent.toLocaleLowerCase('vi').includes(k)).slice(0, 12).forEach(a => {
            const c = a.cloneNode(true); c.className = 'dropdown-item'; out.appendChild(c);
        });
        if (!out.children.length) out.innerHTML = '<div class="small text-muted px-2 py-1">' + eprocT('Không tìm thấy chức năng') + '</div>';
    });
    box?.addEventListener('keydown', e => {
        if (e.key === 'Enter') {
            const a = out.querySelector('a');
            if (a) { e.preventDefault(); location.href = a.href; }
            else if (box.value.trim().length >= 2) { e.preventDefault(); location.href = '/Search?go=true&q=' + encodeURIComponent(box.value.trim()); }   // không có chức năng khớp: tìm chứng từ
        }
    });
    // đo lại khi đổi kích thước cửa sổ và khi phông chữ tải xong (làm đổi bề rộng chữ)
    let pending = 0;
    const refit = () => { cancelAnimationFrame(pending); pending = requestAnimationFrame(fitHorizontalNav); };
    fitHorizontalNav();
    window.addEventListener('resize', refit);
    window.addEventListener('load', refit);
    document.fonts?.ready.then(refit);
})();

// ===== Chèn tiêu chí từ thư viện bộ tiêu chí (sơ tuyển, hồ sơ mời thầu) =====
document.querySelectorAll('.crit-picker').forEach(async box => {
    const sel = box.querySelector('select'), btn = box.querySelector('button');
    let sets = [];
    try { sets = await (await fetch(box.dataset.url + '?kinds=' + encodeURIComponent(box.dataset.kinds) + (box.dataset.fields ? '&fields=' + encodeURIComponent(box.dataset.fields) : ''), { credentials: 'same-origin' })).json(); } catch (e) { }
    if (!sets.length) { sel.options[0].text = eprocT('Chưa có bộ tiêu chí phù hợp'); sel.disabled = true; return; }
    // bộ đúng lĩnh vực của gói (match = 0) đánh dấu ★ và đã xếp đầu; bộ của lĩnh vực khác ghi rõ lĩnh vực
    sets.forEach(s => sel.add(new Option((s.match === 0 ? '★ ' : '') + s.name + ' (' + s.items.length + ' ' + eprocT('tiêu chí') + ')' + (s.match === 2 && s.fields.length ? ' – ' + s.fields.join(', ') : ''), s.id)));
    sel.addEventListener('change', () => btn.disabled = !sel.value);
    btn.addEventListener('click', () => {
        const s = sets.find(x => String(x.id) === sel.value); if (!s) return;
        const target = document.querySelector(box.dataset.target);
        if (box.dataset.mode === 'text') {
            const text = s.items.map((i, n) => (n + 1) + '. ' + i.name + (i.isMandatory ? ' (bắt buộc – đạt / không đạt)' : i.maxScore > 0 ? ' (' + i.maxScore + ' điểm)' : '') + (i.requirement ? ': ' + i.requirement : '')).join('\n');
            target.value = target.value.trim() ? target.value.trimEnd() + '\n' + text : text;
            target.dispatchEvent(new Event('input'));
        } else {
            // Bảng tiêu chí: điền vào dòng trống, thiếu thì nhân bản dòng cuối (đánh lại chỉ số)
            const tbody = target.tBodies[0];
            const empty = () => [...tbody.rows].filter(r => !r.querySelector('input[name$=".Name"]').value.trim());
            s.items.forEach(it => {
                let r = empty()[0];
                if (!r) {
                    r = tbody.rows[tbody.rows.length - 1].cloneNode(true); tbody.appendChild(r);
                    const idx = tbody.rows.length - 1;
                    r.querySelectorAll('[name]').forEach(el => el.name = el.name.replace(/\[\d+\]/, '[' + idx + ']'));
                    if (r.cells[0] && /^\d+$/.test(r.cells[0].textContent.trim())) r.cells[0].textContent = idx + 1;
                }
                const f = n => r.querySelector('[name$=".' + n + '"]:not([type=hidden])');
                f('Name').value = it.name; f('Requirement').value = it.requirement || '';
                f('IsMandatory').checked = it.isMandatory; f('MaxScore').value = it.maxScore;
                const d = f('DocumentType'); if (d) d.value = it.documentType ?? '';
            });
        }
        sel.value = ''; btn.disabled = true;
    });
});

// Đếm ngược: <span data-countdown="số giây còn lại"> (tính từ server, không phụ thuộc múi giờ máy khách)
(function () {
    const els = document.querySelectorAll('[data-countdown]');
    if (!els.length) return;
    const start = Date.now();
    function tick() {
        els.forEach(el => {
            const left = Math.max(0, Math.floor(parseInt(el.getAttribute('data-countdown'), 10) - (Date.now() - start) / 1000));
            const d = Math.floor(left / 86400), h = Math.floor(left % 86400 / 3600), m = Math.floor(left % 3600 / 60), s = left % 60;
            el.textContent = left === 0 ? eprocT('đã hết giờ') : (d ? d + ' ' + eprocT('ngày') + ' ' : '') + String(h).padStart(2, '0') + ':' + String(m).padStart(2, '0') + ':' + String(s).padStart(2, '0');
            el.classList.toggle('text-danger', left < 86400);
        });
    }
    tick();
    setInterval(tick, 1000);
})();

// Chèn căn cứ từ danh mục Quyết định: <select class="decision-picker" data-target="id ô nhập">
document.addEventListener('change', function (e) {
    const sel = e.target;
    if (!sel.classList || !sel.classList.contains('decision-picker') || !sel.value) return;
    const box = document.getElementById(sel.getAttribute('data-target'));
    if (box) {
        const cur = box.value.trim();
        if (!cur.includes(sel.value)) box.value = cur ? cur + (box.tagName === 'TEXTAREA' ? '\n' : '; ') + sel.value : sel.value;
    }
    sel.value = '';
});

// ===== Ô nhập tiền: <input data-money> hiện 1.000.000 khi gõ; data-money="decimal" cho phép phần lẻ sau dấu phẩy (1.234,56 – ngoại tệ).
//       Trước khi gửi form: bỏ dấu chấm, dấu phẩy thành dấu chấm (máy chủ nhận số thuần kiểu 1234.56) =====
(function () {
    function fmt(v) { var d = String(v == null ? '' : v).replace(/[^\d]/g, '').replace(/^0+(?=\d)/, ''); return d ? d.replace(/\B(?=(\d{3})+(?!\d))/g, '.') : ''; }
    function fmtDec(v) {
        var s = String(v == null ? '' : v).replace(/[^\d,]/g, '');
        var i = s.indexOf(',');
        if (i < 0) return fmt(s);
        var head = fmt(s.slice(0, i)) || '0', frac = s.slice(i + 1).replace(/,/g, '').slice(0, 2);
        return head + ',' + frac;
    }
    function parse(v) { return parseFloat(String(v == null ? '' : v).replace(/\./g, '').replace(',', '.')) || 0; }
    function bind(el) {
        if (el.dataset.moneyBound === '1') return;
        var dec = el.getAttribute('data-money') === 'decimal';
        el.dataset.moneyBound = '1'; el.type = 'text'; el.inputMode = dec ? 'decimal' : 'numeric'; el.autocomplete = 'off'; el.removeAttribute('step'); el.removeAttribute('min'); el.removeAttribute('max');
        // giá trị máy chủ đổ vào dạng 1234.5 (dấu chấm thập phân, không phân cách nghìn)
        var raw = String(el.value || '');
        if (dec) { raw = raw.replace('.', ','); if (/,0*$/.test(raw)) raw = raw.replace(/,0*$/, ''); }
        el.value = dec ? fmtDec(raw) : fmt(raw.replace(/[.,]\d*$/, ''));
        el.addEventListener('input', function () {
            var pos = el.selectionStart, before = el.value.length;
            el.value = dec ? fmtDec(el.value) : fmt(el.value);
            var p = Math.max(0, pos + el.value.length - before);
            try { el.setSelectionRange(p, p); } catch (e) { }
        });
        var form = el.form;
        if (form && form.dataset.moneyForm !== '1') {
            form.dataset.moneyForm = '1';
            form.addEventListener('submit', function () { form.querySelectorAll('[data-money]').forEach(function (i) { i.value = String(i.value).replace(/\./g, '').replace(',', '.'); }); });
        }
    }
    function bindAll(root) { (root || document).querySelectorAll('input[data-money]').forEach(bind); }
    window.eprocMoney = { format: fmt, formatDecimal: fmtDec, parse: parse, bindAll: bindAll };
    bindAll();
})();

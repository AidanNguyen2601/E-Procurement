// ===== Lưới (table): ẩn / hiện cột, kéo thả đổi vị trí cột, kéo mép phải tiêu đề đổi độ rộng, phân trang =====
// Tự áp dụng cho mọi <table class="table"> có một dòng tiêu đề (thead), không có ô nhập liệu.
//  - Bảng có dòng gộp ô (dòng tổng, dòng nhóm…) vẫn ẩn / hiện và đổi độ rộng được; đổi vị trí cột chỉ khi mọi dòng đều đủ ô.
//  - Phân trang phía trình duyệt khi bảng có nhiều dòng (mặc định 25 dòng / trang, chọn 10 / 25 / 50 / 100 / Tất cả).
// Loại trừ một bảng bằng data-grid="off" (cả phân trang), chỉ tắt phân trang bằng data-paging="off".
// Bảng danh sách có ô nhập / ô tích trong dòng: khai báo data-grid="on"; cột chứa ô nhập không ẩn được (tránh gửi thiếu dữ liệu mà không thấy).
// Tùy chọn (cột, độ rộng, số dòng / trang) nhớ theo tài khoản khi trang có #grid-prefs (người dùng nội bộ), nếu không thì theo trình duyệt.
// Khóa nhớ = đường dẫn (mã hồ sơ thay bằng #) + tiêu đề cột, nên mọi trang chi tiết cùng loại dùng chung một thiết lập.
(function () {
    const tr = {
        'Cột': 'Columns', 'Hiện / ẩn cột': 'Show / hide columns', 'Đặt lại': 'Reset',
        'Kéo tiêu đề để đổi vị trí, kéo mép phải để đổi độ rộng': 'Drag a header to move the column, drag its right edge to resize',
        'Kéo mép phải để đổi độ rộng': 'Drag the right edge to resize',
        '(cột thao tác)': '(actions column)', 'Luôn giữ lại ít nhất một cột': 'Keep at least one column visible',
        'Xuất Excel': 'Export Excel', 'Xuất bảng này ra Excel (các cột đang hiện, mọi dòng)': 'Export this table to Excel (visible columns, all rows)', 'Không có dữ liệu để xuất': 'Nothing to export', 'Xuất Excel thất bại': 'Excel export failed',
        'dòng / trang': 'rows / page', 'Tất cả': 'All', 'Trang trước': 'Previous page', 'Trang sau': 'Next page',
        'Kéo thả tiêu đề để đổi vị trí cột': 'Drag headers to reorder columns', 'Nhấp đúp mép cột để trả về độ rộng gốc': 'Double-click a column edge to restore its width',
        'Chuyển lên trước': 'Move left', 'Chuyển ra sau': 'Move right', 'Cột có ô nhập liệu – không ẩn được': 'This column has input fields – it cannot be hidden'
    };
    const isEn = (document.documentElement.lang || 'vi') === 'en';
    const L = s => isEn && tr[s] ? tr[s] : s;
    const nf = new Intl.NumberFormat(isEn ? 'en-US' : 'vi-VN');

    const local = k => { try { return JSON.parse(localStorage.getItem(k) || 'null'); } catch (e) { return null; } };
    const keepLocal = (k, v) => { try { v ? localStorage.setItem(k, JSON.stringify(v)) : localStorage.removeItem(k); } catch (e) { } };

    // --- nơi lưu: theo tài khoản (máy chủ nhúng sẵn #grid-prefs) hoặc theo trình duyệt (cổng NCC, trang công khai) ---
    let server = null;
    try { const el = document.getElementById('grid-prefs'); if (el) server = JSON.parse(el.textContent || '{}'); } catch (e) { }
    const csrf = () => document.querySelector('meta[name=csrf]')?.content;

    function save(k, v) {
        if (!server) { keepLocal(k, v); return; }
        if (v) server[k] = v; else delete server[k];
        const body = new URLSearchParams({ key: k, json: v ? JSON.stringify(v) : '', __RequestVerificationToken: csrf() || '' });
        // gửi lỗi (mất mạng, hết phiên) thì giữ tạm trên trình duyệt
        fetch('/GridPrefs/Save', { method: 'POST', body, keepalive: true, credentials: 'same-origin' })
            .then(r => keepLocal(k, r.ok ? null : v)).catch(() => keepLocal(k, v));
    }

    function load(k, legacy) {
        if (!server) return local(k) || (legacy ? local(legacy) : null);
        if (server[k]) return server[k];
        // thiết lập cũ còn trên trình duyệt: chuyển một lần lên tài khoản rồi xóa để người khác dùng chung máy không nhận theo
        const old = local(k) || (legacy ? local(legacy) : null);
        if (old) { keepLocal(k, null); if (legacy) keepLocal(legacy, null); save(k, old); }
        return old;
    }

    const controls = 'input:not([type=hidden]), select, textarea';

    /** Vị trí cột (tính cả gộp dòng / gộp cột) của từng ô: ghi vào _ci, _span0. Trả về false nếu có dòng không khớp số cột n */
    function mapCells(rows, n) {
        const busy = [];                                        // busy[c] = số dòng tiếp theo còn bị ô gộp dòng phía trên chiếm
        for (const r of rows) {
            if (isSpanRow(r, n)) { busy.length = 0; continue; }
            let ci = 0;
            const taken = busy.map(x => x > 0);
            for (let i = 0; i < busy.length; i++) if (busy[i] > 0) busy[i]--;
            for (const c of r.cells) {
                while (taken[ci]) ci++;
                c._ci = ci; c._span0 = c._span0 || c.colSpan;
                if (c.rowSpan > 1) for (let k = ci; k < ci + c._span0; k++) busy[k] = c.rowSpan - 1;
                ci += c._span0;
            }
            while (taken[ci]) ci++;
            if (ci !== n) return false;
        }
        return true;
    }

    const bodyRows = table => [...table.tBodies].flatMap(b => [...b.rows]);
    const isSpanRow = (r, n) => r.cells.length === 1 && r.cells[0].colSpan >= n;

    function eligible(table) {
        if (table.dataset.grid === 'off' || table.classList.contains('line-editor')) return null;
        if (!table.tHead || table.tHead.rows.length !== 1) return null;
        const head = table.tHead.rows[0];
        const n = head.cells.length;
        if (n < 2) return null;
        for (const c of head.cells) if (c.colSpan > 1 || c.rowSpan > 1) return null;
        const rows = bodyRows(table).concat(table.tFoot ? [...table.tFoot.rows] : []);
        if (rows.length === 0) return null;
        if (!mapCells(rows, n)) return null;
        let regular = true;
        const locked = new Set();                                   // cột có ô nhập liệu
        for (const r of rows) {
            if (isSpanRow(r, n)) continue;                          // dòng "chưa có dữ liệu" / tiêu đề nhóm gộp cả dòng
            for (const c of r.cells) {
                if (c.querySelector(controls)) {
                    if (table.dataset.grid !== 'on') return null;   // bảng biểu mẫu: không đụng tới
                    for (let k = c._ci; k < c._ci + c._span0; k++) locked.add(k);
                }
                if (c.colSpan > 1 || c.rowSpan > 1) regular = false;
            }
        }
        return { head, rows, n, regular, locked };
    }

    function svgCols() {
        return '<svg viewBox="0 0 16 16" width="13" height="13" fill="currentColor" aria-hidden="true"><path d="M1 2.5A1.5 1.5 0 0 1 2.5 1h2A1.5 1.5 0 0 1 6 2.5v11A1.5 1.5 0 0 1 4.5 15h-2A1.5 1.5 0 0 1 1 13.5v-11zm5 0A1.5 1.5 0 0 1 7.5 1h1A1.5 1.5 0 0 1 10 2.5v11A1.5 1.5 0 0 1 8.5 15h-1A1.5 1.5 0 0 1 6 13.5v-11zm5 0A1.5 1.5 0 0 1 12.5 1h1A1.5 1.5 0 0 1 15 2.5v11a1.5 1.5 0 0 1-1.5 1.5h-1A1.5 1.5 0 0 1 11 13.5v-11z"/></svg>';
    }

    /** Khung bọc bảng (cuộn ngang) + thanh công cụ phía trên + chỗ đặt phân trang phía dưới */
    function frame(table) {
        if (table._frame) return table._frame;
        let host = table.parentElement;
        if (!host.classList.contains('table-responsive')) {
            host = document.createElement('div');
            host.className = 'grid-host-wrap';
            table.parentElement.insertBefore(host, table);
            host.appendChild(table);
        }
        host.classList.add('grid-host');
        const bar = document.createElement('div'); bar.className = 'grid-bar';
        host.parentElement.insertBefore(bar, host);
        const foot = document.createElement('div'); foot.className = 'grid-foot';
        host.parentElement.insertBefore(foot, host.nextSibling);
        return (table._frame = { host, bar, foot });
    }

    // ------------------------------------------------------------------ cột: ẩn / hiện, thứ tự, độ rộng
    function initColumns(table, key, legacy) {
        const info = eligible(table);
        if (!info) return;
        const { head, rows, n, regular, locked } = info;
        const spanRows = rows.filter(r => isSpanRow(r, n));
        const dataRows = rows.filter(r => !spanRows.includes(r));
        mapCells([head], n);
        const headers = [...head.cells];
        const label = i => (headers[i].textContent || '').replace(/\s+/g, ' ').trim() || L('(cột thao tác)');
        let resizing = false;

        let st = load(key, legacy) || {};
        let order = regular && Array.isArray(st.order) && st.order.length === n && st.order.every(x => Number.isInteger(x) && x >= 0 && x < n) && new Set(st.order).size === n ? st.order : [...Array(n).keys()];
        let hidden = new Set(Array.isArray(st.hidden) ? st.hidden.filter(x => x >= 0 && x < n) : []);
        let widths = st.widths && typeof st.widths === 'object' ? st.widths : {};
        locked.forEach(x => hidden.delete(x));
        if (hidden.size >= n) hidden = new Set();

        const { bar } = frame(table);
        table.classList.add('grid-enhanced');
        if (!regular) table.classList.add('grid-fixed-order');

        const persist = () => {
            const def = order.every((x, i) => x === i) && hidden.size === 0 && Object.keys(widths).length === 0;
            const prev = load(key) || {};
            const v = def ? {} : { order: [...order], hidden: [...hidden], widths: { ...widths } };
            if (prev.pageSize) v.pageSize = prev.pageSize;
            save(key, Object.keys(v).length ? v : null);
        };

        function apply() {
            for (const r of [head, ...dataRows]) {
                if (regular) {
                    const byCi = [...r.cells].sort((a, b) => a._ci - b._ci);
                    // chỉ dời ô khi thứ tự thực sự khác (không xáo DOM của bảng có biểu mẫu khi chưa cần)
                    if (order.some((ci, i) => r.cells[i] !== byCi[ci])) for (const ci of order) r.appendChild(byCi[ci]);
                    for (const c of r.cells) c.classList.toggle('grid-hide', hidden.has(c._ci));
                } else {
                    // dòng có gộp ô: giảm số cột gộp theo các cột bị ẩn nằm trong ô; ẩn ô khi mọi cột của nó đều ẩn
                    for (const c of r.cells) {
                        let h = 0;
                        for (let k = c._ci; k < c._ci + c._span0; k++) if (hidden.has(k)) h++;
                        c.classList.toggle('grid-hide', h === c._span0);
                        if (h < c._span0) c.colSpan = c._span0 - h;
                    }
                }
            }
            const visible = n - hidden.size;
            for (const r of spanRows) r.cells[0].colSpan = visible;
            head.querySelectorAll('.grid-last').forEach(c => c.classList.remove('grid-last'));
            const vis = [...head.cells].filter(c => !hidden.has(c._ci));
            if (vis.length) vis[vis.length - 1].classList.add('grid-last');
            if (Object.keys(widths).length) {
                table.style.tableLayout = 'fixed';
                let sum = 0;
                for (const th of head.cells) {
                    const w = widths[th._ci];
                    th.style.width = w ? w + 'px' : '';
                    if (!hidden.has(th._ci)) sum += w || th.offsetWidth || 120;
                }
                table.style.width = sum + 'px'; table.style.maxWidth = 'none';
            } else {
                table.style.tableLayout = ''; table.style.width = ''; table.style.maxWidth = '';
                for (const th of head.cells) th.style.width = '';
            }
        }

        // --- kéo mép phải tiêu đề để đổi độ rộng (nhấp đúp: trả về độ rộng gốc) ---
        headers.forEach(th => {
            th.classList.add('grid-th');
            th.draggable = regular;
            th.title = th.title || L(regular ? 'Kéo tiêu đề để đổi vị trí, kéo mép phải để đổi độ rộng' : 'Kéo mép phải để đổi độ rộng');
            const h = document.createElement('span');
            h.className = 'grid-rs';
            th.appendChild(h);
            h.addEventListener('mousedown', e => e.preventDefault());
            h.addEventListener('pointerdown', e => {
                e.preventDefault(); e.stopPropagation();
                resizing = true;
                if (!Object.keys(widths).length) [...head.cells].forEach(c => { if (!hidden.has(c._ci)) widths[c._ci] = Math.round(c.getBoundingClientRect().width); });
                const startX = e.clientX, startW = widths[th._ci] || th.offsetWidth;
                document.body.classList.add('grid-resizing');
                const move = ev => { widths[th._ci] = Math.max(40, Math.round(startW + ev.clientX - startX)); apply(); };
                const up = () => {
                    document.removeEventListener('pointermove', move); document.removeEventListener('pointerup', up); document.removeEventListener('pointercancel', up);
                    resizing = false;
                    document.body.classList.remove('grid-resizing'); persist();
                };
                document.addEventListener('pointermove', move); document.addEventListener('pointerup', up); document.addEventListener('pointercancel', up);
            });
            h.addEventListener('click', e => e.stopPropagation());
            h.addEventListener('dblclick', e => { e.stopPropagation(); delete widths[th._ci]; apply(); persist(); });
        });

        // --- kéo thả tiêu đề để đổi vị trí cột (chỉ bảng mọi dòng đủ ô) ---
        if (regular) {
            let dragCi = null;
            const clearOver = () => headers.forEach(t => t.classList.remove('grid-over-l', 'grid-over-r'));
            head.addEventListener('dragstart', e => {
                if (resizing) { e.preventDefault(); return; }
                const th = e.target.closest && e.target.closest('th'); if (!th || !headers.includes(th)) return;
                dragCi = th._ci; e.dataTransfer.effectAllowed = 'move'; try { e.dataTransfer.setData('text/plain', String(dragCi)); } catch (x) { }
                th.classList.add('grid-dragging');
            });
            head.addEventListener('dragend', () => { dragCi = null; clearOver(); headers.forEach(t => t.classList.remove('grid-dragging')); });
            head.addEventListener('dragover', e => {
                if (dragCi === null) return;
                const th = e.target.closest('th'); if (!th || th._ci === dragCi) return;
                e.preventDefault(); clearOver();
                const r = th.getBoundingClientRect(); th.classList.add(e.clientX < r.left + r.width / 2 ? 'grid-over-l' : 'grid-over-r');
            });
            head.addEventListener('drop', e => {
                if (dragCi === null) return;
                const th = e.target.closest('th'); if (!th || th._ci === dragCi) return;
                e.preventDefault();
                const r = th.getBoundingClientRect(), after = e.clientX >= r.left + r.width / 2;
                order = order.filter(x => x !== dragCi);
                order.splice(order.indexOf(th._ci) + (after ? 1 : 0), 0, dragCi);
                dragCi = null; clearOver(); apply(); persist();
            });
        }

        // --- nút "Xuất Excel": xuất đúng những gì đang thấy (cột đang hiện, theo thứ tự hiện tại), gồm cả các dòng ở trang khác của bảng ---
        if (!document.body.classList.contains('portal') && table.dataset.export !== 'off' && document.querySelector('meta[name=csrf]')) {
            const xb = document.createElement('button');
            xb.type = 'button'; xb.className = 'btn btn-sm btn-outline-success grid-cols-btn'; xb.title = L('Xuất bảng này ra Excel (các cột đang hiện, mọi dòng)');
            xb.innerHTML = '<svg viewBox="0 0 16 16" width="13" height="13" fill="currentColor" aria-hidden="true"><path d="M8.5 1.5v7.8l2.4-2.4.7.7L8 11 4.4 7.6l.7-.7 2.4 2.4V1.5h1zM2 12.5h12v1H2z"/></svg> <span>' + L('Xuất Excel') + '</span>';
            xb.addEventListener('click', e => {
                e.stopPropagation();
                const txt = c => {
                    let el = c;
                    if (c.querySelector('select, input, textarea, button')) {
                        el = c.cloneNode(true);
                        const now = [...c.querySelectorAll(controls)];
                        el.querySelectorAll(controls).forEach((x, i) => {
                            const o = now[i];
                            x.replaceWith(o.type === 'checkbox' || o.type === 'radio' ? (o.checked ? '✓' : '') : o.tagName === 'SELECT' ? (o.selectedOptions[0]?.text || '') : o.value);
                        });
                        el.querySelectorAll('button').forEach(b => b.remove());
                    }
                    return (el.textContent || '').replace(/\s+/g, ' ').trim();
                };
                const cols = [...head.cells].filter(c => !c.classList.contains('grid-hide') && txt(c) !== '').map(c => c._ci);
                const hdr = [...head.cells].filter(c => cols.includes(c._ci)).map(txt);
                const pick = r => { const byCi = {}; for (const c of r.cells) byCi[c._ci] = txt(c); return [...head.cells].filter(h => cols.includes(h._ci)).map(h => byCi[h._ci] ?? ''); };
                const body = dataRows.map(pick);
                if (table.tFoot) for (const r of table.tFoot.rows) if (r.cells.length === n) { for (const c of r.cells) c._ci = c._ci ?? [...r.cells].indexOf(c); body.push(pick(r)); }
                if (!hdr.length || !body.length) { eproc.notify(L('Không có dữ liệu để xuất'), 'warning'); return; }
                const card = table.closest('.card'); const ch = card && card.querySelector('.card-header');
                const title = (ch && txt(ch)) || (document.title || '').split(' - ')[0] || 'Dữ liệu';
                const f = document.createElement('form'); f.method = 'post'; f.action = '/Export/Table'; f.style.display = 'none';
                const add = (k, v) => { const i = document.createElement('input'); i.type = 'hidden'; i.name = k; i.value = v; f.appendChild(i); };
                add('__RequestVerificationToken', document.querySelector('meta[name=csrf]').content);
                add('payload', JSON.stringify({ title, lang: isEn ? 'en' : 'vi', headers: hdr, rows: body }));
                document.body.appendChild(f); f.submit(); setTimeout(() => f.remove(), 2000);
            });
            bar.appendChild(xb);
        }

        // --- nút "Cột" trên thanh công cụ: bảng chọn ẩn / hiện ---
        const btn = document.createElement('button');
        btn.type = 'button'; btn.className = 'btn btn-sm btn-outline-secondary grid-cols-btn'; btn.title = L('Hiện / ẩn cột');
        btn.innerHTML = svgCols() + ' <span>' + L('Cột') + '</span>' + (hidden.size ? ' <span class="badge text-bg-secondary grid-hid-count">' + hidden.size + '</span>' : '');
        bar.appendChild(btn);
        const panel = document.createElement('div');
        panel.className = 'grid-panel'; panel.hidden = true;
        document.body.appendChild(panel);
        const refreshBtn = () => {
            const b = btn.querySelector('.grid-hid-count'); if (b) b.remove();
            if (hidden.size) btn.insertAdjacentHTML('beforeend', ' <span class="badge text-bg-secondary grid-hid-count">' + hidden.size + '</span>');
        };

        function renderPanel() {
            panel.innerHTML = '';
            const title = document.createElement('div'); title.className = 'grid-panel-title'; title.textContent = L('Hiện / ẩn cột'); panel.appendChild(title);
            for (const ci of order) {
                const lab = document.createElement('label'); lab.className = 'grid-panel-item';
                const cb = document.createElement('input'); cb.type = 'checkbox'; cb.checked = !hidden.has(ci);
                if (locked.has(ci)) { cb.disabled = true; lab.title = L('Cột có ô nhập liệu – không ẩn được'); }
                cb.addEventListener('change', () => {
                    if (!cb.checked) { if (n - hidden.size <= 1) { cb.checked = true; eproc.notify(L('Luôn giữ lại ít nhất một cột'), 'warning'); return; } hidden.add(ci); } else hidden.delete(ci);
                    apply(); persist(); refreshBtn();
                });
                const sp = document.createElement('span'); sp.textContent = label(ci);
                lab.appendChild(cb); lab.appendChild(sp);
                const row = document.createElement('div'); row.className = 'grid-panel-row'; row.appendChild(lab);
                // nút đổi thứ tự: dùng được trên màn cảm ứng và bằng bàn phím (kéo thả tiêu đề chỉ tiện với chuột)
                if (regular) for (const [step, sign, title] of [[-1, '▲', 'Chuyển lên trước'], [1, '▼', 'Chuyển ra sau']]) {
                    const mv = document.createElement('button'); mv.type = 'button'; mv.className = 'grid-move'; mv.textContent = sign;
                    mv.title = L(title); mv.setAttribute('aria-label', L(title) + ': ' + label(ci));
                    const at = order.indexOf(ci);
                    mv.disabled = at + step < 0 || at + step >= n;
                    mv.addEventListener('click', () => { order.splice(at, 1); order.splice(at + step, 0, ci); apply(); persist(); renderPanel(); });
                    row.appendChild(mv);
                }
                panel.appendChild(row);
            }
            const tip = document.createElement('div'); tip.className = 'grid-panel-tip';
            tip.textContent = (regular ? L('Kéo thả tiêu đề để đổi vị trí cột') + '. ' : '') + L('Kéo mép phải để đổi độ rộng') + '. ' + L('Nhấp đúp mép cột để trả về độ rộng gốc') + '.';
            panel.appendChild(tip);
            const reset = document.createElement('button'); reset.type = 'button'; reset.className = 'btn btn-sm btn-outline-secondary w-100 mt-2'; reset.textContent = L('Đặt lại');
            reset.addEventListener('click', () => { order = [...Array(n).keys()]; hidden = new Set(); widths = {}; apply(); persist(); refreshBtn(); renderPanel(); });
            panel.appendChild(reset);
        }
        btn.addEventListener('click', e => {
            e.stopPropagation();
            if (panel.hidden) { renderPanel(); panel.hidden = false; const r = btn.getBoundingClientRect(); panel.style.top = Math.max(8, Math.min(r.bottom + 4, window.innerHeight - panel.offsetHeight - 8)) + 'px'; panel.style.right = Math.max(8, window.innerWidth - r.right) + 'px'; }  // nút ở cuối màn hình thì đẩy bảng chọn lên cho vừa
            else panel.hidden = true;
        });
        panel.addEventListener('click', e => e.stopPropagation());
        document.addEventListener('click', () => { panel.hidden = true; });
        document.addEventListener('keydown', e => { if (e.key === 'Escape') panel.hidden = true; });

        apply();
    }

    // ------------------------------------------------------------------ phân trang
    const SIZES = [10, 25, 50, 100, 0];   // 0 = tất cả
    function initPaging(table, key, legacy) {
        if (table.dataset.grid === 'off' || table.dataset.paging === 'off' || table.classList.contains('line-editor')) return;
        const n = table.tHead && table.tHead.rows[0] ? [...table.tHead.rows[0].cells].reduce((s, c) => s + c.colSpan, 0) : 0;
        const all = bodyRows(table);
        if (all.some(r => r.classList.contains('collapse'))) return;          // bảng có dòng mở rộng chi tiết
        if (all.some(r => [...r.cells].some(c => c.rowSpan > 1))) return;      // ô gộp nhiều dòng: cắt trang sẽ lệch cột
        const rows = all.filter(r => !isSpanRow(r, n || 999));
        const st = load(key, legacy) || {};
        let size = SIZES.includes(st.pageSize) ? st.pageSize : 25;
        if (rows.length <= 10) return;                                         // ít dòng: không cần phân trang
        let page = 1;
        const { foot } = frame(table);
        table.classList.add('grid-paged');

        function pages() { return size === 0 ? 1 : Math.max(1, Math.ceil(rows.length / size)); }
        function render() {
            const total = pages(); if (page > total) page = total;
            const from = size === 0 ? 0 : (page - 1) * size, to = size === 0 ? rows.length : Math.min(rows.length, from + size);
            rows.forEach((r, i) => r.classList.toggle('grid-page-hide', i < from || i >= to));
            foot.innerHTML = '';
            const info = document.createElement('span'); info.className = 'grid-foot-info';
            info.textContent = nf.format(rows.length ? from + 1 : 0) + '–' + nf.format(to) + ' / ' + nf.format(rows.length);
            foot.appendChild(info);
            if (total > 1) {
                const nav = document.createElement('ul'); nav.className = 'pagination pagination-sm mb-0';
                const item = (label, p, disabled, active, title) => {
                    const li = document.createElement('li'); li.className = 'page-item' + (disabled ? ' disabled' : '') + (active ? ' active' : '');
                    const a = document.createElement('button'); a.type = 'button'; a.className = 'page-link'; a.textContent = label; if (title) a.title = title;
                    if (!disabled && !active) a.addEventListener('click', () => { page = p; render(); table.scrollIntoView({ block: 'nearest' }); });
                    li.appendChild(a); nav.appendChild(li);
                };
                item('‹', page - 1, page === 1, false, L('Trang trước'));
                // các số trang: 1 … (p-1) p (p+1) … cuối
                const shown = new Set([1, total, page - 1, page, page + 1].filter(x => x >= 1 && x <= total));
                let last = 0;
                [...shown].sort((a, b) => a - b).forEach(p => { if (p - last > 1) item('…', 0, true, false); item(String(p), p, false, p === page); last = p; });
                item('›', page + 1, page === total, false, L('Trang sau'));
                foot.appendChild(nav);
            }
            const sel = document.createElement('select'); sel.className = 'form-select form-select-sm grid-size';
            SIZES.forEach(s => { const o = document.createElement('option'); o.value = s; o.textContent = s === 0 ? L('Tất cả') : s; if (s === size) o.selected = true; sel.appendChild(o); });
            sel.addEventListener('change', () => {
                size = parseInt(sel.value, 10); page = 1;
                const v = load(key) || {}; if (size === 25) delete v.pageSize; else v.pageSize = size; save(key, Object.keys(v).length ? v : null);
                render();
            });
            const lab = document.createElement('label'); lab.className = 'grid-size-wrap'; lab.appendChild(sel);
            lab.appendChild(document.createTextNode(' ' + L('dòng / trang')));
            foot.appendChild(lab);
        }
        render();
    }

    const hash = s => { let h = 5381; for (let i = 0; i < s.length; i++) h = ((h << 5) + h + s.charCodeAt(i)) >>> 0; return h.toString(36); };

    document.addEventListener('DOMContentLoaded', () => {
        const path = location.pathname.replace(/\/\d+(?=\/|$)/g, '/#').toLowerCase();
        const seen = {};
        document.querySelectorAll('table.table').forEach((t, i) => {
            const cells = t.tHead && t.tHead.rows[0] ? [...t.tHead.rows[0].cells] : [];
            const n = cells.length;
            const sig = n + '.' + hash(cells.map(c => (c.textContent || '').replace(/\s+/g, ' ').trim()).join('|'));
            seen[sig] = (seen[sig] || 0) + 1;                       // hai bảng cùng tiêu đề trên một trang
            const key = ('eproc.grid:' + path + ':' + sig + (seen[sig] > 1 ? '.' + seen[sig] : '')).slice(0, 200);
            const legacy = 'eproc.grid:' + location.pathname + ':' + i + ':' + n;
            try { initColumns(t, key, legacy); } catch (e) { /* không để lỗi lưới ảnh hưởng trang */ }
            try { initPaging(t, key, legacy); } catch (e) { }
        });
    });
})();

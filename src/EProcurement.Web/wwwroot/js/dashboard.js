// Chế độ tùy chỉnh Dashboard: thêm / xóa / đổi chỗ (kéo bằng chuột, ngón tay, hoặc mũi tên) / đổi độ rộng, xem trước số liệu;
// khi lưu gom cấu hình thành JSON.
(function () {
    const grid = document.getElementById('dashGrid'), form = document.getElementById('dashForm'), out = document.getElementById('dashLayout');
    if (!grid || !form) return;
    const colClass = w => (w <= 4 ? 'col-sm-6 col-lg-' : 'col-12 col-lg-') + w;
    const items = () => [...grid.querySelectorAll(':scope > .dash-item')];
    let seq = 0;
    const newId = type => { let id; do { id = type + '-' + Date.now().toString(36) + (seq++); } while (items().some(i => i.dataset.id === id)); return id; };

    function describe(el) {
        const params = {};
        el.querySelectorAll('[data-param]').forEach(s => { if (s.value) params[s.dataset.param] = s.value; });
        const t = el.querySelector('[data-title]');
        return { id: el.dataset.id, type: el.dataset.type, width: +el.querySelector('[data-width]').value, title: t ? t.value : null, params };
    }

    // xem trước: tải phần thân widget theo tham số đang chọn (chưa lưu)
    const latest = new WeakMap();
    async function preview(el) {
        const ticket = (latest.get(el) || 0) + 1; latest.set(el, ticket);
        const data = new FormData();
        data.set('__RequestVerificationToken', form.querySelector('[name=__RequestVerificationToken]').value);
        data.set('widget', JSON.stringify([describe(el)]));
        const role = form.querySelector('[name=role]'); if (role) data.set('role', role.value);
        let html = null;
        try {
            const res = await fetch(form.dataset.preview, { method: 'POST', body: data });
            if (res.ok && !res.redirected) html = await res.text();   // redirected: hết phiên đăng nhập
        } catch (e) { /* mất mạng */ }
        if (latest.get(el) !== ticket) return;   // đã có lần tải mới hơn
        const box = document.createElement('template');
        if (html === null) {
            box.innerHTML = '<div class="card"><div class="card-body text-danger small"></div></div>';
            box.content.querySelector('.card-body').textContent = form.dataset.previewError;
        } else box.innerHTML = html;
        [...el.children].filter(c => !c.classList.contains('dash-edit')).forEach(c => c.remove());
        el.appendChild(box.content);
    }

    function refreshAddMenu() {
        document.querySelectorAll('[data-add]').forEach(b => { b.disabled = b.dataset.multiple !== '1' && items().some(i => i.dataset.type === b.dataset.add); });
        const empty = document.getElementById('dashEmpty'); if (empty) empty.classList.toggle('d-none', items().length > 0);
    }
    document.querySelectorAll('[data-add]').forEach(btn => btn.addEventListener('click', () => {
        const tpl = document.querySelector('template[data-template="' + btn.dataset.add + '"]'); if (!tpl) return;
        const el = tpl.content.firstElementChild.cloneNode(true);
        el.dataset.id = newId(btn.dataset.add); grid.appendChild(el); refreshAddMenu(); el.scrollIntoView({ behavior: 'smooth', block: 'center' });
        preview(el);
    }));
    grid.addEventListener('click', e => {
        const item = e.target.closest('.dash-item'); if (!item) return;
        if (e.target.closest('[data-remove]')) { item.remove(); refreshAddMenu(); return; }
        const mv = e.target.closest('[data-move]');
        if (mv) {
            if (mv.dataset.move === '-1' && item.previousElementSibling) grid.insertBefore(item, item.previousElementSibling);
            else if (mv.dataset.move === '1' && item.nextElementSibling) grid.insertBefore(item.nextElementSibling, item);
        }
    });
    grid.addEventListener('change', e => {
        const item = e.target.closest('.dash-item'); if (!item) return;
        const width = e.target.closest('[data-width]');
        if (width) item.className = colClass(+width.value) + ' dash-item';
        else if (e.target.closest('[data-param], [data-title]')) preview(item);
    });

    // kéo thả bằng pointer events: dùng được cho chuột, bút và cảm ứng
    const EDGE = 90, STEP = 14;
    let drag = null;   // { item, x, y, startY, moved, frame }
    function place() {
        const under = document.elementFromPoint(drag.x, drag.y);
        const over = under && under.closest('.dash-item');
        if (!over || over === drag.item || over.parentElement !== grid) return;
        // ô chiếm gần hết hàng: xét nửa trên / dưới; ô hẹp nằm cạnh nhau: xét nửa trái / phải
        const r = over.getBoundingClientRect(), wide = r.width > grid.clientWidth * 0.7;
        const after = wide ? drag.y > r.top + r.height / 2 : drag.x > r.left + r.width / 2;
        const ref = after ? over.nextElementSibling : over;
        if (ref !== drag.item && drag.item.nextElementSibling !== ref) grid.insertBefore(drag.item, ref);
    }
    function autoScroll() {
        if (!drag) return;
        // chỉ cuộn sau khi đã kéo thật (bấm vào tiêu đề nằm sát mép thì đứng yên)
        if (drag.moved) {
            const dy = drag.y < EDGE ? -STEP : drag.y > window.innerHeight - EDGE ? STEP : 0;
            if (dy) { window.scrollBy({ top: dy, behavior: 'instant' }); place(); }
        }
        drag.frame = requestAnimationFrame(autoScroll);
    }
    function move(e) {
        if (!drag || e.pointerId !== drag.pointer) return;
        drag.x = e.clientX; drag.y = e.clientY;
        if (Math.abs(drag.y - drag.startY) + Math.abs(drag.x - drag.startX) > 6) drag.moved = true;
        if (drag.moved) place();
    }
    function end(e) {
        if (!drag || e.pointerId !== drag.pointer) return;
        cancelAnimationFrame(drag.frame); drag.item.classList.remove('dragging'); drag = null;
        document.body.classList.remove('dash-dragging');
    }
    grid.addEventListener('pointerdown', e => {
        const handle = e.target.closest('.dash-handle');
        if (!handle || e.button !== 0 || e.target.closest('button, select, input')) return;
        e.preventDefault();
        drag = { item: handle.closest('.dash-item'), pointer: e.pointerId, x: e.clientX, y: e.clientY, startX: e.clientX, startY: e.clientY, moved: false };
        drag.item.classList.add('dragging'); document.body.classList.add('dash-dragging');
        drag.frame = requestAnimationFrame(autoScroll);
    });
    // nghe trên window: ô đang kéo bị chuyển chỗ trong DOM nên không thể dựa vào phần tử ban đầu
    window.addEventListener('pointermove', move);
    window.addEventListener('pointerup', end);
    window.addEventListener('pointercancel', end);

    // áp dụng cho người đã tự tùy chỉnh: hỏi lại trước khi ghi đè
    const applyAll = document.querySelector('[name=applyToAll]');
    if (applyAll) applyAll.addEventListener('change', () => applyAll.checked ? form.setAttribute('data-confirm', applyAll.dataset.warn) : form.removeAttribute('data-confirm'));

    form.addEventListener('submit', () => { out.value = JSON.stringify(items().map(describe)); });
    refreshAddMenu();
})();

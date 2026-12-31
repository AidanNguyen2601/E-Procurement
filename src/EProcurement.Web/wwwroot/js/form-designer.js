// Thiết kế form trường tùy biến: kéo thả thứ tự (HTML5 drag & drop, nút ↑ ↓ cho bàn phím), độ rộng, nhóm, hiện trong danh sách; xem trước bố cục; lưu dạng JSON.
(function () {
    const list = document.getElementById('fd-list'); if (!list) return;
    const preview = document.getElementById('fd-preview'), form = document.getElementById('fd-form'), out = document.getElementById('fd-layout');
    const T = s => (window.eprocT ? eprocT(s) : s);
    let dragged = null;
    const items = () => [...list.querySelectorAll('.fd-item')];
    list.addEventListener('dragstart', e => { const li = e.target.closest('.fd-item'); if (!li) return; dragged = li; li.classList.add('opacity-50'); e.dataTransfer.effectAllowed = 'move'; e.dataTransfer.setData('text/plain', li.dataset.id); });
    list.addEventListener('dragend', () => { if (dragged) dragged.classList.remove('opacity-50'); dragged = null; render(); });
    list.addEventListener('dragover', e => {
        if (!dragged) return; e.preventDefault();
        const over = e.target.closest('.fd-item'); if (!over || over === dragged) return;
        const r = over.getBoundingClientRect();
        list.insertBefore(dragged, e.clientY > r.top + r.height / 2 ? over.nextSibling : over);
    });
    list.addEventListener('click', e => {
        const li = e.target.closest('.fd-item'); if (!li) return;
        if (e.target.closest('.fd-up') && li.previousElementSibling) list.insertBefore(li, li.previousElementSibling);
        else if (e.target.closest('.fd-down') && li.nextElementSibling) list.insertBefore(li.nextElementSibling, li);
        else return;
        render(); e.target.focus();
    });
    list.addEventListener('input', render); list.addEventListener('change', render);
    const data = () => items().map(li => ({ id: +li.dataset.id, width: +li.querySelector('.fd-width').value, section: li.querySelector('.fd-section').value.trim() || null, showInList: li.querySelector('.fd-list').checked }));
    function render() {
        preview.textContent = '';
        const groups = [];
        items().forEach(li => {
            const sec = li.querySelector('.fd-section').value.trim() || T('Thông tin bổ sung');
            let g = groups.find(x => x.name === sec); if (!g) groups.push(g = { name: sec, items: [] });
            g.items.push(li);
        });
        for (const g of groups) {
            const h = document.createElement('div'); h.className = 'fw-semibold border-bottom mb-2 mt-2'; h.textContent = g.name; preview.appendChild(h);
            const row = document.createElement('div'); row.className = 'row g-2 mb-2'; preview.appendChild(row);
            for (const li of g.items) {
                const col = document.createElement('div'); col.className = 'col-md-' + li.querySelector('.fd-width').value;
                const box = document.createElement('div'); box.className = 'border rounded p-2 small bg-light';
                box.textContent = li.dataset.label + (li.dataset.required === 'true' ? ' *' : '');
                if (li.querySelector('.fd-list').checked) { const b = document.createElement('span'); b.className = 'badge bg-info-subtle text-info-emphasis ms-1'; b.textContent = T('Danh sách'); box.appendChild(b); }
                col.appendChild(box); row.appendChild(col);
            }
        }
        out.value = JSON.stringify(data());
    }
    form.addEventListener('submit', () => { out.value = JSON.stringify(data()); });
    render();
})();

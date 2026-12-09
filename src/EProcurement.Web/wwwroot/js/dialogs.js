// Thông báo, hộp xác nhận và nhắc nhập liệu của hệ thống – thay cho hộp thoại / bong bóng của trình duyệt.
// Dùng:  <form data-confirm="…"> hoặc <button data-confirm="…">      (xác nhận trước khi gửi)
//        await eproc.confirm('…')   →  true / false
//        eproc.notify('…', 'success' | 'info' | 'warning' | 'danger')
(function () {
    const isEn = (document.documentElement.lang || 'vi') === 'en';
    const en = {
        'Xác nhận': 'Please confirm', 'Đồng ý': 'OK', 'Hủy': 'Cancel', 'Đóng': 'Close',
        'Vui lòng nhập thông tin này.': 'Please fill in this field.', 'Vui lòng chọn một mục.': 'Please select an item.', 'Vui lòng đánh dấu ô này.': 'Please tick this box.',
        'Vui lòng chọn tệp.': 'Please choose a file.', 'Email không đúng định dạng.': 'Please enter a valid email address.', 'Địa chỉ không đúng định dạng.': 'Please enter a valid address.',
        'Giá trị không đúng định dạng.': 'The value is not in the expected format.', 'Giá trị không hợp lệ.': 'Invalid value.', 'Giá trị nhỏ nhất là {0}.': 'The minimum value is {0}.',
        'Giá trị lớn nhất là {0}.': 'The maximum value is {0}.', 'Cần ít nhất {0} ký tự.': 'At least {0} characters are required.', 'Tối đa {0} ký tự.': 'At most {0} characters.',
        'Còn thông tin bắt buộc chưa hợp lệ ở phần đang ẩn.': 'Some required information in a hidden section is not valid.'
    };
    const T = (s, a) => (isEn && en[s] ? en[s] : s).replace('{0}', a);
    const el = (tag, className, text) => { const x = document.createElement(tag); if (className) x.className = className; if (text != null) x.textContent = text; return x; };

    // ---------------------------------------------------------------- hộp xác nhận
    function confirmBox(message, options) {
        const o = options || {};
        return new Promise(resolve => {
            const d = el('dialog', 'eproc-dialog' + (o.danger ? ' danger' : ''));
            const head = el('div', 'eproc-dialog-head');
            head.append(el('span', 'eproc-dialog-icon', o.danger ? '!' : '?'), el('h2', null, o.title || T('Xác nhận')));
            const foot = el('div', 'eproc-dialog-foot');
            const no = el('button', 'btn btn-light', T('Hủy')), ok = el('button', 'btn ' + (o.danger ? 'btn-danger' : 'btn-primary'), o.okText || T('Đồng ý'));
            no.type = ok.type = 'button'; no.dataset.cancel = ''; ok.dataset.ok = '';
            foot.append(no, ok);
            d.append(head, el('p', null, message), foot);
            let answer = false;
            ok.addEventListener('click', () => { answer = true; d.close(); });
            no.addEventListener('click', () => d.close());
            d.addEventListener('click', e => { if (e.target === d) d.close(); });   // bấm ra ngoài = hủy
            d.addEventListener('close', () => { d.remove(); resolve(answer); });      // Esc cũng đi qua đây
            document.body.appendChild(d);
            d.showModal();
            (o.danger ? no : ok).focus();   // thao tác nguy hiểm: Enter không được đồng ý ngay
        });
    }

    // ---------------------------------------------------------------- thông báo nổi
    function notify(message, kind) {
        let host = document.querySelector('.eproc-toasts');
        if (!host) { host = el('div', 'eproc-toasts'); host.setAttribute('aria-live', 'polite'); document.body.appendChild(host); }
        const t = el('div', 'eproc-toast ' + (kind || 'info'));
        t.setAttribute('role', kind === 'danger' || kind === 'warning' ? 'alert' : 'status');
        const close = el('button', 'btn-close'); close.type = 'button'; close.setAttribute('aria-label', T('Đóng'));
        close.addEventListener('click', () => t.remove());
        t.append(el('span', null, message), close);
        host.appendChild(t);
        setTimeout(() => t.remove(), 6000);
    }

    window.eproc = { confirm: confirmBox, notify: notify };

    // ---------------------------------------------------------------- xác nhận trước khi gửi form
    // Nghe ở pha capture của window để chạy TRƯỚC mọi xử lý submit khác: các xử lý đó (đổi định dạng số tiền, gom JSON…)
    // chỉ chạy một lần, ở lượt gửi đã được đồng ý.
    const approved = new WeakSet();
    window.addEventListener('submit', function (e) {
        const form = e.target, button = e.submitter;
        const message = (button && button.getAttribute('data-confirm')) || form.getAttribute('data-confirm');
        if (!message || approved.has(form)) { approved.delete(form); return; }
        e.preventDefault(); e.stopImmediatePropagation();
        const danger = !!button && /btn-(outline-)?(danger|warning)|text-danger/.test(button.className);
        confirmBox(message, { danger: danger }).then(yes => {
            if (!yes) return;
            approved.add(form);
            if (button && button.form === form) form.requestSubmit(button); else form.requestSubmit();
        });
    }, true);

    // ---------------------------------------------------------------- nhắc nhập liệu (thay bong bóng của trình duyệt)
    function reason(f) {
        const v = f.validity, type = (f.type || '').toLowerCase();
        if (v.customError) return f.validationMessage;
        if (v.valueMissing) return T(type === 'checkbox' ? 'Vui lòng đánh dấu ô này.' : type === 'file' ? 'Vui lòng chọn tệp.' : f.tagName === 'SELECT' || type === 'radio' ? 'Vui lòng chọn một mục.' : 'Vui lòng nhập thông tin này.');
        if (v.typeMismatch) return T(type === 'email' ? 'Email không đúng định dạng.' : 'Địa chỉ không đúng định dạng.');
        if (v.patternMismatch) return f.title || T('Giá trị không đúng định dạng.');
        if (v.rangeUnderflow) return T('Giá trị nhỏ nhất là {0}.', f.min);
        if (v.rangeOverflow) return T('Giá trị lớn nhất là {0}.', f.max);
        if (v.tooShort) return T('Cần ít nhất {0} ký tự.', f.minLength);
        if (v.tooLong) return T('Tối đa {0} ký tự.', f.maxLength);
        return T('Giá trị không hợp lệ.');
    }
    function clear(f) {
        if (!f.eprocHint) return;
        f.eprocHint.remove(); f.eprocHint = null;
        f.classList.remove('is-invalid'); f.removeAttribute('aria-invalid');
    }
    let first = null;
    document.addEventListener('invalid', function (e) {
        const f = e.target;
        e.preventDefault();   // không hiện bong bóng của trình duyệt
        clear(f);
        const hint = el('div', 'eproc-invalid', reason(f));
        // ô trong nhóm nút / ô đánh dấu: đặt lời nhắc sau cả khối
        (f.closest('.input-group, .form-check') || f).after(hint);
        f.eprocHint = hint; f.classList.add('is-invalid'); f.setAttribute('aria-invalid', 'true');
        if (first) return;
        first = f;
        setTimeout(() => {
            // trình duyệt không tự đưa tới ô lỗi nữa nên phải làm ở đây
            if (first.offsetParent) { first.focus({ preventScroll: true }); first.scrollIntoView({ block: 'center', behavior: 'smooth' }); }
            else notify(T('Còn thông tin bắt buộc chưa hợp lệ ở phần đang ẩn.'), 'warning');
            first = null;
        }, 0);
    }, true);
    ['input', 'change'].forEach(name => document.addEventListener(name, e => { if (e.target.eprocHint && e.target.validity.valid) clear(e.target); }, true));
})();

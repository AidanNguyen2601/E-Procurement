// Chỉ báo độ mạnh mật khẩu cho ô có thuộc tính data-password-meter. Phản ánh đúng các quy tắc của PasswordPolicy (máy chủ vẫn là nơi quyết định):
//   <input data-password-meter data-min="10" data-max="100" data-user-field="Username">   (data-user-field: tên ô chứa tên đăng nhập / email để loại trừ)
(function () {
    const en = (document.documentElement.lang || 'vi') === 'en';
    const T = {
        len: ['Ít nhất {0} ký tự', 'At least {0} characters'], classes: ['Có ít nhất 3 trong 4 nhóm: chữ thường, chữ hoa, chữ số, ký hiệu', 'At least 3 of 4 kinds: lowercase, uppercase, digits, symbols'],
        user: ['Không chứa tên đăng nhập hoặc email', 'Does not contain the username or email'], rep: ['Không chỉ lặp lại vài ký tự', 'Not just a few repeated characters'],
        weak: ['Yếu', 'Weak'], fair: ['Trung bình', 'Fair'], good: ['Tốt', 'Good'], strong: ['Mạnh', 'Strong'], show: ['Hiện mật khẩu', 'Show password'], hide: ['Ẩn mật khẩu', 'Hide password'],
        note: ['Hệ thống còn từ chối các mật khẩu quá phổ biến.', 'Very common passwords are also rejected.'], strength: ['Độ mạnh:', 'Strength:']
    };
    const t = (k, a) => T[k][en ? 1 : 0].replace('{0}', a);
    const classCount = p => (/[a-z]/.test(p) ? 1 : 0) + (/[A-Z]/.test(p) ? 1 : 0) + (/[0-9]/.test(p) ? 1 : 0) + (/[^A-Za-z0-9]/.test(p) ? 1 : 0);

    function evaluate(p, min, banned) {
        const low = p.toLowerCase();
        const rules = [
            [t('len', min), p.length >= min],
            [t('classes'), classCount(p) >= 3],
            [t('user'), !banned.some(b => b.length >= 3 && low.includes(b))],
            [t('rep'), p.length < 4 || new Set(p).size >= 5]
        ];
        const ok = rules.filter(r => r[1]).length;
        let level = 0;
        if (p.length > 0) level = ok === 4 ? (p.length >= min + 6 && classCount(p) === 4 ? 3 : p.length >= min + 2 ? 2 : 1) : 0;
        return { rules, level, valid: ok === 4 };
    }

    function attach(input) {
        if (input.dataset.meterBound) return; input.dataset.meterBound = '1';
        const min = parseInt(input.dataset.min || '10', 10), form = input.form;
        const names = (input.dataset.userField || '').split(',').filter(Boolean);
        const banned = () => names.flatMap(n => { const f = form && form.elements[n]; const v = f && f.value ? f.value.trim().toLowerCase() : ''; return v ? [v, v.split('@')[0]] : []; });
        const box = document.createElement('div'); box.className = 'pw-meter'; box.setAttribute('aria-live', 'polite');
        box.innerHTML = '<div class="pw-bars"><i></i><i></i><i></i></div><div class="pw-head"><span class="pw-label"></span></div><ul class="pw-rules"></ul><div class="pw-note"></div>';
        const host = input.closest('.input-group') || input;
        host.after(box);
        // nút hiện / ẩn mật khẩu
        const wrap = document.createElement('div'); wrap.className = 'pw-field'; input.parentNode.insertBefore(wrap, input); wrap.appendChild(input);
        const eye = document.createElement('span'); eye.className = 'pw-eye'; eye.setAttribute('role', 'button'); eye.tabIndex = 0; eye.title = eye.ariaLabel = t('show');   // không dùng <button>: tránh bị lẫn với nút gửi form
        eye.innerHTML = '<svg viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M1 12s4-7 11-7 11 7 11 7-4 7-11 7S1 12 1 12z"/><circle cx="12" cy="12" r="3"/></svg>';
        const toggle = () => { const show = input.type === 'password'; input.type = show ? 'text' : 'password'; eye.title = eye.ariaLabel = t(show ? 'hide' : 'show'); eye.classList.toggle('on', show); };
        eye.addEventListener('click', toggle);
        eye.addEventListener('keydown', e => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); toggle(); } });
        wrap.appendChild(eye);
        const bars = box.querySelectorAll('.pw-bars i'), label = box.querySelector('.pw-label'), list = box.querySelector('.pw-rules'), note = box.querySelector('.pw-note');
        note.textContent = t('note');
        const names4 = ['weak', 'fair', 'good', 'strong'], colors = ['#c0262d', '#d97706', '#0f8a5f', '#0f8a5f'];
        function render() {
            const p = input.value, r = evaluate(p, min, banned());
            box.classList.toggle('d-none', p.length === 0);
            bars.forEach((b, i) => { b.style.background = p.length && i <= Math.max(0, r.level - 1) && r.level > 0 ? colors[r.level] : (p.length && i === 0 ? colors[0] : ''); });
            const lv = p.length ? r.level : 0;
            label.textContent = t('strength') + ' ' + t(names4[lv]); label.style.color = colors[lv];
            list.innerHTML = r.rules.map(x => `<li class="${x[1] ? 'ok' : ''}"><span>${x[1] ? '✓' : '○'}</span> ${x[0]}</li>`).join('');
        }
        input.addEventListener('input', render);
        names.forEach(n => { const f = form && form.elements[n]; if (f) f.addEventListener('input', render); });
        render();
    }
    document.querySelectorAll('input[data-password-meter]').forEach(attach);
})();

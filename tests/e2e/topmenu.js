// Menu ngang (vị trí trên / dưới): luôn một hàng ở mọi bề rộng, mục nào cũng mở được. Đặt vị trí menu cho tài khoản admin rồi trả về menu trái.
const { chromium } = require('playwright'); const B = process.env.EPROC_URL || 'http://host.docker.internal:8110';
const res = []; const ok = (n, c, d) => { res.push(c); console.log((c ? '  OK    ' : '  FAIL  ') + n + (c ? '' : '  → ' + d)); };
(async () => {
  const br = await chromium.launch(); const p = await (await br.newContext({ viewport: { width: 1366, height: 800 } })).newPage();
  const errs = []; p.on('pageerror', e => errs.push(String(e)));
  await p.goto(B + '/Account/Login'); await p.fill('[name=Username]', 'admin'); await p.fill('[name=Password]', 'Abc@123');
  await Promise.all([p.waitForURL(x => !x.pathname.includes('Login')), p.press('[name=Password]', 'Enter')]);
  const place = async nav => {
    await p.goto(B + '/Appearance');
    await p.locator(`input[name=Nav][value=${nav}]`).check({ force: true });
    await Promise.all([p.waitForNavigation(), p.locator('form[action$="/Appearance/Save"] button[type=submit]:not([name]), form[action$="/Appearance/Save"] button[value=me]').first().click()]);
  };
  // mọi liên kết của menu dọc (nguồn chuẩn) phải mở được từ menu ngang: nhìn thấy trực tiếp, trong nhóm, hoặc trong "Mục khác"
  const measure = () => p.evaluate(() => {
    const nav = document.querySelector('.hnav'), menu = nav.querySelector('.hnav-menu');
    const shown = [...menu.children].filter(li => !li.classList.contains('d-none'));
    const reach = new Set(shown.flatMap(li => [...li.querySelectorAll('a')].map(a => a.getAttribute('href'))));
    const all = new Set([...menu.querySelectorAll(':scope > li:not(.hnav-more) a')].map(a => a.getAttribute('href')));
    return { height: nav.offsetHeight, rows: new Set(shown.filter(li => !li.classList.contains('hnav-sep')).map(li => Math.round(li.getBoundingClientRect().top / 20))).size,
      right: shown.at(-1).getBoundingClientRect().right, limit: menu.getBoundingClientRect().right, missing: [...all].filter(h => !reach.has(h)),
      scroll: document.documentElement.scrollWidth - document.documentElement.clientWidth, more: !nav.querySelector('.hnav-more').classList.contains('d-none') };
  });
  const openAll = async () => {
    const bad = [];
    const buttons = p.locator('.hnav-menu > li:not(.d-none) > button');
    for (let i = 0; i < await buttons.count(); i++) {
      await buttons.nth(i).click();
      const box = await p.locator('.hnav .dropdown-menu.show').first().boundingBox();
      const v = p.viewportSize();
      if (!box || box.x < -1 || box.x + box.width > v.width + 1 || box.y < -1 || box.y > v.height) bad.push((await buttons.nth(i).innerText()) + JSON.stringify(box));
      await p.keyboard.press('Escape');
    }
    return bad;
  };
  await p.goto(B + '/Appearance'); const original = await p.locator('input[name=Nav]:checked').getAttribute('value');   // trả lại đúng lựa chọn đang có
  for (const pos of ['top', 'bottom']) {
    await place(pos);
    for (const w of [1920, 1600, 1366, 1180, 992]) {
      await p.setViewportSize({ width: w, height: 800 }); await p.goto(B + '/'); await p.waitForTimeout(250);
      const m = await measure();
      ok(`${pos} ${w}px: một hàng, không tràn, đủ mục${m.more ? ' (có "Mục khác")' : ''}`, m.height <= 57 && m.rows === 1 && m.right <= m.limit + 1 && m.missing.length === 0 && m.scroll <= 0, JSON.stringify(m));
      const bad = await openAll(); ok(`${pos} ${w}px: mọi danh sách thả mở trong màn hình`, bad.length === 0, bad.join(' | '));
      if (w >= 1366) {
        await p.locator('.hnav-menu button', { hasText: 'Lựa chọn nhà cung cấp' }).click();
        const cols = await p.locator('.hnav .dropdown-menu.show .hnav-col').evaluateAll(c => new Set(c.map(x => Math.round(x.getBoundingClientRect().left))).size);
        ok(`${pos} ${w}px: nhóm nhiều mục chia cột`, cols >= 3, cols); await p.keyboard.press('Escape');
      }
      if (process.env.SHOTS && pos === 'top') await p.screenshot({ path: `${process.env.SHOTS}/menu-${w}.png`, clip: { x: 0, y: 0, width: w, height: 120 } });
    }
  }
  // đổi bề rộng cửa sổ không cần tải lại
  await place('top'); await p.setViewportSize({ width: 992, height: 800 }); await p.goto(B + '/'); await p.waitForTimeout(250);
  await p.setViewportSize({ width: 2200, height: 800 }); await p.waitForTimeout(300);
  let m = await measure(); ok('nới cửa sổ: các mục quay lại, hết "Mục khác"', !m.more && m.rows === 1, JSON.stringify(m));
  await p.setViewportSize({ width: 1100, height: 800 }); await p.waitForTimeout(300);
  m = await measure(); ok('thu cửa sổ: vẫn một hàng', m.rows === 1 && m.right <= m.limit + 1, JSON.stringify(m));
  await p.locator('.hnav-search-btn').click(); await p.fill('#hnav-search', 'ngân sách');
  const found = await p.locator('#hnav-results a').count();
  ok('ô tìm chức năng không trả trùng mục', found > 0 && new Set(await p.locator('#hnav-results a').evaluateAll(a => a.map(x => x.getAttribute('href')))).size === found, found);
  if (process.env.SHOTS) {
    await p.keyboard.press('Escape'); await p.setViewportSize({ width: 1100, height: 700 }); await p.goto(B + '/'); await p.waitForTimeout(250);
    if (await p.locator('.hnav-more:not(.d-none) > button').count()) { await p.locator('.hnav-more > button').click(); await p.screenshot({ path: `${process.env.SHOTS}/menu-more.png` }); }
  }
  await place(original);
  ok('không có lỗi JavaScript', errs.length === 0, errs.join('|'));
  await br.close(); process.exit(res.every(x => x) ? 0 : 1);
})();

// Tự bấm "Đồng ý" ở hộp xác nhận của hệ thống (các bài kiểm thử nghiệp vụ không kiểm bản thân hộp thoại – xem dialogs.js).
module.exports = async function autoConfirm(page) {
  const script = () => new MutationObserver(() => document.querySelectorAll('dialog.eproc-dialog[open] [data-ok]:not([data-clicked])')
    .forEach(b => { b.dataset.clicked = '1'; setTimeout(() => b.click(), 0); })).observe(document, { subtree: true, childList: true, attributes: true });
  await page.addInitScript(script);
  await page.evaluate(script).catch(() => {});   // trang đang mở sẵn
};

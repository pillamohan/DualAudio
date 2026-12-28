(() => {
  const menuButton = document.querySelector('.toggle');
  const nav = document.getElementById('main-nav');
  const mobile = matchMedia('(max-width: 760px)');
  function setMenu(open) {
    nav.hidden = mobile.matches && !open;
    menuButton.hidden = !mobile.matches;
    menuButton.setAttribute('aria-expanded', String(open));
    menuButton.setAttribute('aria-label', open ? 'Close navigation' : 'Open navigation');
  }
  setMenu(false);
  mobile.addEventListener('change', () => setMenu(false));
  menuButton.addEventListener('click', () => setMenu(nav.hidden));
  document.addEventListener('click', event => {
    if (mobile.matches && !menuButton.contains(event.target)) setMenu(false);
  });
  document.addEventListener('keydown', event => {
    if (event.key === 'Escape' && mobile.matches && !nav.hidden) {
      setMenu(false);
      menuButton.focus();
    }
  });
  document.addEventListener('focusin', event => {
    if (!event.target.closest('.mast') && mobile.matches && !nav.hidden) setMenu(false);
  });

  const shot = document.querySelector('.app-shot');
  const preview = document.getElementById('preview');
  const modes = document.querySelector('.modes');
  if (modes) {
    const buttons = modes.querySelectorAll('button');
    const thumbnail = shot.querySelector('img');
    const full = preview.querySelector('img');
    for (const button of buttons) {
      button.addEventListener('click', () => {
        for (const option of buttons) option.setAttribute('aria-pressed', String(option === button));
        shot.href = thumbnail.src = full.src = button.dataset.image;
        thumbnail.alt = full.alt = 'DualAudio 2.0 with ' + button.textContent + ' and separate volume and delay controls';
      });
    }
    modes.hidden = false;
  }
  if (typeof preview.showModal !== 'function') return;
  shot.addEventListener('click', event => {
    if (event.ctrlKey || event.shiftKey || event.altKey || event.metaKey) return;
    event.preventDefault();
    preview.showModal();
  });
  preview.addEventListener('click', event => {
    if (event.target === preview) preview.close();
  });
})();

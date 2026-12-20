(() => {
  const picker = document.getElementById('picker');
  const results = picker.querySelectorAll('[data-choice]');
  function recommend() {
    const selected = picker.querySelector('input:checked');
    results.forEach(result => {
      result.hidden = result.dataset.choice !== selected.value;
    });
  }
  picker.addEventListener('change', recommend);
  window.addEventListener('pageshow', recommend);
  recommend();
  picker.hidden = false;
})();

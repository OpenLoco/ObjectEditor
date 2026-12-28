// Theme switching: the theme attribute is applied pre-paint by the inline head script.
(function () {
  var storageKey = 'object-service-theme';

  function currentTheme() {
    return document.documentElement.dataset.theme === 'dark' ? 'dark' : 'light';
  }

  function syncToggles() {
    var dark = currentTheme() === 'dark';
    document.querySelectorAll('[data-theme-toggle]').forEach(function (toggle) {
      toggle.setAttribute('aria-checked', dark ? 'true' : 'false');
      var label = toggle.querySelector('[data-theme-label]');
      if (label) {
        label.textContent = dark ? 'Dark' : 'Light';
      }
    });
  }

  function applyTheme(theme) {
    document.documentElement.dataset.theme = theme === 'dark' ? 'dark' : 'light';
    try {
      localStorage.setItem(storageKey, theme === 'dark' ? 'dark' : 'light');
    } catch (e) {
      // Storage can be unavailable (private mode or policy); the theme still applies for this page view.
    }

    syncToggles();
  }

  document.addEventListener('click', function (event) {
    var toggle = event.target instanceof Element ? event.target.closest('[data-theme-toggle]') : null;
    if (!toggle) {
      return;
    }

    applyTheme(currentTheme() === 'dark' ? 'light' : 'dark');
  });

  document.addEventListener('DOMContentLoaded', syncToggles);
  document.addEventListener('enhancedload', syncToggles);
  window.addEventListener('pageshow', syncToggles);

  if (document.readyState !== 'loading') {
    syncToggles();
  }
})();
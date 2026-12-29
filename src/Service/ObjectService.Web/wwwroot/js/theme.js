// Theme switching: the theme attribute is applied pre-paint by the inline head script.
(function () {
  var storageKey = 'object-service-theme';

  function storedTheme() {
    try {
      var stored = localStorage.getItem(storageKey);
      if (stored === 'dark' || stored === 'light') {
        return stored;
      }
    } catch (e) {
      // Storage can be unavailable (private mode or policy); fall back to the system preference.
    }

    return window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light';
  }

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

  function restoreTheme() {
    // Enhanced navigation patches the <html> attributes from the server response, which drops
    // data-theme, so re-apply the persisted preference after every navigation.
    var theme = storedTheme();
    if (document.documentElement.dataset.theme !== theme) {
      document.documentElement.dataset.theme = theme;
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

  function attachBlazorListeners() {
    if (window.Blazor && typeof window.Blazor.addEventListener === 'function') {
      window.Blazor.addEventListener('enhancedload', restoreTheme);
      return true;
    }

    return false;
  }

  document.addEventListener('DOMContentLoaded', function () {
    restoreTheme();
    attachBlazorListeners();
  });
  window.addEventListener('pageshow', restoreTheme);

  // Enhanced navigation patches the <html> attributes from the server response, which drops
  // data-theme. Restore the preference immediately even if the Blazor event is unavailable.
  if (window.MutationObserver) {
    new MutationObserver(function () {
      if (document.documentElement.dataset.theme !== storedTheme()) {
        restoreTheme();
      }
      else {
        syncToggles();
      }
    }).observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
  }

  if (document.readyState !== 'loading') {
    restoreTheme();
    attachBlazorListeners();
  }
})();
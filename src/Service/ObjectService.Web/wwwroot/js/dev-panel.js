// Developer panel open/closed state persisted across navigation; works with enhanced navigation.
(function () {
  var storageKey = 'object-service-dev-panel-open';

  function readOpen() {
    try {
      return localStorage.getItem(storageKey) === 'true';
    } catch (e) {
      return false;
    }
  }

  function writeOpen(open) {
    try {
      localStorage.setItem(storageKey, open ? 'true' : 'false');
    } catch (e) {
      // Ignore storage failures; the panel state just will not persist.
    }
  }

  function syncPanel() {
    var panel = document.getElementById('dev-panel');
    if (!panel) {
      return;
    }

    panel.hidden = !readOpen();
    var toggle = document.querySelector('[data-dev-panel-toggle]');
    if (toggle) {
      toggle.setAttribute('aria-expanded', readOpen() ? 'true' : 'false');
    }
  }

  document.addEventListener('click', function (event) {
    var toggle = event.target instanceof Element ? event.target.closest('[data-dev-panel-toggle]') : null;
    if (!toggle) {
      return;
    }

    writeOpen(!readOpen());
    syncPanel();
  });

  document.addEventListener('DOMContentLoaded', syncPanel);
  document.addEventListener('enhancedload', syncPanel);
  window.addEventListener('pageshow', syncPanel);

  if (document.readyState !== 'loading') {
    syncPanel();
  }
})();
// Progressive enhancements: destructive-action confirmation and hiding broken preview images.
(function () {
  document.addEventListener('submit', function (event) {
    var form = event.target instanceof HTMLFormElement ? event.target : null;
    if (!form) {
      return;
    }

    var message = form.getAttribute('data-confirm');
    if (message && !window.confirm(message)) {
      event.preventDefault();
    }
  });

  document.addEventListener('error', function (event) {
    var image = event.target instanceof HTMLImageElement ? event.target : null;
    if (!image || !image.hasAttribute('data-preview-image')) {
      return;
    }

    var frame = image.closest('[data-preview-frame]');
    if (frame) {
      frame.classList.add('object-card__media--empty');
    }

    image.style.display = 'none';
    var placeholder = image.parentElement ? image.parentElement.querySelector('.object-card__media-placeholder') : null;
    if (placeholder) {
      placeholder.removeAttribute('hidden');
    }
  }, true);
})();
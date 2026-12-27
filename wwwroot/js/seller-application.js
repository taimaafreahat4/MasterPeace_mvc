(() => {
  const page = document.querySelector('[data-current-status]');
  if (!page) return;
  const status = page.dataset.currentStatus;
  if (status === 'submitted') {
    const interval = setInterval(async () => {
      if (document.hidden) return;
      try {
        const response = await fetch('/Account/ApplicationStatus', { credentials: 'same-origin', cache: 'no-store' });
        if (response.status === 401) {
          clearInterval(interval);
          document.getElementById('application-refresh-message').textContent = 'Your application session expired. Sign in again to check the status.';
          return;
        }
        if (!response.ok) return;
        const current = await response.json();
        if (current.status !== status) location.reload();
      } catch { /* The manual status button remains available when the connection is interrupted. */ }
    }, 15000);
  }
  const form = page.querySelector('.application-form');
  form?.addEventListener('submit', () => {
    const button = form.querySelector('button[type=submit]');
    button.disabled = true;
    button.textContent = 'Submitting documents…';
  });
  window.addEventListener('pageshow', () => {
    const button = form?.querySelector('button[type=submit]');
    if (button) { button.disabled = false; button.textContent = 'Submit documents for review'; }
  });
})();

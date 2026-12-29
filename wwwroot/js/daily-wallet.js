(() => {
    const form = document.getElementById('daily-send-form');
    if (!form) return;
    const dialog = form.closest('dialog');
    const progress = document.getElementById('daily-progress');
    const submit = document.getElementById('daily-send-button');
    dialog.addEventListener('cancel', event => { if (form.dataset.busy) event.preventDefault(); });
    form.addEventListener('submit', async event => {
        event.preventDefault();
        if (form.dataset.busy || !form.reportValidity()) return;
        const data = new FormData(form);
        form.dataset.busy = 'true';
        submit.disabled = true;
        progress.textContent = 'Sending through PayPal...';
        try {
            const response = await fetch(form.action, {method:'POST',body:data});
            if (response.redirected && response.ok) {
                location.assign(response.url);
                return;
            }
            let message = 'Could not send. Review this transfer before retrying.';
            if (response.headers.get('content-type')?.includes('json')) {
                const result = await response.json();
                message = result.detail || result.message || message;
            } else if (response.status === 409) {
                message = await response.text();
            }
            progress.textContent = message;
        } catch {
            progress.textContent = 'Connection interrupted. Check the transfer record before retrying.';
        }
        delete form.dataset.busy;
        const link = document.getElementById('daily-open-transfer');
        link.href = '/SellerPayouts/Confirm/' + encodeURIComponent(data.get('id'));
        link.hidden = false;
    });
})();

(() => {
    const dialog = document.getElementById('adminRejectionDialog');
    if (!dialog) return;
    const reason = document.getElementById('rejectionReason');
    let targetForm = null;
    let trigger = null;
    document.addEventListener('click', event => {
        const button = event.target.closest('[data-open-rejection]');
        if (!button) return;
        targetForm = button.closest('[data-rejection-form]');
        if (!targetForm) return;
        trigger = button;
        reason.value = '';
        document.getElementById('rejectionProductName').textContent = targetForm.dataset.productName || '';
        dialog.showModal();
        reason.focus();
    });
    document.getElementById('cancelRejection').addEventListener('click', () => dialog.close());
    dialog.addEventListener('close', () => {
        targetForm = null;
        trigger?.focus();
        trigger = null;
    });
    document.getElementById('adminRejectionReasonForm').addEventListener('submit', event => {
        event.preventDefault();
        const value = reason.value.trim();
        if (!targetForm || !value) { reason.focus(); return; }
        const form = targetForm;
        for (const [name, content] of [['approve', 'false'], ['reason', value]]) {
            let input = form.querySelector(`input[type="hidden"][name="${name}"]`);
            if (!input) { input = document.createElement('input'); input.type = 'hidden'; input.name = name; form.append(input); }
            input.value = content;
        }
        dialog.close();
        form.requestSubmit();
    });
})();

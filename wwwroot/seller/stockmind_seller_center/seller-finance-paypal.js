(() => {
    const box = document.getElementById('seller-commission-paypal');
    const form = document.getElementById('seller-commission-payment-form');
    const message = document.getElementById('seller-commission-paypal-message');
    const target = document.getElementById('seller-commission-paypal-buttons');
    if (!box || !form || !target || !message) return;

    const token = form.querySelector('input[name="__RequestVerificationToken"]')?.value || '';
    const show = text => { message.textContent = text; };
    let creating = false;
    let capturing = false;

    const post = async (url, values = {}) => {
        const body = new URLSearchParams({ ...values, __RequestVerificationToken: token });
        const response = await fetch(url, {
            method: 'POST',
            credentials: 'same-origin',
            headers: { 'Content-Type': 'application/x-www-form-urlencoded', Accept: 'application/json' },
            body
        });
        let data;
        try { data = await response.json(); }
        catch { throw new Error('The payment service returned an unreadable response. Please refresh and try again.'); }
        if (!response.ok) throw new Error(data.error || 'The PayPal payment could not be completed.');
        return data;
    };

    const waitForPayPal = (attempt = 0) => {
        if (!window.paypal?.Buttons) {
            if (attempt < 50) window.setTimeout(() => waitForPayPal(attempt + 1), 200);
            else show('PayPal did not load. Check your connection and refresh this page.');
            return;
        }

        const buttons = window.paypal.Buttons({
            style: { layout: 'vertical', shape: 'rect', color: 'gold', label: 'paypal', height: 48 },
            createOrder: async () => {
                const savedId = box.dataset.orderId?.trim();
                if (savedId) return savedId;
                if (creating) throw new Error('PayPal checkout is already being prepared.');
                creating = true;
                show('Preparing your one time payment…');
                try {
                    const data = await post(box.dataset.prepareUrl);
                    box.dataset.orderId = data.orderId;
                    box.dataset.paymentId = data.paymentId;
                    show('PayPal is ready. Review and approve the full commission amount.');
                    return data.orderId;
                } catch (error) {
                    show(error instanceof Error ? error.message : 'PayPal checkout could not be started.');
                    throw error;
                } finally {
                    creating = false;
                }
            },
            onApprove: async data => {
                if (capturing) return;
                capturing = true;
                show('PayPal approved the payment. Verifying the total and updating your statements…');
                try {
                    const result = await post(box.dataset.captureUrl, {
                        paymentId: box.dataset.paymentId || '',
                        orderId: data.orderID || box.dataset.orderId || ''
                    });
                    if (!result.redirectUrl) throw new Error('PayPal returned no confirmation page. Refresh to check payment status.');
                    window.location.assign(result.redirectUrl);
                } catch (error) {
                    show(error instanceof Error ? error.message : 'PayPal payment could not be confirmed. Try again.');
                    capturing = false;
                }
            },
            onCancel: () => show('Payment cancelled. Your commission balance has not changed.'),
            onError: () => show('PayPal is temporarily unavailable. Refresh the page and try again.')
        });

        if (!buttons.isEligible()) {
            show('PayPal is not available for this browser or account.');
            return;
        }
        buttons.render('#seller-commission-paypal-buttons');
    };

    waitForPayPal();
})();

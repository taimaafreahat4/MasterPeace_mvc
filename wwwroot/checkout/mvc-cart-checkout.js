(() => {
    const form = document.getElementById('checkoutForm');
    const box = document.getElementById('paypal-cart-checkout');
    const submit = form?.querySelector('.place-order-button');
    const consent = document.getElementById('orderConsent');
    const message = document.getElementById('paypal-cart-message');
    if (!form || !box) return;

    const selected = () => form.querySelector('input[name="PaymentMethod"]:checked')?.value || 'cod';
    const showMessage = text => { if (message) message.textContent = text; };
    let rendered = false;
    let paypalActions = null;
    let preparing = false;

    const setSubmitLabel = () => {
        if (!submit || submit.disabled) return;
        submit.innerHTML = selected() === 'paypal'
            ? 'Continue to PayPal <span aria-hidden="true">→</span>'
            : 'Place order <span aria-hidden="true">→</span>';
    };

    const syncConsent = () => {
        if (!paypalActions) return;
        if (consent?.checked) {
            paypalActions.enable();
            showMessage('');
        } else {
            paypalActions.disable();
            showMessage('Check the confirmation box above to enable PayPal.');
        }
    };

    function render() {
        const orderId = box.dataset.orderId?.trim();
        const paypalSelected = selected() === 'paypal';
        const ready = paypalSelected && orderId && window.paypal?.Buttons;
        box.hidden = !paypalSelected;
        if (submit) submit.hidden = paypalSelected && Boolean(orderId);
        setSubmitLabel();
        if (paypalSelected && !orderId && !preparing) {
            showMessage('Confirm your details, then continue to PayPal on this page.');
        }
        if (!ready || rendered) return;

        const token = form.querySelector('input[name="__RequestVerificationToken"]')?.value || '';
        const buttons = window.paypal.Buttons({
            style: { layout: 'vertical', shape: 'rect', color: 'gold', label: 'paypal', height: 48 },
            createOrder: () => orderId,
            onInit: (_data, actions) => {
                paypalActions = actions;
                syncConsent();
            },
            onApprove: async () => {
                if (consent && !consent.checked) {
                    showMessage('Check the confirmation box above to enable PayPal.');
                    consent.focus();
                    return;
                }
                showMessage('Payment confirmed. Opening your order tracking…');
                try {
                    const response = await fetch(box.dataset.captureUrl, {
                        method: 'POST',
                        credentials: 'same-origin',
                        headers: { 'Content-Type': 'application/x-www-form-urlencoded', Accept: 'application/json' },
                        body: new URLSearchParams({ orderId, __RequestVerificationToken: token })
                    });
                    // Keep the client compatible with an older running instance that
                    // may still return the MVC confirmation redirect directly.
                    if (response.redirected && response.url) {
                        window.location.assign(response.url);
                        return;
                    }
                    const data = await response.json();
                    if (!response.ok) throw new Error(data.error || 'PayPal could not confirm the payment.');
                    window.location.assign(data.redirectUrl || '/Cart');
                } catch (error) {
                    showMessage(error instanceof Error ? error.message : 'PayPal confirmation failed.');
                }
            },
            onCancel: () => showMessage('PayPal checkout was cancelled. You can try again.'),
            onError: () => showMessage('PayPal is temporarily unavailable. Please try again or choose cash on delivery.')
        });
        if (!buttons.isEligible()) {
            showMessage('PayPal is not available for this browser or account.');
            return;
        }
        buttons.render('#paypal-cart-button-container');
        rendered = true;
    }

    form.querySelectorAll('input[name="PaymentMethod"]').forEach(input => input.addEventListener('change', render));
    consent?.addEventListener('change', syncConsent);

    const resetPreparedOrder = () => {
        if (!box.dataset.orderId) return;
        box.dataset.orderId = '';
        box.querySelector('#paypal-cart-button-container').replaceChildren();
        rendered = false;
        paypalActions = null;
        if (submit) {
            submit.hidden = false;
            submit.disabled = false;
        }
        showMessage('Your delivery details changed. Continue to PayPal again to refresh the secure order.');
        setSubmitLabel();
    };
    form.querySelectorAll('input:not([name="PaymentMethod"]):not(#orderConsent):not([name="__RequestVerificationToken"]), select, textarea')
        .forEach(input => input.addEventListener('input', resetPreparedOrder));
    form.querySelectorAll('select').forEach(input => input.addEventListener('change', resetPreparedOrder));

    const waitForPayPal = () => {
        if (window.paypal) {
            render();
            return;
        }
        let attempts = 0;
        const timer = window.setInterval(() => {
            attempts += 1;
            if (window.paypal || attempts > 30) {
                window.clearInterval(timer);
                if (window.paypal) render();
                else {
                    if (submit) {
                        submit.hidden = false;
                        submit.disabled = false;
                        setSubmitLabel();
                    }
                    showMessage('PayPal could not load. Check your connection and try again.');
                }
            }
        }, 200);
    };

    form.addEventListener('submit', async event => {
        if (selected() !== 'paypal' || box.dataset.orderId?.trim() || preparing) return;
        event.preventDefault();
        if (!form.reportValidity()) return;
        if (consent && !consent.checked) {
            showMessage('Check the confirmation box above to continue with PayPal.');
            consent.focus();
            return;
        }

        preparing = true;
        if (submit) {
            submit.disabled = true;
            submit.textContent = 'Preparing PayPal…';
        }
        showMessage('Preparing your secure PayPal checkout…');
        try {
            const response = await fetch(box.dataset.prepareUrl, {
                method: 'POST',
                credentials: 'same-origin',
                headers: { Accept: 'application/json' },
                body: new FormData(form)
            });
            const data = await response.json();
            if (!response.ok) throw new Error(data.error || 'Could not start PayPal checkout.');
            box.dataset.orderId = data.orderId;
            if (submit) submit.hidden = true;
            showMessage('PayPal is ready. Choose PayPal or Debit/Credit Card below to pay.');
            waitForPayPal();
        } catch (error) {
            showMessage(error instanceof Error ? error.message : 'Could not start PayPal checkout.');
            if (submit) {
                submit.disabled = false;
                setSubmitLabel();
            }
        } finally {
            preparing = false;
        }
    });

    render();
    if (box.dataset.orderId && !window.paypal) waitForPayPal();
})();

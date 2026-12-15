const form = document.querySelector('#premium-checkout');

if (form) {
    const stages = Array.from(form.querySelectorAll('[data-step]'));
    const progress = Array.from(document.querySelectorAll('.checkout-steps li'));
    const plan = form.elements.PlanId;
    const paymentMethods = Array.from(form.querySelectorAll('input[name="PaymentMethod"]'));
    const consent = form.elements.Confirm;
    const consentText = document.getElementById('payment-consent-text');
    const totalLabel = document.getElementById('order-total-label');
    const completeButton = document.getElementById('complete-checkout');
    const paypalBox = document.getElementById('paypal-checkout');
    const paypalMessage = document.getElementById('paypal-message');
    let paypalRendered = false;

    function show(step, focus = false) {
        stages.forEach((stage, index) => {
            stage.hidden = index !== step - 1;
            stage.classList.toggle('is-active', !stage.hidden);
        });
        progress.forEach((item, index) => {
            item.classList.toggle('is-active', index < step);
            if (index === step - 1) item.setAttribute('aria-current', 'step');
            else item.removeAttribute('aria-current');
        });
        if (focus) {
            const heading = stages[step - 1].querySelector('h2');
            heading.tabIndex = -1;
            heading.focus();
        }
    }

    function selectedMethod() {
        return paymentMethods.find(input => input.checked)?.value || 'manual';
    }

    function setPaypalMessage(message = '') {
        if (paypalMessage) paypalMessage.textContent = message;
    }

    function renderPayPal() {
        if (!paypalBox) return;
        const method = selectedMethod();
        const orderId = paypalBox.dataset.orderId?.trim();
        const canRender = method === 'paypal' && orderId && window.paypal?.Buttons;
        paypalBox.hidden = !canRender;
        if (completeButton) completeButton.hidden = Boolean(canRender);
        if (!canRender || paypalRendered) return;

        const captureUrl = paypalBox.dataset.captureUrl;
        const token = form.querySelector('input[name="__RequestVerificationToken"]')?.value || '';
        const buttons = window.paypal.Buttons({
            style: { layout: 'vertical', shape: 'rect', color: 'gold', label: 'paypal', height: 48 },
            createOrder: () => orderId,
            onApprove: async () => {
                if (consent && !consent.checked) {
                    setPaypalMessage('Please confirm the subscription before paying with PayPal.');
                    consent.focus();
                    return;
                }
                setPaypalMessage('Confirming your PayPal payment…');
                try {
                    const body = new URLSearchParams({
                        orderId,
                        checkoutId: paypalBox.dataset.checkoutId || '',
                        productId: paypalBox.dataset.productId || '',
                        __RequestVerificationToken: token
                    });
                    const response = await fetch(captureUrl, {
                        method: 'POST',
                        credentials: 'same-origin',
                        headers: { 'Content-Type': 'application/x-www-form-urlencoded', Accept: 'application/json' },
                        body
                    });
                    const data = await response.json();
                    if (!response.ok) throw new Error(data.error || 'PayPal could not confirm the payment.');
                    window.location.assign(data.redirectUrl);
                } catch (error) {
                    setPaypalMessage(error instanceof Error ? error.message : 'PayPal confirmation failed.');
                }
            },
            onCancel: () => setPaypalMessage('PayPal checkout was cancelled. You can try again.'),
            onError: () => setPaypalMessage('PayPal is temporarily unavailable. Please try again or choose another method.')
        });
        if (!buttons.isEligible()) {
            setPaypalMessage('PayPal is not available for this browser or account.');
            return;
        }
        buttons.render('#paypal-button-container');
        paypalRendered = true;
    }

    function updateSummary() {
        const details = plan.selectedOptions[0].dataset;
        const method = selectedMethod();
        document.querySelectorAll('[data-summary]').forEach(item => {
            item.textContent = item.dataset.summary === 'due'
                ? (method === 'demo' ? `${details.price.split(' ')[0]} 0.00` : details.price)
                : details[item.dataset.summary];
        });
        if (totalLabel) totalLabel.textContent = method === 'demo' ? 'Charged today' : 'Total due';
        if (consentText) consentText.textContent = method === 'jopacc-cliq'
            ? 'I understand this is a Sandbox request and will not activate Premium by itself.'
            : method === 'paypal'
                ? 'I confirm the plan details and understand PayPal will securely process the payment.'
                : method === 'demo'
                    ? 'I understand this is a demo order and no payment will be taken.'
                    : 'I confirm that I want to request this subscription.';
        if (completeButton) completeButton.textContent = method === 'jopacc-cliq'
            ? 'Start CliQ Sandbox request →'
            : method === 'paypal'
                ? 'Continue to PayPal →'
                : method === 'demo' ? 'Confirm demo order →' : 'Submit subscription request →';
        renderPayPal();
    }

    form.querySelectorAll('[data-go]').forEach(button => {
        button.hidden = false;
        button.closest('.checkout-actions').hidden = false;
        button.addEventListener('click', () => {
            const step = Number(button.dataset.go);
            if (step === 3 && [...stages[1].querySelectorAll('input')].some(input => !input.reportValidity())) return;
            show(step, true);
        });
    });
    form.addEventListener('invalid', event => {
        const stage = event.target.closest('[data-step]');
        if (stage?.hidden) show(Number(stage.dataset.step));
    }, true);
    plan.addEventListener('change', updateSummary);
    paymentMethods.forEach(input => input.addEventListener('change', updateSummary));
    updateSummary();
    const hasPaypalOrder = Boolean(paypalBox?.dataset.orderId?.trim());
    show(form.dataset.invalid === 'true' || hasPaypalOrder ? 3 : 1);

    // Both scripts are deferred; retry briefly if PayPal's SDK is still loading.
    if (hasPaypalOrder && selectedMethod() === 'paypal' && !window.paypal) {
        let attempts = 0;
        const waitForPayPal = window.setInterval(() => {
            attempts += 1;
            if (window.paypal || attempts > 30) {
                window.clearInterval(waitForPayPal);
                renderPayPal();
            }
        }, 200);
    }
}

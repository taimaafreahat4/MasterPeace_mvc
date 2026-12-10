(() => {
    "use strict";

    const toast = document.getElementById("marketCartToast");
    let toastTimer;

    function showToast(message, isError = false) {
        if (!toast) return;
        toast.textContent = message;
        toast.classList.toggle("is-error", isError);
        toast.classList.add("is-visible");
        window.clearTimeout(toastTimer);
        toastTimer = window.setTimeout(() => toast.classList.remove("is-visible"), 3000);
    }

    function updateCartBadge(count) {
        const badge = document.getElementById("cartCount");
        if (badge) {
            badge.textContent = String(count);
            badge.hidden = count < 1;
        }

        window.stockMindDatabaseHome = {
            ...(window.stockMindDatabaseHome || {}),
            cartCount: count
        };
        window.dispatchEvent(new Event("cartUpdated"));
    }

    document.addEventListener("submit", async event => {
        const form = event.target.closest("form[data-cart-add-form]");
        if (!form) return;

        const submitter = event.submitter;
        const quantityInput = form.querySelector("[name='quantity']");
        if (quantityInput && !quantityInput.reportValidity()) {
            event.preventDefault();
            return;
        }

        const amount = quantityInput
            ? Math.floor(Number(quantityInput.value))
            : 1;
        const minimum = quantityInput ? Number(quantityInput.min || 1) : 1;
        const maximum = quantityInput ? Number(quantityInput.max || Number.MAX_SAFE_INTEGER) : Number.MAX_SAFE_INTEGER;
        if (!Number.isFinite(amount) || amount < minimum || amount > maximum) {
            event.preventDefault();
            quantityInput?.focus();
            showToast("Choose a quantity between " + minimum + " and " + maximum + ".", true);
            return;
        }

        // Keep the standard post for "Order now" so the selected quantity is
        // saved before the server continues to checkout.
        if (submitter?.name === "checkout") return;

        event.preventDefault();
        const button = submitter?.type === "submit"
            ? submitter
            : form.querySelector("button[name='add'], button[type='submit']");
        if (!button || button.disabled) return;

        const originalText = button.textContent;
        button.disabled = true;
        button.textContent = "Adding…";

        try {
            const payload = new FormData(form);
            payload.set("add", "true");
            payload.delete("checkout");
            const response = await fetch(form.action, {
                method: "POST",
                body: payload,
                credentials: "same-origin",
                headers: { "X-Requested-With": "XMLHttpRequest", "Accept": "application/json" }
            });
            const result = response.headers.get("content-type")?.includes("application/json") ? await response.json() : null;
            if (!response.ok || !result?.success) {
                throw new Error(result?.message || "Could not add this item. Please try again.");
            }

            updateCartBadge(Number(result.cartCount) || 0);
            button.textContent = "Added ✓";
            window.setTimeout(() => {
                button.textContent = originalText;
                button.disabled = false;
            }, 1300);
        } catch (error) {
            button.textContent = originalText;
            button.disabled = false;
            showToast(error instanceof Error ? error.message : "Could not add this item. Try again.", true);
        }
    });
})();

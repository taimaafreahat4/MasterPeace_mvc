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
        toastTimer = window.setTimeout(() => toast.classList.remove("is-visible"), 2600);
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

        event.preventDefault();
        const button = form.querySelector("button[type='submit']");
        if (!button || button.disabled) return;

        const originalText = button.textContent;
        button.disabled = true;
        button.textContent = "Adding…";

        try {
            const payload = new FormData(form);
            payload.set("add", "true");
            const response = await fetch(form.action, {
                method: "POST",
                body: payload,
                credentials: "same-origin",
                headers: { "X-Requested-With": "XMLHttpRequest", "Accept": "application/json" }
            });
            const result = await response.json();
            if (!response.ok || !result.success) throw new Error(result.message || "Could not add this item.");

            updateCartBadge(Number(result.cartCount) || 0);
            button.textContent = "Added ✓";
            showToast(`${form.dataset.productName || "Product"} added to your cart. Keep browsing.`);
            window.setTimeout(() => {
                button.textContent = originalText;
                button.disabled = false;
            }, 1200);
        } catch (error) {
            button.textContent = originalText;
            button.disabled = false;
            showToast(error instanceof Error ? error.message : "Could not add this item. Try again.", true);
        }
    });
})();

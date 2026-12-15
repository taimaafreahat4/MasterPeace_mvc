(() => {
    "use strict";

    const toast = document.getElementById("marketCartToast");
    let toastTimer;

    function hideAfterDelay() {
        window.clearTimeout(toastTimer);
        toastTimer = window.setTimeout(() => {
            if (toast.matches(":focus-within, :hover")) return;
            toast.classList.remove("is-visible");
            toast.replaceChildren();
        }, 4200);
    }
    toast?.addEventListener("focusout", hideAfterDelay);
    toast?.addEventListener("pointerleave", hideAfterDelay);

    function showToast(message, isError = false, viewCart = false) {
        if (!toast) return;
        const copy = document.createElement("span");
        copy.textContent = message;
        toast.replaceChildren(copy);
        const cart = document.querySelector(".navbar-cart-link");
        if (viewCart && cart) {
            const link = document.createElement("a");
            link.href = cart.href;
            link.textContent = "View cart";
            toast.append(link);
        }
        toast.classList.toggle("is-error", isError);
        toast.classList.add("is-visible");
        hideAfterDelay();
    }

    document.querySelectorAll("[data-market-image]").forEach(image => {
        function usePlaceholder() {
            image.parentElement.querySelector(".mp-photo-backdrop")?.remove();
            image.src = image.dataset.fallback;
        }
        if (image.complete) {
            if (!image.naturalWidth) usePlaceholder();
        } else {
            image.addEventListener("error", usePlaceholder, { once: true });
        }
    });

    const buy = document.querySelector(".shop-buy");
    if (buy) {
        const input = buy.elements.namedItem("quantity");
        const amount = buy.querySelector("output");
        const unitCents = Math.round(Number(buy.dataset.unitPrice) * 100);
        const currency = new Intl.NumberFormat("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
        const decrease = buy.querySelector('[data-step="-1"]');
        const increase = buy.querySelector('[data-step="1"]');
        function updateQuantity() {
            const quantity = input.valueAsNumber;
            decrease.disabled = quantity <= Number(input.min);
            increase.disabled = quantity >= Number(input.max);
            amount.value = input.validity.valid && Number.isFinite(quantity)
                ? "JOD " + currency.format(unitCents * quantity / 100) : "—";
        }
        decrease.addEventListener("click", () => { input.stepDown(); updateQuantity(); });
        increase.addEventListener("click", () => { input.stepUp(); updateQuantity(); });
        input.addEventListener("input", updateQuantity);
        window.addEventListener("pageshow", updateQuantity);
        updateQuantity();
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

    // Use the price, stock limits and totals rendered by the server. Without JS
    // these same forms post normally and redirect back to the basket.
    const basket = document.querySelector(".shop-cart #main-content");
    basket?.addEventListener("submit", async event => {
        const form = event.target;
        const row = form.closest(".shop-item");
        const button = event.submitter;
        if (!row || button?.name !== "quantity") return;
        event.preventDefault();
        if (basket.hasAttribute("aria-busy")) return;
        const data = new FormData(form);
        data.set(button.name, button.value);
        const control = button.closest(".shop-stepper") ? Array.from(form.querySelectorAll("button")).indexOf(button) : -1;
        const nextId = row.nextElementSibling?.id || row.previousElementSibling?.id;
        basket.setAttribute("aria-busy", "true");
        try {
            const response = await fetch(form.action, { method: "POST", body: data });
            if (!response.ok) throw new Error();
            const page = new DOMParser().parseFromString(await response.text(), "text/html");
            const updated = page.querySelector(".shop-cart #main-content");
            if (!updated) {
                window.location.assign(response.url);
                return;
            }
            const restoreFocus = document.activeElement === button;
            basket.replaceChildren(...updated.childNodes);
            updateCartBadge(basket.querySelectorAll(".shop-item").length);
            if (restoreFocus) {
                const line = document.getElementById(row.id) || document.getElementById(nextId || "");
                const candidate = line?.querySelectorAll(".shop-stepper button")[control];
                const target = candidate && !candidate.disabled ? candidate : line?.querySelector("h3 a") || basket.querySelector(".mp-empty a");
                target?.focus({ preventScroll: true });
            }
            const message = basket.querySelector(".shop-notice");
            if (!message) showToast(button.value === "0" ? "Removed from cart" : "Cart updated");
            else message.scrollIntoView({ block: "center" });
        } catch {
            showToast("Could not update your cart. Please refresh and try again.", true);
        } finally {
            basket.removeAttribute("aria-busy");
        }
    });

    document.querySelectorAll('form[data-market-favorite="toggle"]').forEach(form => {
        form.addEventListener("submit", async event => {
            event.preventDefault();
            const button = form.querySelector("button");
            if (button.disabled) return;
            button.disabled = true;
            try {
                const response = await fetch(form.action, {
                    method: "POST",
                    body: new FormData(form),
                    headers: { "X-Requested-With": "XMLHttpRequest", "Accept": "application/json" }
                });
                if (response.redirected) {
                    window.location.assign(response.url);
                    return;
                }
                const result = await response.json();
                if (!response.ok || !result.success) throw new Error();
                const saved = result.isFavorite;
                form.elements.namedItem("remove").value = String(saved);
                button.setAttribute("aria-pressed", String(saved));
                button.classList.toggle("is-saved", saved);
                button.querySelector("i").className = saved ? "bi bi-heart-fill" : "bi bi-heart";
                window.stockMindDatabaseHome = {
                    ...window.stockMindDatabaseHome, favoritesCount: result.favoritesCount
                };
                window.dispatchEvent(new Event("favoritesUpdated"));
            } catch {
                showToast("Could not update favorites. Please try again.", true);
            } finally {
                button.disabled = false;
            }
        });
    });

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

        const originalContent = Array.from(button.childNodes);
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
            showToast("Added to cart", false, true);
            button.textContent = "Added ✓";
            window.setTimeout(() => {
                button.replaceChildren(...originalContent);
                button.disabled = false;
            }, 1300);
        } catch (error) {
            button.replaceChildren(...originalContent);
            button.disabled = false;
            showToast(error instanceof Error ? error.message : "Could not add this item. Try again.", true);
        }
    });
})();

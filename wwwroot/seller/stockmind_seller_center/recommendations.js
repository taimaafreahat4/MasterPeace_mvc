(() => {
    const scanForm = document.querySelector("[data-catalog-scan]");
    if (scanForm) {
        const button = scanForm.querySelector("button");
        const label = scanForm.querySelector("[data-scan-label]");
        const status = scanForm.querySelector("[role='status']");
        const initialLabel = label.textContent;
        scanForm.addEventListener("submit", event => {
            if (button.disabled) {
                event.preventDefault();
                return;
            }
            button.disabled = true;
            label.textContent = "Scanning…";
            status.hidden = false;
        });
        window.addEventListener("pageshow", () => {
            button.disabled = false;
            label.textContent = initialLabel;
            status.hidden = true;
        });
    }

    const time = document.querySelector("[data-scan-time]");
    if (time) {
        const value = new Date(time.dateTime);
        if (Number.isFinite(value.getTime())) {
            time.textContent = new Intl.DateTimeFormat(document.documentElement.lang, {
                dateStyle: "medium",
                timeStyle: "short"
            }).format(value);
        }
    }

    const openSection = () => {
        const target = document.getElementById(window.location.hash.slice(1));
        if (target instanceof HTMLDetailsElement) target.open = true;
    };
    openSection();
    window.addEventListener("hashchange", openSection);
    for (const link of document.querySelectorAll("a[href='#product-actions'], a[href='#store-inventory']")) {
        link.addEventListener("click", () => {
            document.getElementById(link.hash.slice(1)).open = true;
        });
    }

    const bundlePrice = document.querySelector("[data-bundle-price]");
    const bundleDifference = document.querySelector("[data-bundle-difference]");
    if (bundlePrice && bundleDifference) {
        const separateCents = Math.round(Number(bundleDifference.dataset.bundleDifference) * 100);
        const bundleLocale = document.querySelector("[data-bundle-review]")?.dataset.locale || document.documentElement.lang || "en";
        const arabic = bundleLocale.startsWith("ar");
        const format = new Intl.NumberFormat(bundleLocale, {
            minimumFractionDigits: 2,
            maximumFractionDigits: 2
        });

        function updateBundleDifference() {
            const row = bundleDifference.parentElement;
            if (!bundlePrice.validity.valid || !Number.isFinite(bundlePrice.valueAsNumber)) {
                bundleDifference.textContent = "—";
                row.dataset.priceTone = "even";
                return;
            }
            const difference = separateCents - Math.round(bundlePrice.valueAsNumber * 100);
            const amount = format.format(Math.abs(difference) / 100);
            bundleDifference.textContent = difference === 0 ? (arabic ? "نفس المجموع" : "Same total")
                : arabic ? `${amount} دينار ${difference > 0 ? "أقل" : "أكثر"}`
                : `JOD ${amount} ${difference > 0 ? "less" : "more"}`;
            row.dataset.priceTone = difference > 0 ? "saving" : difference < 0 ? "premium" : "even";
        }

        bundlePrice.addEventListener("input", updateBundleDifference);
        updateBundleDifference();
    }

    const review = document.querySelector("[data-bundle-review]");
    if (review) {
        const quantity = review.querySelector("[data-bundle-quantity]");
        const price = review.querySelector("[data-bundle-price]");
        const money = new Intl.NumberFormat(review.dataset.locale, {
            style: "currency", currency: "JOD", minimumFractionDigits: 2, maximumFractionDigits: 2
        });
        function updateBundleSummary() {
            const count = quantity.validity.valid && Number.isInteger(quantity.valueAsNumber) ? quantity.valueAsNumber : null;
            const amount = price.validity.valid && Number.isFinite(price.valueAsNumber) ? price.valueAsNumber : null;
            review.querySelector("[data-bundle-quantity-summary]").textContent = count ?? "—";
            review.querySelector("[data-bundle-price-summary]").textContent = amount === null ? "—" : money.format(amount);
            review.querySelector("[data-bundle-total]").textContent = count === null || amount === null ? "—" : money.format(Math.round(amount * 100) * count / 100);
            for (const units of review.querySelectorAll("[data-reserved-units]"))
                units.textContent = count === null ? "—" : String(count * Number(units.dataset.reservedUnits));
        }
        quantity.addEventListener("input", updateBundleSummary);
        price.addEventListener("input", updateBundleSummary);
        window.addEventListener("pageshow", updateBundleSummary);
        updateBundleSummary();
    }

    const filters = document.querySelector("[data-bundle-filters]");
    if (!filters) return;

    const cards = [...document.querySelectorAll("[data-bundle-kind]")];
    const filterButtons = [...filters.querySelectorAll("[data-bundle-filter]")];
    const empty = document.querySelector("[data-empty-filter]");
    const dismissBar = document.querySelector("[data-dismiss-bar]");
    const dismissMessage = document.querySelector("[data-dismiss-message]");
    const undo = document.querySelector("[data-undo-dismiss]");
    const dismissed = [];
    let filter = "all";

    function updateCards() {
        for (const card of cards) {
            card.hidden = dismissed.includes(card)
                || (filter !== "all" && card.dataset.bundleKind !== filter);
        }
        empty.hidden = cards.some(card => !card.hidden);
        dismissBar.hidden = dismissed.length === 0;
        dismissMessage.textContent = dismissed.length === 1
            ? "1 idea hidden for this visit."
            : `${dismissed.length} ideas hidden for this visit.`;
    }

    filters.hidden = false;
    for (const button of filterButtons) {
        button.addEventListener("click", () => {
            filter = button.dataset.bundleFilter;
            for (const option of filterButtons) {
                option.setAttribute("aria-pressed", String(option === button));
            }
            updateCards();
        });
    }

    for (const card of cards) {
        const dismiss = card.querySelector("[data-dismiss-bundle]");
        dismiss.hidden = false;
        dismiss.addEventListener("click", () => {
            dismissed.push(card);
            updateCards();
            undo.focus();
        });
    }
    undo.addEventListener("click", () => {
        const restored = dismissed.pop();
        updateCards();
        if (restored && !restored.hidden) restored.querySelector("[data-dismiss-bundle]").focus();
        else filterButtons.find(button => button.dataset.bundleFilter === filter).focus();
    });
})();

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
        const format = new Intl.NumberFormat(document.documentElement.lang || "en", {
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
            bundleDifference.textContent = difference === 0 ? "Same total"
                : `JOD ${amount} ${difference > 0 ? "less" : "more"}`;
            row.dataset.priceTone = difference > 0 ? "saving" : difference < 0 ? "premium" : "even";
        }

        bundlePrice.addEventListener("input", updateBundleDifference);
        updateBundleDifference();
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

const form = document.querySelector("#purchase-form");
if (form) {
    const control = name => form.elements.namedItem(name);
    const summary = form.querySelector("[data-purchase-summary]");
    const fields = [...summary.querySelectorAll("[data-summary]")];
    const channel = control("Planning.Channel");
    const onlineFields = form.querySelector("[data-online-fields]");
    const button = form.querySelector("[data-analyze-button]");
    const loading = form.querySelector(".buy-loading");
    const warning = summary.querySelector("[data-price-warning]");
    const previewError = summary.querySelector("[data-preview-error]");
    const quoteFields = [
        "Quantity", "UnitCost", "SellingPrice", "Planning.Channel", "Planning.InboundTotal", "Planning.CustomsTotal",
        "Planning.TaxesTotal", "Planning.PackagingTotal", "Planning.ReturnRatePercent",
        "Planning.QuantityDiscountPercent", "Planning.DeliveryPerUnit", "Planning.BuyingBudget", "__RequestVerificationToken"
    ];
    const translations = (english, arabic) => document.documentElement.lang === "ar" ? arabic : english;
    let timer;
    let pending;
    let lastKey;
    let categoryRequest;

    function bindRules() {
        const online = channel.value === "StockMind";
        onlineFields.hidden = !online;
        for (const input of onlineFields.querySelectorAll("input")) {
            input.disabled = !online;
            input.required = online && input.hasAttribute("data-required-online");
        }
        const product = control("ProductName");
        product.setCustomValidity(product.value.trim() && !/\p{L}/u.test(product.value)
            ? translations("Enter a product name with letters.", "أدخلي اسم منتج يحتوي على حروف.") : "");
        const quantity = control("Quantity");
        const confirmed = control("ConfirmedCustomerUnits");
        confirmed.setCustomValidity(confirmed.valueAsNumber > quantity.valueAsNumber
            ? translations("Confirmed units cannot exceed the planned quantity.", "الوحدات المؤكدة لا يمكن أن تتجاوز الكمية المخططة.") : "");
        const comparable = control("ComparableProduct");
        comparable.setCustomValidity((comparable.value.trim() || control("ComparableUnitsSold30Days").value) && !/\p{L}/u.test(comparable.value)
            ? translations("Enter the name of a comparable product, including letters.", "أدخلي اسم المنتج المشابه بحروف.") : "");

        const due = control("NeededBy");
        const date = new Date(form.dataset.today + "T00:00:00Z");
        const lead = control("SupplierLeadTimeDays").valueAsNumber;
        const shipping = online ? (control("Planning.DeliveryDays").valueAsNumber || 0) : 0;
        if (Number.isFinite(lead) && lead >= 0 && lead <= 365 && shipping >= 0 && shipping <= 365) {
            date.setUTCDate(date.getUTCDate() + lead + shipping);
            due.min = date.toISOString().slice(0, 10);
        }
        due.setCustomValidity(due.value && due.value < due.min
            ? translations("The order cannot arrive by this date.", "الطلب لن يصل بحلول هذا التاريخ.") : "");
        const dateLabel = form.querySelector("[data-purchase-date-label]");
        const chosen = due.value ? new Date(due.value + "T00:00:00Z") : null;
        dateLabel.textContent = chosen ? new Intl.DateTimeFormat(translations("en-GB", "ar-JO"), {
            day: "numeric", month: "short", year: "numeric", timeZone: "UTC"
        }).format(chosen) : "";
    }

    async function updatePreview(body, controller) {
        try {
            const response = await fetch(form.dataset.previewUrl, {
                method: "POST", body, signal: controller.signal,
                headers: { "Accept": "application/json" }, credentials: "same-origin"
            });
            if (!response.ok) throw new Error("Preview unavailable");
            const result = await response.json();
            if (controller.signal.aborted) return;
            for (const field of fields) field.textContent = result?.[field.dataset.summary] ?? "—";
            warning.hidden = !result?.priceWarning;
            previewError.hidden = true;
        } catch (error) {
            if (error.name === "AbortError" || controller.signal.aborted) return;
            fields.forEach(field => field.textContent = "—");
            warning.hidden = true;
            previewError.hidden = false;
            lastKey = undefined;
        }
    }

    function queuePreview(force = false) {
        const body = new URLSearchParams();
        for (const name of quoteFields) {
            const input = control(name);
            if (input && !input.disabled && input.value !== "") body.set(name, input.value);
        }
        const key = body.toString();
        if (!force && key === lastKey) return;
        lastKey = key;
        clearTimeout(timer);
        pending?.abort();
        const controller = new AbortController();
        pending = controller;
        timer = setTimeout(() => updatePreview(body, controller), 230);
    }

    control("CategoryId").addEventListener("change", async () => {
        const category = control("CategoryId");
        const select = control("SubstituteProductId");
        const blank = select.options[0];
        categoryRequest?.abort();
        const controller = new AbortController();
        categoryRequest = controller;
        select.replaceChildren(blank);
        if (!category.value) return;
        try {
            const url = new URL(category.dataset.alternativesUrl, location.href);
            url.searchParams.set("categoryId", category.value);
            const response = await fetch(url, { signal: controller.signal, headers: { Accept: "application/json" } });
            if (!response.ok) return;
            const options = await response.json();
            if (!controller.signal.aborted)
                for (const item of options) select.add(new Option(item.name, item.id));
        } catch (error) {
            if (error.name !== "AbortError")
                select.replaceChildren(blank);
        }
    });

    function updateInputs() {
        bindRules();
        queuePreview();
    }

    form.addEventListener("input", updateInputs);
    form.addEventListener("change", updateInputs);
    form.addEventListener("submit", event => {
        if (event.defaultPrevented || button.disabled) {
            if (button.disabled) event.preventDefault();
            return;
        }
        button.disabled = true;
        loading.hidden = false;
    });
    window.addEventListener("pageshow", () => {
        button.disabled = false;
        loading.hidden = true;
        updateInputs();
    });
    window.addEventListener("stockMindLanguageChanged", () => {
        bindRules();
        queuePreview(true);
    });
    updateInputs();
}

const quoteReport = document.querySelector("[data-quote-report-language]");
if (quoteReport) {
    window.addEventListener("stockMindLanguageChanged", event => {
        if (event.detail.language !== quoteReport.dataset.quoteReportLanguage) location.reload();
    });
    const outcome = quoteReport.querySelector("[data-purchase-outcome]");
    const bought = outcome.elements.namedItem("BoughtUnits");
    const sold = outcome.elements.namedItem("SoldUnits");
    const purchased = outcome.elements.namedItem("PurchasedOn");
    outcome.addEventListener("input", () => {
        sold.setCustomValidity(sold.valueAsNumber > bought.valueAsNumber
            ? quoteReport.lang === "ar" ? "الكمية المباعة لا يمكن أن تتجاوز الكمية المشتراة." : "Units sold cannot exceed units bought."
            : "");
        purchased.required = bought.valueAsNumber > 0;
    });
}

const purchasePage = document.querySelector(".buy-page");
const assistantLauncher = document.querySelector(".customer-ai-launcher");
if (purchasePage && assistantLauncher) {
    let frame;
    function checkLauncher() {
        cancelAnimationFrame(frame);
        frame = requestAnimationFrame(() => {
            const launcher = assistantLauncher.getBoundingClientRect();
            const overlaps = [...purchasePage.querySelectorAll("a, button, input, select, summary")].some(item => {
                const bounds = item.getBoundingClientRect();
                return bounds.width > 0 && bounds.height > 0 && bounds.left < launcher.right && bounds.right > launcher.left
                    && bounds.top < launcher.bottom && bounds.bottom > launcher.top;
            });
            assistantLauncher.toggleAttribute("data-purchase-overlap", overlaps && !assistantLauncher.matches(":focus"));
        });
    }
    window.addEventListener("scroll", checkLauncher, { passive: true });
    window.addEventListener("resize", checkLauncher);
    new ResizeObserver(checkLauncher).observe(purchasePage);
    checkLauncher();
}


const locationLookup = document.querySelector("[data-purchase-location]");
const mapPanel = locationLookup?.querySelector("[data-map-panel]");
if (mapPanel) {
    const branch = locationLookup.querySelector("[data-location-select]");
    const address = mapPanel.querySelector("[data-branch-address]");
    const coordinates = mapPanel.querySelector("[data-map-coordinates]");
    const maps = mapPanel.querySelector("[data-google-maps]");
    const device = mapPanel.querySelector("[data-use-device]");
    const status = mapPanel.querySelector("[data-map-status]");
    let currentBranch = branch.value;
    let request = 0;
    const draftPins = new Map([[currentBranch, coordinates.value]]);

    function parsePoint(value) {
        const parts = value.split(",").map(part => part.trim());
        const number = /^[+-]?(?:\d+(?:\.\d*)?|\.\d+)$/;
        if (parts.length !== 2 || parts.some(part => !number.test(part))) return null;
        const [lat, lng] = parts.map(Number);
        return Math.abs(lat) <= 90 && Math.abs(lng) <= 180 ? lat + "," + lng : null;
    }

    function updateMap() {
        const savedAddress = branch.selectedOptions[0]?.dataset.address;
        const query = parsePoint(coordinates.value) || savedAddress;
        mapPanel.hidden = !branch.value;
        coordinates.disabled = mapPanel.hidden;
        address.textContent = savedAddress || "No street address on file";
        maps.href = query
            ? "https://www.google.com/maps/search/?api=1&query=" + encodeURIComponent(query)
            : "https://www.google.com/maps";
    }

    branch.addEventListener("change", () => {
        draftPins.set(currentBranch, coordinates.value);
        currentBranch = branch.value;
        coordinates.value = draftPins.get(currentBranch) ?? "";
        request++;
        device.disabled = false;
        status.textContent = "";
        updateMap();
        coordinates.dispatchEvent(new Event("change", { bubbles: true }));
    });
    coordinates.addEventListener("input", () => {
        request++;
        device.disabled = false;
        status.textContent = "";
        updateMap();
    });
    device.hidden = !window.isSecureContext || !navigator.geolocation;
    device.addEventListener("click", () => {
        const currentRequest = ++request;
        device.disabled = true;
        status.textContent = "Finding your device location…";
        navigator.geolocation.getCurrentPosition(position => {
            if (currentRequest !== request) return;
            const { latitude, longitude, accuracy } = position.coords;
            coordinates.value = latitude.toFixed(6) + ", " + longitude.toFixed(6);
            coordinates.dispatchEvent(new Event("change", { bubbles: true }));
            device.disabled = false;
            status.textContent = "Estimated device accuracy ±" + Math.ceil(accuracy) + " m. Check the pin in Google Maps.";
            updateMap();
        }, () => {
            if (currentRequest !== request) return;
            device.disabled = false;
            status.textContent = "Device location is unavailable. Open Google Maps and paste the branch coordinates.";
        }, { enableHighAccuracy: true, maximumAge: 0, timeout: 12000 });
    });
    updateMap();
}

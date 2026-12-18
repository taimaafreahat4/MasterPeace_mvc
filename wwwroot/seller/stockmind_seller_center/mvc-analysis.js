const summary = document.querySelector("[data-purchase-summary]");
if (summary) {
    const form = summary.closest("form");
    const fields = summary.querySelectorAll("[data-summary]");
    const button = summary.querySelector("[data-analyze-button]");
    const loading = summary.querySelector("[role=status]");
    const format = new Intl.NumberFormat("en-JO", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    const channel = form.querySelector("[data-sales-channel]");
    const onlineFields = form.querySelector("[data-online-fields]");
    const substitute = form.elements.namedItem("SubstituteProductId");
    const stock = form.querySelector("[data-current-stock]");
    const cents = value => Math.round((value + Number.EPSILON) * 100);

    function updateSummary() {
        const read = name => form.elements.namedItem(name).valueAsNumber;
        const rawCost = read("UnitCost");
        const price = read("SellingPrice");
        const quantity = read("Quantity");
        const inboundTotal = read("Planning.InboundTotal");
        const extra = ["Planning.CustomsTotal", "Planning.TaxesTotal", "Planning.PackagingTotal"].reduce((sum, name) => sum + (read(name) || 0), 0);
        const minimum = read("Planning.MinimumOrderQuantity");
        const discount = minimum > 0 && quantity >= minimum ? (read("Planning.QuantityDiscountPercent") || 0) / 100 : 0;
        const cost = Math.round(rawCost * (1 - discount) * 100) / 100;
        const returns = read("Planning.ReturnRatePercent");
        const online = channel?.value === "StockMind";
        const delivery = online ? read("Planning.DeliveryPerUnit") : 0;
        const hasOrder = quantity > 0 && cost > 0 && inboundTotal >= 0;
        const allCostsKnown = hasOrder && price > 0 && returns >= 0 && delivery >= 0 && !!channel?.value;
        const inboundPerUnit = quantity > 0 ? Math.round(cents(inboundTotal + extra) / quantity) : 0;
        const upfrontPerUnit = cents(cost) + inboundPerUnit;
        const orderInvestment = quantity * cents(cost) + cents(inboundTotal + extra);
        const gross = cents(price);
        const fee = online ? Math.round(gross * Number(summary.dataset.platformRate)) : 0;
        const reserves = Math.round(gross * returns / 100);
        const proceeds = gross - fee - reserves - cents(delivery);
        const difference = proceeds - upfrontPerUnit;
        const orderProfit = quantity * proceeds - orderInvestment;
        const unitsToRecover = allCostsKnown && proceeds > 0 ? Math.ceil(orderInvestment / proceeds) : null;
        const values = {
            investment: hasOrder ? "JOD " + format.format(orderInvestment / 100) : "—",
            breakeven: unitsToRecover === null ? "—" : unitsToRecover.toLocaleString("en-JO") + " units",
            profit: allCostsKnown ? "JOD " + format.format(orderProfit / 100) : "—",
            margin: allCostsKnown ? (orderProfit / (quantity * gross) * 100).toFixed(1) + "%" : "—"
        };
        for (const field of fields) field.textContent = values[field.dataset.summary];
    }

    function updateInputs() {
        const online = channel?.value === "StockMind";
        onlineFields.hidden = !online;
        for (const input of onlineFields.querySelectorAll("[data-required-online]")) input.required = online;
        if (stock) stock.required = false;
        updateSummary();
    }
    form.addEventListener("input", updateInputs);
    form.addEventListener("change", updateInputs);
    form.addEventListener("submit", event => {
        if (button.disabled) {
            event.preventDefault();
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
    updateInputs();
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

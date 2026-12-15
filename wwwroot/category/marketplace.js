(() => {
    "use strict";

    const filters = document.getElementById("marketplace-filter");
    const panel = filters.closest("details");
    const compact = window.matchMedia("(max-width: 960px)");
    function setFilterLayout() {
        panel.open = !compact.matches;
    }
    setFilterLayout();
    compact.addEventListener("change", setFilterLayout);
    filters.addEventListener("invalid", () => { panel.open = true; }, true);

    const sort = document.querySelector("[data-market-sort]");
    sort.addEventListener("change", () => {
        // A chosen sort replaces the server's popularity ordering.
        const trends = filters.elements.namedItem("trends");
        if (trends) trends.disabled = true;
        filters.requestSubmit();
    });

    document.querySelector("[data-market-help]")?.addEventListener("click", () => {
        document.querySelector('.customer-ai-launcher[aria-expanded="false"]')?.click();
    });
})();

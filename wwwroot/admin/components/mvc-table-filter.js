const search = document.querySelector("[data-workspace-search]");
const filter = document.querySelector("[data-workspace-filter]");
const tableBody = document.querySelector("[data-workspace-rows]");
if (search && filter && tableBody) {
function showMatchingRows() {
    const rows = [...tableBody.querySelectorAll("tr")];
    const query = search.value.trim().toLowerCase();
    const value = filter.value === "completed" ? "delivered" : filter.value;
    for (const row of rows) {
        const matchesFilter = value === "all" || (row.dataset.filter || "").toLowerCase().split(" ").includes(value);
        row.hidden = !matchesFilter || !row.textContent.toLowerCase().includes(query);
    }
    const selected = filter.options[filter.selectedIndex]?.text || "All Orders";
    const visible = rows.filter(row => !row.hidden).length;
    const count = document.querySelector("[data-ws-count]");
    if (count) count.textContent = `${visible.toLocaleString()} ${count.dataset.wsCountLabel || "results"}`;
    const empty = document.querySelector("[data-ws-empty]");
    if (empty) empty.hidden = visible !== 0;
    const printedAt = new Date().toLocaleString();
    const meta = document.getElementById("orders-print-meta");
    if (meta) meta.textContent = `${selected} · ${visible} orders · Generated ${printedAt}`;
}
search.addEventListener("input", showMatchingRows);
filter.addEventListener("change", showMatchingRows);
tableBody.addEventListener("workspaceRowsUpdated", () => {
    showMatchingRows();
    const counts = {
        total: tableBody.rows.length,
        "delivery-pending": tableBody.querySelectorAll("[data-delivery-pending]").length,
        "in-progress": tableBody.querySelectorAll('[data-filter="processing"], [data-filter="shipped"]').length,
        delivered: tableBody.querySelectorAll('[data-filter="delivered"]').length
    };
    for (const stat of document.querySelectorAll("[data-order-stat]")) {
        stat.textContent = counts[stat.dataset.orderStat].toLocaleString();
    }
});
showMatchingRows();
}

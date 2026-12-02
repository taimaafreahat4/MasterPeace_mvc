const search = document.querySelector("[data-workspace-search]");
const filter = document.querySelector("[data-workspace-filter]");
const rows = [...document.querySelectorAll("[data-workspace-rows] tr")];
function showMatchingRows() {
    const query = search.value.trim().toLowerCase();
    const value = filter.value === "completed" ? "delivered" : filter.value;
    for (const row of rows) {
        const matchesFilter = value === "all" || (row.dataset.filter || "").toLowerCase().split(" ").includes(value);
        row.hidden = !matchesFilter || !row.textContent.toLowerCase().includes(query);
    }
    const selected = filter.options[filter.selectedIndex]?.text || "All Orders";
    const visible = rows.filter(row => !row.hidden).length;
    const printedAt = new Date().toLocaleString();
    const meta = document.getElementById("orders-print-meta");
    if (meta) meta.textContent = `${selected} · ${visible} orders · Generated ${printedAt}`;
}
search.addEventListener("input", showMatchingRows);
filter.addEventListener("change", showMatchingRows);
showMatchingRows();

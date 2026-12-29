"use strict";

(() => {
  const root = document.getElementById("store-report");
  if (!root) return;

  const refreshButton = document.getElementById("report-refresh");
  const lastUpdated = document.getElementById("report-last-updated");
  const printDate = document.getElementById("report-print-date");
  const storesBody = document.getElementById("report-stores");
  const emptyMessage = document.getElementById("report-empty");
  // Refresh the applied period, so editing a date before Apply does not change the report or its export.
  const params = new URLSearchParams({ from: root.dataset.from, to: root.dataset.to });
  if (root.dataset.orderStatus) params.set("orderStatus", root.dataset.orderStatus);
  const query = params.toString();
  const formatter = new Intl.NumberFormat(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  const formatDate = value => new Intl.DateTimeFormat(undefined, {
    year: "numeric", month: "short", day: "numeric", hour: "2-digit", minute: "2-digit"
  }).format(new Date(value));
  const amount = value => `JOD ${formatter.format(Number(value || 0))}`;
  let refreshing = false;

  function updateSummary(report) {
    const values = {
      storeCount: report.stores.length,
      sales: amount(report.netProductSales),
      commission: amount(report.commission),
      subscriptions: amount(report.aiSubscriptionRevenue)
    };
    for (const [key, value] of Object.entries(values)) {
      root.querySelector(`[data-report-value="${key}"]`).textContent = String(value);
    }
  }

  function updateStores(report) {
    const rows = report.stores.map(store => {
      const tr = document.createElement("tr");
      const storeCell = document.createElement("td");
      const name = document.createElement("strong");
      name.textContent = store.storeName;
      const seller = document.createElement("small");
      seller.textContent = store.sellerName;
      storeCell.append(name, seller);
      tr.append(storeCell);

      for (const value of [store.netProductSales, store.commission, store.sellerEarnings, store.outstandingCommission]) {
        const cell = document.createElement("td");
        cell.className = "simple-report-money";
        cell.textContent = amount(value);
        tr.append(cell);
      }
      if (store.outstandingCommission > 0) tr.lastElementChild.classList.add("is-due");

      const actionCell = document.createElement("td");
      const link = document.createElement("a");
      link.className = "report-link";
      link.href = `/StoreReports/Store/${encodeURIComponent(store.sellerId)}?${query}`;
      link.download = "";
      link.textContent = document.documentElement.lang === "ar" ? "تنزيل PDF" : "Download PDF";
      actionCell.append(link);
      tr.append(actionCell);
      return tr;
    });
    storesBody.replaceChildren(...rows);
    emptyMessage.hidden = rows.length !== 0;
  }

  async function refresh() {
    if (refreshing) return;
    refreshing = true;
    refreshButton.disabled = true;
    refreshButton.classList.add("is-refreshing");
    try {
      const response = await fetch(`${root.dataset.snapshotUrl}?${query}`, {
        headers: { Accept: "application/json" }, cache: "no-store"
      });
      if (!response.ok) throw new Error(`Report refresh failed (${response.status})`);
      const payload = await response.json();
      updateSummary(payload.report);
      updateStores(payload.report);
      const timestamp = formatDate(payload.updatedAtUtc);
      lastUpdated.textContent = timestamp;
      if (printDate) printDate.textContent = timestamp;
      root.classList.remove("report-refresh-error");
    } catch (error) {
      root.classList.add("report-refresh-error");
      console.warn("Stock Mind report refresh failed.", error);
    } finally {
      refreshButton.classList.remove("is-refreshing");
      refreshButton.disabled = false;
      refreshing = false;
    }
  }

  const interval = Math.max(30, Number(root.dataset.refreshSeconds || 60)) * 1000;
  refreshButton.addEventListener("click", refresh);
  window.setInterval(() => {
    if (document.visibilityState === "visible") refresh();
  }, interval);
  refresh();
})();

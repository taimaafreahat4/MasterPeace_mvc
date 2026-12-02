"use strict";

(() => {
  const root = document.getElementById("store-report");
  if (!root) return;

  const refreshButton = document.getElementById("report-refresh");
  const lastUpdated = document.getElementById("report-last-updated");
  const printDate = document.getElementById("report-print-date");
  const storesBody = document.getElementById("report-stores");
  const chart = document.getElementById("report-chart");
  const revenuePanel = document.getElementById("report-revenue");
  const formatter = new Intl.NumberFormat(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 });

  const formatDate = value => new Intl.DateTimeFormat(undefined, {
    year: "numeric", month: "short", day: "numeric", hour: "2-digit", minute: "2-digit"
  }).format(new Date(value));
  const amount = value => `JOD ${formatter.format(Number(value || 0))}`;

  function updateSummary(report) {
    const values = {
      storeCount: report.storeCount,
      productCount: report.productCount,
      sales: amount(report.netProductSales),
      commission: amount(report.commission),
      subscriptions: amount(report.aiSubscriptionRevenue)
    };
    for (const [key, value] of Object.entries(values)) {
      const node = root.querySelector(`[data-report-value="${key}"]`);
      if (node) node.textContent = String(value);
    }
    const notes = {
      stores: `${report.activeStores} approved · ${report.pendingStores} pending`,
      inventory: `${Number(report.availableUnits || 0).toLocaleString()} available units`,
      orders: `${Number(report.paidOrders || 0).toLocaleString()} paid orders · ${Number(report.soldUnits || 0).toLocaleString()} sold units`
    };
    for (const [key, value] of Object.entries(notes)) {
      const node = root.querySelector(`[data-report-note="${key}"]`);
      if (node) node.textContent = value;
    }
    const storeCount = root.querySelector(".report-store-count");
    if (storeCount) storeCount.textContent = `${report.stores.length} ${report.stores.length === 1 ? "store" : "stores"}`;
  }

  function updateStores(report) {
    if (!storesBody) return;
    const from = document.getElementById("report-from")?.value || "";
    const to = document.getElementById("report-to")?.value || "";
    const orderStatus = document.getElementById("report-status")?.value || "";
    const params = new URLSearchParams({ from, to });
    if (orderStatus) params.set("orderStatus", orderStatus);
    const rows = report.stores.map(store => {
      const tr = document.createElement("tr");
      const storeCell = document.createElement("td");
      const name = document.createElement("strong");
      name.textContent = store.storeName;
      const seller = document.createElement("small");
      seller.textContent = `${store.sellerName} · ${store.email}`;
      storeCell.append(name, seller);
      tr.append(storeCell);

      const statusCell = document.createElement("td");
      const status = document.createElement("span");
      status.className = "report-status";
      status.textContent = store.verificationStatus;
      statusCell.append(status);
      tr.append(statusCell);

      const values = [store.productCount, Number(store.availableUnits || 0).toLocaleString(),
        Number(store.soldUnits || 0).toLocaleString(), store.paidOrders, amount(store.netProductSales),
        amount(store.commission), amount(store.sellerEarnings), amount(store.outstandingCommission), amount(store.aiSubscriptionRevenue)];
      for (const value of values) {
        const cell = document.createElement("td");
        cell.textContent = String(value);
        tr.append(cell);
      }

      const actionCell = document.createElement("td");
      const link = document.createElement("a");
      link.className = "report-link";
      link.href = `/StoreReports/Store/${encodeURIComponent(store.sellerId)}?${params.toString()}`;
      link.textContent = "View report ↗";
      actionCell.append(link);
      tr.append(actionCell);
      return tr;
    });
    storesBody.replaceChildren(...rows);
  }

  function updateChart(report) {
    if (!revenuePanel) return;
    const existingChart = document.getElementById("report-chart");
    const existingLegend = revenuePanel.querySelector(".report-legend");
    const existingEmpty = revenuePanel.querySelector(".report-empty-state");
    existingChart?.remove();
    existingLegend?.remove();
    existingEmpty?.remove();

    if (!report.monthlyRevenue.length) {
      const empty = document.createElement("div");
      empty.className = "report-empty-state";
      empty.setAttribute("role", "status");
      empty.innerHTML = '<span class="bi bi-graph-up" aria-hidden="true"></span><strong>No paid activity for this period</strong><p>Try a wider date range to see marketplace sales and commission trends.</p>';
      revenuePanel.append(empty);
      return;
    }

    const peak = Math.max(1, ...report.monthlyRevenue.map(point => Number(point.sales || 0)));
    const newChart = document.createElement("div");
    newChart.className = "report-chart";
    newChart.id = "report-chart";
    newChart.setAttribute("role", "img");
    newChart.setAttribute("aria-label", "Monthly net sales and commission chart");
    for (const point of report.monthlyRevenue) {
      const column = document.createElement("div");
      column.className = "report-chart-column";
      column.title = `${point.label}: ${amount(point.sales)} net sales, ${amount(point.commission)} commission, ${amount(point.subscriptionRevenue)} subscriptions`;
      const bar = document.createElement("div");
      bar.className = "report-bar";
      bar.style.height = `${Math.max(4, Number(point.sales || 0) / peak * 100)}%`;
      const commission = document.createElement("i");
      commission.style.height = `${point.sales ? Number(point.commission || 0) / Number(point.sales) * 100 : 0}%`;
      bar.append(commission);
      const label = document.createElement("small");
      label.textContent = point.label;
      column.append(bar, label);
      newChart.append(column);
    }
    const legend = document.createElement("div");
    legend.className = "report-legend";
    legend.innerHTML = '<span><i class="legend-sales"></i>Net product sales</span><span><i class="legend-commission"></i>30% commission portion</span><span>Subscription revenue is listed separately by store</span>';
    revenuePanel.append(newChart, legend);
  }

  async function refresh() {
    const from = document.getElementById("report-from")?.value || "";
    const to = document.getElementById("report-to")?.value || "";
    const orderStatus = document.getElementById("report-status")?.value || "";
    const query = new URLSearchParams({ from, to });
    if (orderStatus) query.set("orderStatus", orderStatus);
    const url = `${root.dataset.snapshotUrl}?${query.toString()}`;
    refreshButton?.classList.add("is-refreshing");
    if (refreshButton) refreshButton.disabled = true;
    try {
      const response = await fetch(url, { headers: { Accept: "application/json" }, cache: "no-store" });
      if (!response.ok) throw new Error(`Report refresh failed (${response.status})`);
      const payload = await response.json();
      const report = payload.report;
      updateSummary(report);
      updateStores(report);
      updateChart(report);
      const timestamp = formatDate(payload.updatedAtUtc);
      if (lastUpdated) lastUpdated.textContent = timestamp;
      if (printDate) printDate.textContent = timestamp;
      root.classList.remove("report-refresh-error");
    } catch (error) {
      root.classList.add("report-refresh-error");
      console.warn("Stock Mind report refresh failed.", error);
    } finally {
      refreshButton?.classList.remove("is-refreshing");
      if (refreshButton) refreshButton.disabled = false;
    }
  }

  const period = Math.max(30, Number(root.dataset.refreshSeconds || 60)) * 1000;
  refreshButton?.addEventListener("click", refresh);
  window.setInterval(() => {
    if (document.visibilityState === "visible") refresh();
  }, period);
  refresh();
})();

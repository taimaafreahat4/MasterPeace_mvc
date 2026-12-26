for (const element of document.querySelectorAll("[data-order-refresh]")) {
    const url = element.dataset.orderRefresh;
    if (!url) continue;

    const isCount = element.hasAttribute("data-order-count");
    let lastMarkup = element.innerHTML.trim();
    let timer;
    let pending = false;
    let stopped = false;

    async function refresh() {
        if (pending || stopped || document.hidden) return;
        pending = true;

        try {
            const response = await fetch(url, { cache: "no-store", signal: AbortSignal.timeout(10000) });
            if (response.redirected || [401, 403, 404].includes(response.status)) {
                stopped = true;
                return;
            }
            if (!response.ok) return;

            if (isCount) {
                const count = await response.json();
                element.textContent = count;
                element.hidden = count === 0;
                element.title = `${count} orders awaiting a delivery estimate`;
                element.setAttribute("aria-label", element.title);
                return;
            }

            const markup = (await response.text()).trim();
            if (markup === lastMarkup || element.contains(document.activeElement)) return;
            element.innerHTML = markup;
            lastMarkup = markup;
            if (element.hasAttribute("data-workspace-rows")) {
                element.dispatchEvent(new Event("workspaceRowsUpdated"));
            }
            document.dispatchEvent(new Event("orderTrackingUpdated"));
            stopped = Boolean(element.querySelector("[data-order-refresh-complete]"));
        } catch {
            // Keep the current view during a temporary connection problem.
        } finally {
            pending = false;
            if (!stopped && !document.hidden) timer = setTimeout(refresh, 3000);
        }
    }

    document.addEventListener("visibilitychange", () => {
        clearTimeout(timer);
        if (!document.hidden) refresh();
    });
    refresh();
}

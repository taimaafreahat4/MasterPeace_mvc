(() => {
    const bell = document.querySelector("[data-admin-notification-bell]");
    const badge = bell?.querySelector("[data-admin-notification-count]");
    if (!bell || !badge) return;

    let newestId = null;
    let busy = false;

    function update(summary) {
        const unread = Math.max(0, Number(summary.unread) || 0);
        document.querySelectorAll("[data-admin-section-count]").forEach(item => {
            const count = Math.max(0,Number(summary.sections?.[item.dataset.adminSectionCount]) || 0);
            item.textContent = count > 99 ? "99+" : String(count);
            item.hidden = count === 0;
        });
        badge.textContent = unread > 99 ? "99+" : String(unread);
        badge.hidden = unread === 0;
        bell.setAttribute("aria-label", `Notifications, ${unread} unread`);
        bell.title = unread ? `${unread} unread notification${unread === 1 ? "" : "s"}` : "Notifications";
        return unread;
    }

    function showToast(item) {
        document.querySelector("[data-admin-notification-toast]")?.remove();
        const toast = document.createElement("section");
        toast.className = "sm-admin-notification-toast";
        toast.dataset.adminNotificationToast = "true";
        toast.setAttribute("role", "status");
        toast.setAttribute("aria-live", "polite");
        const icon = document.createElement("span");
        icon.className = "sm-admin-notification-toast__icon";
        icon.innerHTML = '<i class="bi bi-bell-fill" aria-hidden="true"></i>';
        const copy = document.createElement("div");
        copy.className = "sm-admin-notification-toast__copy";
        const title = document.createElement("strong");
        title.textContent = item.title || "New admin notification";
        const message = document.createElement("p");
        message.textContent = item.message || "There is a new update to review.";
        copy.append(title, message);
        if (item.href) {
            const link = document.createElement("a");
            link.href = item.href;
            link.dataset.adminNotificationRead = item.id;
            link.textContent = "Open update";
            copy.append(link);
        }
        const close = document.createElement("button");
        close.type = "button";
        close.setAttribute("aria-label", "Dismiss notification");
        close.textContent = "×";
        close.addEventListener("click", () => toast.remove());
        toast.append(icon, copy, close);
        document.body.append(toast);
        window.setTimeout(() => toast.remove(), 8000);
    }

    async function refresh() {
        if (busy || document.visibilityState === "hidden") return;
        busy = true;
        try {
            const response = await fetch(bell.dataset.countUrl, { cache: "no-store", credentials: "same-origin" });
            if (!response.ok || response.redirected) return;
            const payload = await response.json();
            const summary = typeof payload === "number" ? {unread:payload,sections:{},newestId:"0"} : payload;
            update(summary);
            const latest = BigInt(summary.newestId || "0");
            if (newestId !== null && latest > newestId) {
                const inboxResponse = await fetch("/Profile/NotificationInbox?unreadOnly=true", { cache: "no-store", credentials: "same-origin" });
                if (inboxResponse.ok && !inboxResponse.redirected) {
                    const inbox = await inboxResponse.json();
                    const item = inbox.items?.find(item => BigInt(item.id) > newestId);
                    if (item) showToast(item);
                }
            }
            newestId = newestId === null || latest > newestId ? latest : newestId;
        } catch { /* Keep the last confirmed count visible during a brief connection issue. */ }
        finally { busy = false; }
    }

    async function markRead(url, values) {
        const token = document.querySelector('input[name="__RequestVerificationToken"]')?.value;
        if (!token) return;
        const body = new URLSearchParams({ ...values, __RequestVerificationToken:token });
        await Promise.race([
            fetch(url,{method:"POST",body,credentials:"same-origin",keepalive:true}),
            new Promise(resolve=>window.setTimeout(resolve,2000))
        ]);
    }
    document.addEventListener("click",async event => {
        if (event.button || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
        const link = event.target.closest?.("a[data-admin-notification-section],a[data-admin-notification-read]");
        if (!link || link.target === "_blank") return;
        const section = link.dataset.adminNotificationSection;
        if (section === "all") return;
        event.preventDefault();
        try {
            if (link.dataset.adminNotificationRead)
                await markRead("/Profile/Read",{notificationId:link.dataset.adminNotificationRead,inbox:"true"});
            else if (section)
                await markRead("/Profile/ReadAdminSection",{section});
        } catch { /* Navigation still works; unread counts require a confirmed server response. */ }
        window.location.assign(link.href);
    });
    refresh();
    window.setInterval(refresh, 5000);
    document.addEventListener("visibilitychange", () => { if (document.visibilityState === "visible") refresh(); });
})();

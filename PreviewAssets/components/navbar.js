/* =====================================================
   STOCK MIND - SHARED NAVBAR
   مكانه: components/navbar.js
===================================================== */

/* جذر المشروع محسوب من مكان هاد الملف (بيشتغل من أي صفحة) */
var NAVBAR_SRC  = (typeof NAVBAR_SRC !== "undefined" && NAVBAR_SRC) ||
                  (document.currentScript ? document.currentScript.src : "");
var NAVBAR_ROOT = NAVBAR_SRC ? new URL("../", NAVBAR_SRC).href : "/";
var NAVBAR_IS_MVC_ASSET = NAVBAR_SRC
    ? new URL(NAVBAR_SRC, location.href).pathname.startsWith("/github-assets/")
    : false;
var NAVBAR_LINK_ROOT = NAVBAR_IS_MVC_ASSET ? new URL("/", location.href).href : NAVBAR_ROOT;
var NAVBAR_DEFAULT_AVATAR = NAVBAR_ROOT + "components/stockmind-symbol.png?v=transparent-logo-2";
var NAVBAR_WORDMARK = NAVBAR_ROOT + "components/stockmind-wordmark-dark.png?v=white-stock-1";
var NAVBAR_SYMBOL = NAVBAR_ROOT + "components/stockmind-symbol.png?v=transparent-logo-2";

/* Pages that load the navbar through load-navbar.js do not have a server layout.
 * Load the shared language behavior once for those pages as well. */
(function ensureStockMindLanguageScript() {
    if (window.stockMindLanguage || document.querySelector('script[data-stockmind-language]')) return;
    const script = document.createElement("script");
    script.src = new URL("language.js?v=photo-editor-1", NAVBAR_SRC || location.href).href;
    script.dataset.stockmindLanguage = "true";
    document.head.appendChild(script);
})();


/* =====================================================
   STORAGE HELPERS
===================================================== */

function readNavbarStorage(key, fallback) {
    try {
        const raw = localStorage.getItem(key) ?? sessionStorage.getItem(key);
        return raw ? JSON.parse(raw) : fallback;
    } catch (error) {
        console.error("Could not read " + key, error);
        return fallback;
    }
}

/* المستخدم المسجّل دخوله (من login.js) + بيانات حسابه المحفوظة */
function getNavbarUser() {
    if (window.stockMindDatabaseHome) return window.stockMindDatabaseHome.user;

    // MVC pages use the authenticated server session. Browser storage can
    // contain a different account from an earlier preview session.
    if (NAVBAR_IS_MVC_ASSET) return null;

    const session = readNavbarStorage("stockMindUser", null);

    if (!session || !session.loggedIn) return null;

    const saved = readNavbarStorage("stockMindAccount", null);

    const sameAccount =
        saved && saved.email && session.email &&
        String(saved.email).toLowerCase() === String(session.email).toLowerCase();

    /* ندمج بيانات الحساب المحفوظ بس إذا كان نفس الشخص */
    const merged = sameAccount ? { ...saved } : {};

    Object.keys(session).forEach(key => {
        if (session[key] !== "" && session[key] != null) {
            merged[key] = session[key];
        }
    });

    merged.loggedIn = true;

    return merged;
}


/* =====================================================
   INITIALIZE NAVBAR
   (بتتنفذ لحالها بعد ما النافبار يظهر بالصفحة)
===================================================== */

function initStockMindNavbar() {
    setupNavbarMobileMenu();

    const brand = document.querySelector(".navbar-logo");
    const logo = brand?.querySelector(".navbar-logo-image");
    if (brand) brand.href = NAVBAR_IS_MVC_ASSET ? "/Home/Index" : NAVBAR_LINK_ROOT + "home/index.html";
    if (logo) logo.src = NAVBAR_WORDMARK;
    document.querySelectorAll("[data-nav-route]").forEach(link => {
        link.href = new URL(!NAVBAR_IS_MVC_ASSET && link.dataset.navPreviewRoute
            ? link.dataset.navPreviewRoute : link.dataset.navRoute, NAVBAR_LINK_ROOT).href;
    });
    updateNavbarCurrentLink();

    const user       = getNavbarUser();
    const isLoggedIn = Boolean(user);

    const guestButtons = document.getElementById("guestButtons");
    const userProfile  = document.getElementById("userProfile");

    /* قبل الدخول: Login + Sign Up | بعد الدخول: الصورة والاسم */
    if (guestButtons) guestButtons.hidden = isLoggedIn;
    if (userProfile)  userProfile.hidden  = !isLoggedIn;

    // Keep Navbar cart working even when served from a nested project folder.
    const cartLink = document.querySelector(".navbar-cart-link");
    if (cartLink) {
        cartLink.href = NAVBAR_IS_MVC_ASSET ? "/Cart/Index" : NAVBAR_LINK_ROOT + "cart/cart.html";
    }
    const favoriteLink = document.querySelector(".favorite-icon a");
    if (favoriteLink) {
        favoriteLink.href = NAVBAR_IS_MVC_ASSET ? "/Market/Favorites" : NAVBAR_LINK_ROOT + "favorite/favorite.html";
    }
    updateNavbarCartCount();
    updateNavbarFavoriteCount();
    setupNavbarNotifications();

    if (!isLoggedIn) {
        closeProfileDropdown();
        return;
    }

    /* ---------- بيانات المستخدم ---------- */

    const profileImage  = document.getElementById("profileImage");
    const username      = document.getElementById("username");
    const menuUserName  = document.getElementById("menuUserName");
    const menuUserEmail = document.getElementById("menuUserEmail");

    const displayName =
        user.name ||
        user.username ||
        (user.email ? String(user.email).split("@")[0] : "") ||
        "User";

    const displayRole = String(user.role || "Buyer");

    /* الصورة */
    if (profileImage) {
        profileImage.onerror = () => {
            profileImage.onerror = null;
            profileImage.src = NAVBAR_DEFAULT_AVATAR;
        };
        profileImage.src = user.image || NAVBAR_DEFAULT_AVATAR;
        profileImage.alt = displayName + " profile picture";
    }

    /* الاسم الأول جنب الصورة */
    if (username) {
        username.textContent = displayName.trim().split(" ")[0];
        username.title = displayName + " (" + displayRole + ")";
    }

    /* الاسم الكامل والإيميل داخل القائمة */
    if (menuUserName)  menuUserName.textContent  = displayName;
    if (menuUserEmail) menuUserEmail.textContent = user.email || "";

    const authenticatedRole = document.querySelector(".stockmind-nav")?.dataset.authRole;
    setupRoleLinks(authenticatedRole || displayRole);
    setupProfileDropdown();
    setupNavbarLogout();
}


/* =====================================================
   روابط القائمة حسب الدور (Admin / Seller / Buyer)
===================================================== */

function setupRoleLinks(role) {
    const menu = document.getElementById("profileMenu");

    if (!menu) return;

    const normalizedRole = String(role || "buyer").toLowerCase();

    const dash = document.getElementById("dashboardLink");
    const storeProfile = document.getElementById("sellerStoreProfileLink");
    const edit = document.getElementById("editProfileLink");
    const sellerMessages = document.getElementById("sellerMessagesLink");
    const sellerEarnings = document.getElementById("sellerEarningsLink");
    const settings = document.getElementById("settingsLink");

    const setLabel = (link, text) => {
        const label = link && link.querySelector("span:last-child");

        if (label) {
            label.textContent = text;
        }
    };

    // Default routes for a buyer
    let routes = {
        dashboard: NAVBAR_IS_MVC_ASSET ? "/Buyer/Index" : NAVBAR_LINK_ROOT + "buyer-dashboard/dashboard.html",
        dashboardLabel: "My Dashboard",
        profile: NAVBAR_IS_MVC_ASSET ? "/Profile/Edit" : NAVBAR_LINK_ROOT + "profile/profile.html#edit-profile",
        settings: NAVBAR_IS_MVC_ASSET ? "/Settings/Index" : NAVBAR_LINK_ROOT + "settings/settings.html"
    };

    // Admin routes
    if (normalizedRole.includes("admin")) {
        routes = {
            dashboard: NAVBAR_IS_MVC_ASSET ? "/Admin/Index" : NAVBAR_LINK_ROOT + "admin/dashboard/dashboard.html",
            dashboardLabel: "Admin Dashboard",
            profile: NAVBAR_IS_MVC_ASSET ? "/Profile/Index" : NAVBAR_LINK_ROOT + "admin/profile/profile.html",
            settings: NAVBAR_IS_MVC_ASSET ? "/Admin/Settings" : NAVBAR_LINK_ROOT + "admin/settings/settings.html"
        };
    }

    // Seller routes
    else if (normalizedRole.includes("seller")) {
        routes = {
            dashboard: NAVBAR_IS_MVC_ASSET ? "/Seller/Index" : NAVBAR_LINK_ROOT + "seller/stockmind_seller_center/dashboard.html",
            dashboardLabel: "Seller Dashboard",
            profile: NAVBAR_IS_MVC_ASSET ? "/Profile/Edit" : NAVBAR_LINK_ROOT + "profile/profile.html#edit-profile",
            settings: NAVBAR_IS_MVC_ASSET ? "/Settings/Index" : NAVBAR_LINK_ROOT + "settings/settings.html"
        };
    }

    if (storeProfile) {
        const isSeller = normalizedRole.includes("seller");
        storeProfile.hidden = !isSeller;
        if (isSeller) storeProfile.href = NAVBAR_IS_MVC_ASSET ? "/Seller/StoreProfile" : NAVBAR_LINK_ROOT + "seller/stockmind_seller_center/store-profile.html";
    }
    if (sellerMessages) {
        const isSeller = normalizedRole.includes("seller");
        sellerMessages.hidden = !isSeller;
        if (isSeller) sellerMessages.href = NAVBAR_LINK_ROOT + "SellerCommunication";
    }
    if (sellerEarnings) {
        const isSeller = normalizedRole.includes("seller");
        sellerEarnings.hidden = !isSeller;
        if (isSeller) sellerEarnings.href = NAVBAR_LINK_ROOT + "SellerFinance";
    }

    // Always use absolute project-root URLs
    if (dash) {
        dash.href = routes.dashboard;
        setLabel(dash, routes.dashboardLabel);
    }

    if (edit) {
        edit.href = routes.profile;
    }

    if (settings) {
        settings.href = routes.settings;
    }
}


/* =====================================================
   PROFILE DROPDOWN
===================================================== */

function setupProfileDropdown() {

    const trigger = document.getElementById("profileTrigger");
    const menu    = document.getElementById("profileMenu");
    const profile = document.getElementById("userProfile");

    if (!trigger || !menu || !profile) return;

    if (trigger.dataset.ready === "true") return;
    trigger.dataset.ready = "true";

    trigger.addEventListener("click", event => {
        event.stopPropagation();

        const shouldOpen = menu.hidden;

        menu.hidden = !shouldOpen;
        trigger.setAttribute("aria-expanded", String(shouldOpen));
    });

    menu.addEventListener("click", event => {
        event.stopPropagation();
    });

    document.addEventListener("click", event => {
        if (!profile.contains(event.target)) {
            closeProfileDropdown();
        }
    });

    document.addEventListener("keydown", event => {
        if (event.key === "Escape") {
            closeProfileDropdown();
        }
    });
}

function closeProfileDropdown() {

    const trigger = document.getElementById("profileTrigger");
    const menu    = document.getElementById("profileMenu");

    if (menu)    menu.hidden = true;
    if (trigger) trigger.setAttribute("aria-expanded", "false");
}


/* =====================================================
   LOG OUT
===================================================== */

function setupNavbarLogout() {

    const logoutButton = document.getElementById("logoutBtn");

    if (!logoutButton) return;
    if (logoutButton.dataset.ready === "true") return;

    logoutButton.dataset.ready = "true";

    logoutButton.addEventListener("click", () => {
        const databaseLogout = document.getElementById("stockmind-db-logout");
        if (databaseLogout) {
            databaseLogout.requestSubmit();
            return;
        }

        /* بنمسح بيانات الدخول بس. الحساب المحفوظ والسلة والمفضلة بيضلوا */
        ["stockMindUser", "user"].forEach(key => {
            localStorage.removeItem(key);
            sessionStorage.removeItem(key);
        });

        window.location.href = NAVBAR_LINK_ROOT + "home/index.html";
    });
}


/* =====================================================
   CART COUNTER
===================================================== */

function updateNavbarCartCount() {

    let cart = [];
    try { cart = JSON.parse(sessionStorage.getItem("stockMindCart") || "[]"); }
    catch { cart = []; }
    const badge = document.getElementById("cartCount");

    if (!badge) return;

    const databaseCount = Number(window.stockMindDatabaseHome?.cartCount);
    const count = Number.isFinite(databaseCount) ? databaseCount : Array.isArray(cart) ? cart.length : 0;
    badge.textContent = String(count);
    badge.hidden = count === 0;
}


/* =====================================================
   FAVORITES COUNTER
===================================================== */

function updateNavbarFavoriteCount() {

    const favorites = readNavbarStorage("stockMindFavorites", []);
    const badge     = document.getElementById("favoriteCount");

    if (!badge) return;

    const databaseHome = window.stockMindDatabaseHome;
    const databaseCount = Number(databaseHome?.favoritesCount);
    const count = Number.isFinite(databaseCount) ? Math.max(0, databaseCount) : Array.isArray(favorites) ? favorites.length : 0;
    badge.textContent = String(count);
    badge.hidden = count === 0;
}

function getStockMindNotifications() {
    const saved = readNavbarStorage("stockMindNotifications", []);
    return Array.isArray(saved) ? saved : [];
}

function stockMindNotificationHref(item) {
    if (window.stockMindDatabaseHome?.user) return item.href || "#";

    if (item?.kind === "seller-listing") {
        return `${NAVBAR_LINK_ROOT}seller/stockmind_seller_center/marketplace.html`;
    }
    if (item?.kind === "feedback-review") {
        return `${NAVBAR_LINK_ROOT}home/index.html#testimonials`;
    }
    if (item?.kind === "subscription" && item.orderId) {
        return `${NAVBAR_LINK_ROOT}seller/stockmind_seller_center/subscription-confirmation.html?order=${encodeURIComponent(item.orderId)}`;
    }
    return item?.orderId
        ? `${NAVBAR_LINK_ROOT}checkout/tracking/tracking.html?order=${encodeURIComponent(item.orderId)}`
        : "#";
}

function stockMindNotificationIcon(kind) {
    if (kind === "shipping") return "🚚";
    if (kind === "delivered") return "✓";
    if (kind === "subscription") return "✦";
    if (kind === "seller-listing") return "▦";
    if (kind === "feedback-review") return "✦";
    return "▣";
}

function notificationBelongsToViewer(item) {
    const user = getNavbarUser();
    const email = String(user?.email || sessionStorage.getItem("stockMindGuestEmail") || "").trim().toLowerCase();
    const userId = String(user?.id || user?.username || "");
    if (item.recipientEmail && String(item.recipientEmail).trim().toLowerCase() !== email) return false;
    if (item.recipientUserId && userId && String(item.recipientUserId) !== userId) return false;
    if (item.recipientEmail || item.recipientUserId) return Boolean(email || userId);
    return true;
}

const surfacedNotificationIds = new Set(getStockMindNotifications().map(item => item.id));

let navbarNotificationFilter = "all";
let navbarInbox = null;
const inboxIcons = {
    shipping: "bi-truck", delivered: "bi-check2-circle", subscription: "bi-stars", invoice: "bi-receipt",
    "seller-listing": "bi-box-seam", "feedback-review": "bi-chat-left-text"
};

function formatInboxTime(value) {
    const date = new Date(value);
    if (!value || !Number.isFinite(date.getTime())) return "";
    const minutes = Math.max(0, Math.floor((Date.now() - date.getTime()) / 60000));
    if (minutes < 1) return "Just now";
    if (minutes < 60) return minutes + " min ago";
    if (minutes < 1440) return Math.floor(minutes / 60) + " hr ago";
    return new Intl.DateTimeFormat(undefined, {month:"short",day:"numeric",year:"numeric"}).format(date);
}

function renderNavbarNotifications() {
    const databaseInbox = Boolean(window.stockMindDatabaseHome?.user);
    if (databaseInbox && !navbarInbox) return;
    const list = document.getElementById("notificationList");
    const badge = document.getElementById("notificationCount");
    if (!list || !badge) return;
    const visible = databaseInbox ? navbarInbox.items : getStockMindNotifications().filter(notificationBelongsToViewer);
    const unread = databaseInbox ? navbarInbox.unread : visible.filter(item => !item.readAt).length;
    badge.textContent = unread > 99 ? "99+" : String(unread);
    badge.hidden = unread === 0;
    document.getElementById("notificationTrigger")?.setAttribute("aria-label", `Notifications (${unread} unread)`);
    const summary = document.getElementById("notificationSummary");
    if (summary) summary.textContent = unread ? `${unread} unread update${unread === 1 ? "" : "s"}` : "You're all caught up";
    const markAll = document.getElementById("markNotificationsRead");
    if (markAll) markAll.disabled = unread === 0;
    const items = !databaseInbox && navbarNotificationFilter === "unread" ? visible.filter(item => !item.readAt) : visible;
    list.replaceChildren();
    if (!items.length) {
        const empty = document.createElement("div");
        empty.className = "notification-empty";
        empty.textContent = navbarNotificationFilter === "unread" ? "No unread notifications." : "Your updates will appear here.";
        list.append(empty);
        return;
    }
    items.slice(0, 15).forEach(item => {
        const link = document.createElement("a");
        link.className = `notification-item${(item.isRead ?? Boolean(item.readAt)) ? "" : " is-unread"}`;
        link.dataset.notificationId = item.id;
        link.dataset.kind = item.kind || "order";
        link.href = stockMindNotificationHref(item);
        const icon = document.createElement("span");
        icon.className = "notification-item__icon";
        icon.setAttribute("aria-hidden", "true");
        const symbol = document.createElement("i");
        symbol.className = "bi " + (inboxIcons[item.kind] || "bi-bag-check");
        icon.append(symbol);
        const copy = document.createElement("span"); copy.className = "notification-item__copy";
        const title = document.createElement("strong"); title.textContent = item.title || "Order update";
        const message = document.createElement("small"); message.textContent = item.message || "There is an update to your order.";
        const time = document.createElement("time"); time.dateTime = item.createdAt || ""; time.textContent = formatInboxTime(item.createdAt);
        copy.append(title, message, time);
        if (databaseInbox && item.href) {
            const action = document.createElement("span");
            action.className = "notification-item__action";
            action.textContent = item.kind === "seller-payout" ? "View payout receipt" : item.kind === "invoice" ? "View invoice" : ["seller-sale","seller-delivery"].includes(item.kind) ? "View sale details" : item.kind === "delivery-receipt" ? "View delivery proof" : "Track order";
            const arrow = document.createElement("i");
            arrow.className = "bi bi-arrow-right notification-item__arrow";
            arrow.setAttribute("aria-hidden", "true");
            action.append(arrow);
            copy.append(action);
        }
        link.append(icon, copy); list.append(link);
    });
}

function showOrderToast(item) {
    const toast = document.createElement("div"); toast.className = "stock-mind-toast";
    const icon = document.createElement("span"); icon.className = "stock-mind-toast__icon"; icon.textContent = stockMindNotificationIcon(item.kind);
    const copy = document.createElement("span"); copy.className = "stock-mind-toast__copy";
    const title = document.createElement("strong"); title.textContent = item.title || "Order update";
    const message = document.createElement("small"); message.textContent = item.message || "There is an update to your order."; copy.append(title, message);
    if (item.orderId) { const link = document.createElement("a"); link.className = "stock-mind-toast__link"; link.href = stockMindNotificationHref(item); link.textContent = item.kind === "subscription" ? "View subscription →" : "View order →"; copy.append(link); }
    const close = document.createElement("button"); close.type = "button"; close.className = "stock-mind-toast__close"; close.setAttribute("aria-label", "Dismiss notification"); close.textContent = "×"; close.addEventListener("click", () => toast.remove());
    toast.append(icon, copy, close); document.body.append(toast); requestAnimationFrame(() => toast.classList.add("is-visible"));
    setTimeout(() => { toast.classList.remove("is-visible"); setTimeout(() => toast.remove(), 250); }, 6500);
}

function announceOrderNotification(item) {
    if (!item?.id || surfacedNotificationIds.has(item.id) || !notificationBelongsToViewer(item)) return;
    surfacedNotificationIds.add(item.id); showOrderToast(item);
    if ("Notification" in window && Notification.permission === "granted") {
        try { new Notification(item.title || "Order update", {body:item.message || "There is an update to your order.",icon:NAVBAR_SYMBOL,tag:item.id}); } catch (_) {}
    }
}

function addStockMindNotification(data) {
    if (!data) return null;
    const all = getStockMindNotifications();
    const duplicate = data.orderId && all.find(item => item.orderId === data.orderId && item.kind === data.kind && item.recipientEmail === data.recipientEmail);
    if (duplicate) return duplicate;
    const item = {id:`notice-${Date.now()}-${Math.random().toString(36).slice(2,7)}`,kind:data.kind || "order",orderId:data.orderId || "",recipientEmail:data.recipientEmail || "",recipientUserId:data.recipientUserId || "",title:data.title || "Order update",message:data.message || "There is an update to your order.",createdAt:new Date().toISOString(),readAt:""};
    try { localStorage.setItem("stockMindNotifications", JSON.stringify([item,...all].slice(0,60))); }
    catch (error) { console.warn("Could not save notification:", error); return null; }
    renderNavbarNotifications(); announceOrderNotification(item);
    window.dispatchEvent(new Event("stockMindNotificationsUpdated"));
    return item;
}

function setupNavbarNotifications() {
    const trigger = document.getElementById("notificationTrigger");
    const panel = document.getElementById("notificationPanel");
    const wrap = document.getElementById("navbarNotifications");
    const signedIn = Boolean(getNavbarUser());
    if (wrap) {
        wrap.hidden = !signedIn;
        wrap.style.display = signedIn ? "" : "none";
    }
    if (!signedIn) {
        if (panel) panel.hidden = true;
        trigger?.setAttribute("aria-expanded", "false");
        return;
    }
    if (!trigger || !panel) return;
    const databaseInbox = Boolean(window.stockMindDatabaseHome?.user);
    let latestRequest = 0;
    let loadedFilter;
    const list = document.getElementById("notificationList");
    const summary = document.getElementById("notificationSummary");
    const markAll = document.getElementById("markNotificationsRead");

    async function refreshInbox(force = false) {
        const request = ++latestRequest;
        const filter = navbarNotificationFilter;
        const url = new URL("Profile/NotificationInbox", NAVBAR_LINK_ROOT);
        url.searchParams.set("unreadOnly", String(filter === "unread"));
        try {
            const response = await fetch(url, { cache: "no-store", signal: AbortSignal.timeout(10000) });
            if (!response.ok || response.redirected) throw new Error("Inbox unavailable");
            const data = await response.json();
            if (request !== latestRequest) return;
            const changed = loadedFilter !== filter || JSON.stringify(navbarInbox) !== JSON.stringify(data);
            navbarInbox = data;
            loadedFilter = filter;
            if (force || changed) renderNavbarNotifications();
        } catch {
            if (request === latestRequest && (force || !navbarInbox) && summary) {
                summary.textContent = "Could not refresh notifications.";
            }
        }
    }

    async function markRead(notificationId) {
        const token = document.querySelector('#stockmind-db-logout input[name="__RequestVerificationToken"]')?.value;
        if (!token) throw new Error("Missing request token");
        const body = new URLSearchParams({ inbox: "true", __RequestVerificationToken: token });
        if (notificationId) body.set("notificationId", notificationId);
        const response = await fetch(new URL("Profile/Read", NAVBAR_LINK_ROOT), {
            method: "POST", body, signal: AbortSignal.timeout(5000)
        });
        if (response.status !== 204) throw new Error("Could not mark notifications as read");
    }

    renderNavbarNotifications();
    if (trigger.dataset.ready === "true") return;
    trigger.dataset.ready = "true";
    function closeInbox(restoreFocus = false) {
        panel.hidden = true;
        trigger.setAttribute("aria-expanded", "false");
        if (restoreFocus) trigger.focus();
    }
    trigger.addEventListener("click", () => {
        if (!panel.hidden) return closeInbox();
        panel.hidden = false;
        trigger.setAttribute("aria-expanded", "true");
        if (databaseInbox) refreshInbox();
        else renderNavbarNotifications();
    });
    document.getElementById("closeNotificationPanel")?.addEventListener("click", () => closeInbox(true));
    const filters = panel.querySelectorAll("[data-notification-filter]");
    filters.forEach(button => button.addEventListener("click", () => {
        navbarNotificationFilter = button.dataset.notificationFilter;
        filters.forEach(filter => filter.setAttribute("aria-pressed", String(filter === button)));
        if (databaseInbox) {
            if (list) list.replaceChildren();
            refreshInbox(true);
        } else renderNavbarNotifications();
    }));
    panel.addEventListener("click", async event => {
        const link = event.target.closest("[data-notification-id]"); if (!link) return;
        if (databaseInbox) {
            const destination = link.getAttribute("href");
            if (destination !== "#" && (!link.classList.contains("is-unread")
                || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey)) return;
            event.preventDefault();
            if (link.dataset.saving === "true") return;
            link.dataset.saving = "true";
            try {
                await markRead(link.dataset.notificationId);
                if (destination === "#") await refreshInbox(true);
            } catch {
                if (summary) summary.textContent = "Could not mark this notification as read.";
            } finally {
                delete link.dataset.saving;
                if (destination !== "#") window.location.assign(destination);
            }
            return;
        }
        const all = getStockMindNotifications(); const item = all.find(note => note.id === link.dataset.notificationId);
        if (item && !item.readAt) { item.readAt = new Date().toISOString(); localStorage.setItem("stockMindNotifications", JSON.stringify(all)); }
        if (link.getAttribute("href") === "#") { event.preventDefault(); renderNavbarNotifications(); }
    });
    markAll?.addEventListener("click", async () => {
        if (databaseInbox) {
            markAll.disabled = true;
            try {
                await markRead();
                await refreshInbox(true);
            } catch {
                if (summary) summary.textContent = "Could not mark notifications as read.";
                markAll.disabled = false;
            }
            return;
        }
        const ids = new Set(getStockMindNotifications().filter(notificationBelongsToViewer).map(item => item.id));
        const now = new Date().toISOString();
        localStorage.setItem("stockMindNotifications", JSON.stringify(getStockMindNotifications().map(item => ids.has(item.id) && !item.readAt ? {...item,readAt:now} : item)));
        renderNavbarNotifications();
    });
    const desktopButton = document.getElementById("enableDesktopNotifications");
    if (databaseInbox) {
        const footer = desktopButton?.closest(".notification-footer");
        if (footer) footer.hidden = true;
        if (markAll) markAll.disabled = true;
        refreshInbox();
        const timer = setInterval(() => {
            if (!trigger.isConnected) clearInterval(timer);
            else if (!document.hidden && !list?.contains(document.activeElement)) refreshInbox();
        }, 10000);
    }
    const desktopLabel = desktopButton?.querySelector("span");
    function updateDesktopButton() {
        if (!desktopButton || !desktopLabel) return;
        const permission = "Notification" in window ? Notification.permission : "unsupported";
        desktopButton.disabled = permission !== "default";
        desktopLabel.textContent = {
            granted:"Desktop alerts on", denied:"Desktop alerts blocked", unsupported:"Desktop alerts unavailable"
        }[permission] || "Enable desktop alerts";
    }
    desktopButton?.addEventListener("click", async () => {
        if ("Notification" in window && Notification.permission === "default") await Notification.requestPermission();
        updateDesktopButton();
    });
    updateDesktopButton();
    document.addEventListener("click", event => {
        if (!panel.hidden && !wrap?.contains(event.target)) closeInbox();
    });
    wrap?.addEventListener("keydown", event => {
        if (event.key !== "Escape" || panel.hidden) return;
        event.stopPropagation();
        closeInbox(true);
    });
}

window.addStockMindNotification = addStockMindNotification;
window.updateNavbarNotifications = renderNavbarNotifications;

/* Demo order lifecycle: delivery events are saved per buyer and appear in-app. */
const demoOrderTimers = new Map();
function setStockMindOrderStatus(orderId, nextStatus) {
    let orders = [];
    try { orders = JSON.parse(localStorage.getItem("stockMindOrders") || "[]"); } catch (_) {}
    const index = orders.findIndex(order => String(order.orderId) === String(orderId));
    if (index < 0) return {ok:false, message:"Order not found."};
    const order = orders[index];
    const current = String(order.status || "Processing").toLowerCase();
    const next = String(nextStatus || "").toLowerCase();
    const allowed = {processing:["shipped","cancelled"], shipped:["delivered"], delivered:[], cancelled:[]};
    if (current === next) return {ok:true, order};
    if (!allowed[current]?.includes(next)) return {ok:false, message:`Cannot change order from ${order.status} to ${nextStatus}.`};
    const label = next.charAt(0).toUpperCase() + next.slice(1);
    const now = new Date().toISOString();
    order.status = label;
    order.updatedAt = now;
    order.statusHistory = [...(Array.isArray(order.statusHistory) ? order.statusHistory : []), {status:label,at:now}];
    if (next === "shipped") order.trackingNumber = order.trackingNumber || `TRK-${String(orderId).replace(/\D/g, "").slice(-8)}`;
    orders[index] = order;
    try {
        localStorage.setItem("stockMindOrders", JSON.stringify(orders));
        localStorage.setItem("stockMindLastOrder", JSON.stringify(order));
        sessionStorage.setItem("stockMindLastOrder", JSON.stringify(order));
    } catch (error) { return {ok:false, message:"Could not save the order update."}; }
    const recipientEmail = String(order.buyerAccountEmail || order.buyerEmail || order.customer?.email || "").trim().toLowerCase();
    const recipientUserId = order.buyerId || "";
    const notices = {
        shipped:{kind:"shipping",title:"Your order is on the way",message:`Order ${order.orderId} has been handed over for delivery.`},
        delivered:{kind:"delivered",title:"Your order was delivered",message:`Order ${order.orderId} has arrived. You can now share your feedback.`},
        cancelled:{kind:"cancelled",title:"Order cancelled",message:`Order ${order.orderId} was cancelled.`}
    };
    addStockMindNotification({...notices[next],orderId:order.orderId,recipientEmail,recipientUserId});
    window.dispatchEvent(new Event("stockMindOrdersUpdated"));
    scheduleDemoOrderProgress(order);
    return {ok:true,order};
}

function scheduleDemoOrderProgress(order) {
    if (!order?.orderId) return;
    const prior = demoOrderTimers.get(String(order.orderId));
    if (prior) clearTimeout(prior);
    demoOrderTimers.delete(String(order.orderId));
    if (!order.demoAutoDelivery) return;
    const status = String(order.status || "Processing").toLowerCase();
    let nextStatus = "";
    let dueAt = 0;
    if (status === "processing") { nextStatus = "shipped"; dueAt = Date.parse(order.demoShippingAt || "") || Date.now() + 3500; }
    else if (status === "shipped") { nextStatus = "delivered"; dueAt = Date.parse(order.demoDeliveredAt || "") || Date.now() + 8500; }
    if (!nextStatus) return;
    const timer = setTimeout(() => {
        const result = setStockMindOrderStatus(order.orderId, nextStatus);
        if (result.ok) window.dispatchEvent(new Event("stockMindOrdersUpdated"));
    }, Math.max(250, dueAt - Date.now()));
    demoOrderTimers.set(String(order.orderId), timer);
}

function initializeDemoOrderProgress() {
    try {
        const orders = JSON.parse(localStorage.getItem("stockMindOrders") || "[]");
        if (Array.isArray(orders)) orders.forEach(scheduleDemoOrderProgress);
    } catch (_) {}
}

window.setStockMindOrderStatus = setStockMindOrderStatus;
initializeDemoOrderProgress();


/* =====================================================
   MOBILE MENU
===================================================== */

function updateNavbarCurrentLink() {
    const current = new URL(location.href);
    document.querySelectorAll("[data-nav-route]").forEach(link => {
        const target = new URL(link.href);
        const isCurrent = target.pathname === current.pathname && (!target.hash || target.hash === current.hash);
        if (isCurrent) link.setAttribute("aria-current", target.hash ? "location" : "page");
        else link.removeAttribute("aria-current");
    });
}

function setupNavbarMobileMenu() {

    const mobileMenu = document.getElementById("mobileMenu");
    const navInner   = document.getElementById("navInner");

    if (!mobileMenu || !navInner) return;
    if (mobileMenu.dataset.ready === "true") return;

    mobileMenu.dataset.ready = "true";

    function setMenuOpen(isOpen) {
        navInner.classList.toggle("mobile-open", isOpen);
        mobileMenu.setAttribute("aria-expanded", String(isOpen));
        mobileMenu.setAttribute("aria-label", isOpen ? "Close navigation menu" : "Open navigation menu");
    }
    setMenuOpen(false);
    mobileMenu.addEventListener("click", event => {
        event.preventDefault();
        setMenuOpen(!navInner.classList.contains("mobile-open"));
    });
    navInner.querySelector("#navLinks")?.addEventListener("click", event => {
        if (event.target.closest("a")) setMenuOpen(false);
    });
    document.addEventListener("click", event => {
        if (!navInner.contains(event.target)) setMenuOpen(false);
    });
    navInner.addEventListener("keydown", event => {
        if (event.key === "Escape" && navInner.classList.contains("mobile-open")) {
            setMenuOpen(false);
            mobileMenu.focus();
        }
    });
    window.addEventListener("hashchange", updateNavbarCurrentLink);
}


/* =====================================================
   EVENTS (تحديث العدادات / تغيّر المستخدم)
===================================================== */

if (!window.stockMindNavbarEventsReady) {

    window.stockMindNavbarEventsReady = true;

    window.addEventListener("cartUpdated", updateNavbarCartCount);
    window.addEventListener("favoritesUpdated", updateNavbarFavoriteCount);
    window.addEventListener("userUpdated", initStockMindNavbar);

    window.addEventListener("storage", event => {
        if (event.key === "stockMindNotifications") renderNavbarNotifications();
        if (event.key === "stockMindOrders") initializeDemoOrderProgress();
        if (
            event.key === "stockMindCart" ||
            event.key === "stockMindFavorites" ||
            event.key === "stockMindUser" ||
            event.key === "stockMindAccount"
        ) {
            initStockMindNavbar();
        }
    });
}


/* =====================================================
   AUTO START
   بيستنى النافبار يتحمّل بالصفحة وبعدين بيشغّله لحاله
===================================================== */

(function autoInitNavbar() {

    if (document.getElementById("guestButtons")) {
        initStockMindNavbar();
        return;
    }

    const obs = new MutationObserver(() => {
        if (document.getElementById("guestButtons")) {
            obs.disconnect();
            initStockMindNavbar();
        }
    });

    obs.observe(document.documentElement, { childList: true, subtree: true });

    setTimeout(() => obs.disconnect(), 15000);

})();

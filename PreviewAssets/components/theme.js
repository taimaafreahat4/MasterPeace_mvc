(function () {
    "use strict";

    if (window.__stockMindThemeReady) return;
    window.__stockMindThemeReady = true;

    const storageKey = "stockMindTheme";
    const modes = new Set(["system", "light", "dark"]);
    const media = window.matchMedia?.("(prefers-color-scheme: dark)");
    let currentMode = readMode();
    let nextId = 0;

    function readMode() {
        try {
            const value = localStorage.getItem(storageKey);
            if (modes.has(value)) return value;
        } catch { /* Use the preference cookie when storage is unavailable. */ }
        return document.cookie.match(/(?:^|;\s*)stockMindTheme=(system|light|dark)(?:;|$)/)?.[1] || "system";
    }

    function language() {
        return document.documentElement.lang === "ar" ? "ar" : "en";
    }

    function isDark() {
        return currentMode === "dark" || (currentMode === "system" && Boolean(media?.matches));
    }

    function syncWordmarks(dark) {
        document.querySelectorAll('img[data-stockmind-wordmark-light], img[src*="stockmind-wordmark.png"]').forEach(image => {
            if (!image.dataset.stockmindWordmarkLight) {
                image.dataset.stockmindWordmarkLight = image.getAttribute("src") || image.src;
            }
            const lightSource = image.dataset.stockmindWordmarkLight;
            image.src = dark
                ? lightSource.replace(/stockmind-wordmark\.png(?=[?#]|$)/, "stockmind-wordmark-dark.png")
                : lightSource;
        });
    }

    function apply(mode) {
        currentMode = modes.has(mode) ? mode : "system";
        document.cookie = "stockMindTheme=" + currentMode + "; Path=/; Max-Age=31536000; SameSite=Lax" + (location.protocol === "https:" ? "; Secure" : "");
        const dark = isDark();
        const root = document.documentElement;
        root.dataset.themeMode = currentMode;
        root.dataset.theme = dark ? "dark" : "light";
        root.style.colorScheme = dark ? "dark" : "light";
        syncWordmarks(dark);

        document.querySelectorAll("[data-stockmind-theme-control]").forEach(control => {
            control.dataset.mode = currentMode;
            control.dataset.effective = dark ? "dark" : "light";
            control.querySelectorAll("[data-theme-mode]").forEach(option => {
                const selected = currentMode === option.dataset.themeMode ||
                    (currentMode === "system" && (dark ? "dark" : "light") === option.dataset.themeMode);
                option.setAttribute("aria-checked", String(selected));
                option.classList.toggle("is-selected", selected);
            });
        });
        localizeControls(language());
    }

    function set(mode) {
        if (mode !== "light" && mode !== "dark") return;
        currentMode = mode;
        try { localStorage.setItem(storageKey, currentMode); } catch { /* private browsing */ }
        apply(currentMode);
    }

    function close(control, returnFocus) {
        const trigger = control.querySelector("[data-stockmind-theme-trigger]");
        const menu = control.querySelector("[data-stockmind-theme-menu]");
        if (!trigger || !menu || menu.hidden) return;
        menu.hidden = true;
        trigger.setAttribute("aria-expanded", "false");
        if (returnFocus) trigger.focus();
    }

    function closeOthers(except) {
        document.querySelectorAll("[data-stockmind-theme-control]").forEach(control => {
            if (control !== except) close(control, false);
        });
    }

    function open(control, focusChoice) {
        closeOthers(control);
        const trigger = control.querySelector("[data-stockmind-theme-trigger]");
        const menu = control.querySelector("[data-stockmind-theme-menu]");
        menu.hidden = false;
        trigger.setAttribute("aria-expanded", "true");
        if (control.classList.contains("stockmind-theme-control--admin") && window.matchMedia("(max-width: 800px)").matches) {
            const rect = trigger.getBoundingClientRect();
            const width = menu.offsetWidth;
            const height = menu.offsetHeight;
            const left = Math.max(8, Math.min(rect.left, window.innerWidth - width - 8));
            let top = rect.top - height - 8;
            if (top < 8) top = Math.min(window.innerHeight - height - 8, rect.bottom + 8);
            menu.style.left = left + "px";
            menu.style.top = Math.max(8, top) + "px";
        } else {
            menu.style.left = "";
            menu.style.top = "";
        }
        if (focusChoice) {
            const active = menu.querySelector('[aria-checked="true"]') || menu.querySelector("[data-theme-mode]");
            active?.focus();
        }
    }

    function sunIcon() {
        const svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
        svg.setAttribute("viewBox", "0 0 24 24");
        svg.setAttribute("width", "19");
        svg.setAttribute("height", "19");
        svg.setAttribute("aria-hidden", "true");
        svg.classList.add("stockmind-theme-sun");
        svg.innerHTML = '<circle cx="12" cy="12" r="4"></circle><path d="M12 2v2m0 16v2M4.93 4.93l1.42 1.42m11.3 11.3 1.42 1.42M2 12h2m16 0h2M4.93 19.07l1.42-1.42m11.3-11.3 1.42-1.42"></path>';
        return svg;
    }

    function modeIcon(mode) {
        const svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
        svg.setAttribute("viewBox", "0 0 24 24");
        svg.setAttribute("width", "17");
        svg.setAttribute("height", "17");
        svg.setAttribute("aria-hidden", "true");
        svg.classList.add("stockmind-theme-option-icon");
        svg.innerHTML = mode === "light"
            ? '<circle cx="12" cy="12" r="4"></circle><path d="M12 2v2m0 16v2M4.93 4.93l1.42 1.42m11.3 11.3 1.42 1.42M2 12h2m16 0h2M4.93 19.07l1.42-1.42m11.3-11.3 1.42-1.42"></path>'
            : '<path d="M20.2 15.2A8.5 8.5 0 0 1 8.8 3.8 8.6 8.6 0 1 0 20.2 15.2Z"></path>';
        return svg;
    }

    function makeOption(mode) {
        const button = document.createElement("button");
        button.type = "button";
        button.className = "stockmind-theme-option";
        button.dataset.themeMode = mode;
        button.setAttribute("role", "menuitemradio");
        button.setAttribute("aria-checked", "false");
        button.append(modeIcon(mode));
        const text = document.createElement("span");
        text.dataset.themeOptionText = mode;
        text.textContent = mode === "light" ? "Light" : "Dark";
        button.append(text);
        const check = document.createElement("span");
        check.className = "stockmind-theme-check";
        check.setAttribute("aria-hidden", "true");
        check.textContent = "✓";
        button.append(check);

        button.addEventListener("click", () => {
            set(mode);
            close(button.closest("[data-stockmind-theme-control]"), true);
        });
        return button;
    }

    function makeControl(admin = false) {
        const wrapper = document.createElement("div");
        wrapper.className = "stockmind-theme-control" + (admin ? " stockmind-theme-control--admin" : "");
        wrapper.dataset.stockmindThemeControl = "true";
        wrapper.dataset.mode = currentMode;

        const id = "stockmind-theme-menu-" + (++nextId);
        const trigger = document.createElement("button");
        trigger.type = "button";
        trigger.className = "stockmind-theme-trigger";
        trigger.dataset.stockmindThemeTrigger = "true";
        trigger.setAttribute("aria-haspopup", "menu");
        trigger.setAttribute("aria-expanded", "false");
        trigger.setAttribute("aria-controls", id);
        trigger.append(sunIcon());

        const visibleLabel = document.createElement("span");
        visibleLabel.className = "stockmind-theme-visible-label";
        visibleLabel.dataset.stockmindThemeVisibleLabel = "true";
        visibleLabel.textContent = "Appearance";
        trigger.append(visibleLabel);

        const caret = document.createElement("span");
        caret.className = "stockmind-theme-caret";
        caret.setAttribute("aria-hidden", "true");
        trigger.append(caret);

        const menu = document.createElement("div");
        menu.className = "stockmind-theme-menu";
        menu.id = id;
        menu.dataset.stockmindThemeMenu = "true";
        menu.setAttribute("role", "menu");
        menu.hidden = true;
        menu.append(makeOption("light"), makeOption("dark"));
        wrapper.append(trigger, menu);

        trigger.addEventListener("click", () => {
            if (menu.hidden) open(wrapper, false);
            else close(wrapper, false);
        });
        trigger.addEventListener("keydown", event => {
            if (event.key === "ArrowDown" || event.key === "Enter" || event.key === " ") {
                event.preventDefault();
                open(wrapper, true);
            }
        });
        menu.addEventListener("keydown", event => {
            const options = [...menu.querySelectorAll("[data-theme-mode]")];
            const index = options.indexOf(document.activeElement);
            let target = null;
            if (event.key === "Escape") {
                event.preventDefault();
                close(wrapper, true);
            } else if (event.key === "ArrowDown" || event.key === "ArrowUp") {
                event.preventDefault();
                const delta = event.key === "ArrowDown" ? 1 : -1;
                target = options[(index + delta + options.length) % options.length];
            } else if (event.key === "Home") target = options[0];
            else if (event.key === "End") target = options.at(-1);
            if (target) {
                event.preventDefault();
                target.focus();
            }
        });
        return wrapper;
    }

    function localizeControls(lang) {
        const ar = lang === "ar";
        document.querySelectorAll("[data-stockmind-theme-control]").forEach(control => {
            const trigger = control.querySelector("[data-stockmind-theme-trigger]");
            const label = control.querySelector("[data-stockmind-theme-visible-label]");
            if (!trigger) return;
            trigger.setAttribute("aria-label", ar ? "اختيار مظهر الموقع" : "Choose site theme");
            trigger.title = ar ? "اختيار المظهر" : "Choose theme";
            if (label) label.textContent = ar ? "المظهر" : "Appearance";
            control.querySelectorAll("[data-theme-option-text]").forEach(option => {
                const mode = option.dataset.themeOptionText;
                option.textContent = mode === "light" ? (ar ? "فاتح" : "Light") : (ar ? "داكن" : "Dark");
            });
        });
    }

    function ensureControl() {
        const navActions = document.getElementById("navActions");
        const sidebar = document.querySelector(".admin-sidebar");
        const controls = [...document.querySelectorAll("[data-stockmind-theme-control]")];

        if (navActions) {
            const host = navActions.querySelector(".nav-icon-group") || navActions;
            let control = host.querySelector("[data-stockmind-theme-control]");
            if (!control) {
                control = makeControl(false);
                const languageControl = host.querySelector("[data-language-toggle]")?.closest(".stockmind-language-control");
                host.insertBefore(control, languageControl || host.firstElementChild);
            }
            document.querySelectorAll(".stockmind-theme-control--floating").forEach(item => item.remove());
        } else if (sidebar) {
            let control = sidebar.querySelector("[data-stockmind-theme-control]");
            if (!control) {
                control = makeControl(true);
            }
            const preferences = sidebar.querySelector(".sidebar-quick-controls");
            const bottom = sidebar.querySelector(".sidebar-bottom");
            if (preferences && control.parentNode !== preferences) preferences.append(control);
            else if (!preferences && bottom && control.parentNode !== bottom) bottom.insertBefore(control, bottom.firstElementChild);
            else if (!preferences && !bottom && !control.parentNode) sidebar.append(control);
            document.querySelectorAll(".stockmind-theme-control--floating").forEach(item => item.remove());
        } else if (!controls.length && document.body) {
            const control = makeControl(false);
            control.classList.add("stockmind-theme-control--floating");
            document.body.append(control);
        }

        apply(currentMode);
    }

    window.stockMindTheme = { get: () => currentMode, set, apply };
    apply(currentMode);
    window.addEventListener("beforeprint", () => syncWordmarks(false));
    window.addEventListener("afterprint", () => syncWordmarks(isDark()));
    if (media?.addEventListener) media.addEventListener("change", () => {
        if (currentMode === "system") apply("system");
    });
    else media?.addListener?.(() => {
        if (currentMode === "system") apply("system");
    });
    window.addEventListener("storage", event => {
        if (event.key === storageKey) apply(modes.has(event.newValue) ? event.newValue : "system");
        if (event.key === "stockMindLanguage") localizeControls(event.newValue === "ar" ? "ar" : "en");
    });
    document.addEventListener("click", event => {
        if (!event.target.closest?.("[data-stockmind-theme-control]")) closeOthers(null);
    });
    window.addEventListener("stockMindLanguageChanged", event => {
        localizeControls(event.detail?.language === "ar" ? "ar" : "en");
    });

    function initialize() {
        ensureControl();
        const observer = new MutationObserver(records => {
            const addedControlHost = records.some(record => [...record.addedNodes].some(node =>
                node.nodeType === Node.ELEMENT_NODE && (node.matches?.("#navActions,.admin-sidebar") || node.querySelector?.("#navActions,.admin-sidebar"))));
            if (addedControlHost) ensureControl();
        });
        observer.observe(document.body, { childList: true, subtree: true });
        window.setTimeout(() => observer.disconnect(), 15000);
    }

    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", initialize, { once: true });
    else initialize();
})();

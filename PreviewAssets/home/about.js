(() => {
    const labels = Array.from(document.querySelectorAll("[data-about-ar]"), element => ({
        element,
        english: element.textContent,
        arabic: element.dataset.aboutAr
    }));
    const sectionNav = document.querySelector(".about-jump");
    const englishNavLabel = sectionNav?.getAttribute("aria-label");

    function updateLanguage(language) {
        const arabic = language === "ar";
        for (const label of labels) {
            label.element.textContent = arabic ? label.arabic : label.english;
        }
        sectionNav?.setAttribute("aria-label", arabic ? sectionNav.dataset.aboutArLabel : englishNavLabel);
    }

    window.addEventListener("stockMindLanguageChanged", event => updateLanguage(event.detail.language));
    updateLanguage(window.stockMindLanguage?.get() ?? document.documentElement.lang);

    document.querySelector("[data-about-chat]")?.addEventListener("click", () => {
        const panel = document.getElementById("customer-ai-panel");
        const launcher = document.querySelector(".customer-ai-launcher");
        if (!panel || !launcher) return;
        if (typeof panel.showPopover === "function") {
            if (!panel.matches(":popover-open")) panel.showPopover();
        } else if (!panel.hasAttribute("data-ai-open")) {
            launcher.click();
        }
    });
})();

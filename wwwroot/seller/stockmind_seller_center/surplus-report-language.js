(() => {
    const report = document.querySelector("[data-surplus-translation-url]");
    if (!report) return;

    const elements = [...report.querySelectorAll("[data-surplus-text]")];
    const original = Object.fromEntries(elements.map(element =>
        [element.dataset.surplusText, element.textContent.trim()]));
    const status = report.querySelector("[data-surplus-translation-status]");
    const message = status.querySelector("[data-surplus-translation-message]");
    const retry = status.querySelector("[data-surplus-translation-retry]");
    const translations = new Map();
    const requests = new Map();
    let currentLanguage;
    let revision = 0;

    function needsTranslation(text, language) {
        const letters = text.match(/\p{L}/gu)?.length ?? 0;
        const arabic = [...text].filter(character =>
            /[\u0600-\u06ff]/u.test(character) && /\p{L}/u.test(character)).length;
        return language === "ar" ? letters > 0 && arabic * 2 < letters : arabic > 0;
    }

    function show(values) {
        for (const element of elements) {
            element.textContent = values[element.dataset.surplusText] ?? original[element.dataset.surplusText];
            element.setAttribute("dir", "auto");
        }
    }

    function showStatus(language, failed = false) {
        status.hidden = false;
        message.textContent = language === "ar"
            ? (failed ? "تعذّرت ترجمة النص المحفوظ. تأكد من تشغيل Ollama ثم حاول مرة أخرى." : "جاري ترجمة تفاصيل التحليل…")
            : (failed ? "The saved text could not be translated. Make sure Ollama is running, then try again." : "Translating analysis details…");
        retry.hidden = !failed;
        retry.textContent = language === "ar" ? "إعادة المحاولة" : "Try again";
    }

    function load(language) {
        if (!requests.has(language)) {
            const url = new URL(report.dataset.surplusTranslationUrl, location.href);
            url.searchParams.set("language", language);
            const request = fetch(url, { headers: { Accept: "application/json" }, credentials: "same-origin" })
                .then(response => {
                    if (!response.ok) throw new Error("Translation unavailable");
                    return response.json();
                })
                .then(values => {
                    for (const [key, text] of Object.entries(original)) {
                        if (text && (typeof values[key] !== "string" || !values[key].trim()))
                            throw new Error("Translation incomplete");
                    }
                    translations.set(language, values);
                    return values;
                })
                .finally(() => requests.delete(language));
            requests.set(language, request);
        }
        return requests.get(language);
    }

    async function apply(language) {
        currentLanguage = language === "ar" ? "ar" : "en";
        const target = currentLanguage;
        const requestRevision = ++revision;
        status.hidden = true;
        if (translations.has(target)) {
            show(translations.get(target));
            return;
        }
        show(original);
        if (!Object.values(original).some(text => needsTranslation(text, target))) return;

        showStatus(target);
        try {
            const values = await load(target);
            if (requestRevision !== revision) return;
            show(values);
            status.hidden = true;
        } catch {
            if (requestRevision === revision) showStatus(target, true);
        }
    }

    retry.addEventListener("click", () => apply(currentLanguage));
    window.addEventListener("stockMindLanguageChanged", event => apply(event.detail.language));
    apply(window.stockMindLanguage?.get() ?? document.documentElement.lang);
})();

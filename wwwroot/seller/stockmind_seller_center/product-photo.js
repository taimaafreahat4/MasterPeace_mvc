(() => {
    const panel = document.querySelector("[data-product-photo]");
    if (!panel) return;
    const find = name => panel.querySelector("[data-photo-" + name + "]");
    const input = find("input");
    const form = input.form;
    const dialog = find("dialog"), openEditor = find("open"), selection = find("selection");
    const defaultCard = panel.querySelector("[data-photo-default-card]");
    function showEditor() {
        if (!original || dialog.open) return;
        document.documentElement.classList.add("photo-editor-open");
        dialog.showModal();
        cropFields.forEach(field => field.disabled = !!pending);
        drawSelection(false);
    }
    function closeEditor() {
        pending?.abort();
        dialog.close();
    }
    async function openEditorForPhoto() {
        if (!original && panel.dataset.defaultPhoto) {
            panel.querySelectorAll("[data-photo-open]").forEach(button => button.disabled = true);
            report("loadingDefault");
            try {
                const response = await fetch(panel.dataset.defaultPhoto, { credentials: "same-origin" });
                if (!response.ok || new URL(response.url).origin !== location.origin) throw new Error("uncertain");
                const blob = await response.blob();
                if (blob.size <= 0 || !["image/jpeg", "image/png", "image/webp"].includes(blob.type)) throw new Error("photoInvalid");
                const extension = blob.type === "image/png" ? "png" : blob.type === "image/webp" ? "webp" : "jpg";
                original = new File([blob], "listing-photo." + extension, { type: blob.type });
                originalUrl = URL.createObjectURL(original);
                find("original").src = originalUrl;
                find("workspace").hidden = false;
                selection.hidden = false;
                if (defaultCard) defaultCard.hidden = true;
                previewSelected(original);
                restore.hidden = false;
                report("ready");
            } catch (error) {
                report(messages[error.message] ? error.message : "uncertain");
                panel.querySelectorAll("[data-photo-open]").forEach(button => button.disabled = false);
                return;
            }
            panel.querySelectorAll("[data-photo-open]").forEach(button => button.disabled = false);
        }
        showEditor();
    }
    panel.querySelectorAll("[data-photo-open]").forEach(button => button.addEventListener("click", openEditorForPhoto));
    find("close").addEventListener("click", closeEditor);
    find("done").addEventListener("click", closeEditor);
    dialog.addEventListener("cancel", event => { event.preventDefault(); closeEditor(); });
    dialog.addEventListener("close", () => {
        document.documentElement.classList.remove("photo-editor-open");
        cropFields.forEach(field => field.disabled = true);
        if (!selection.hidden) [...panel.querySelectorAll("[data-photo-open]")].find(button => !button.closest("[hidden]"))?.focus({ preventScroll: true });
    });
    dialog.addEventListener("click", event => {
        if (event.target !== dialog) return;
        const rect = dialog.getBoundingClientRect();
        if (event.clientX < rect.left || event.clientX > rect.right || event.clientY < rect.top || event.clientY > rect.bottom) closeEditor();
    });
    dialog.addEventListener("keydown", event => {
        if (event.key === "Enter" && event.target.matches("input")) event.preventDefault();
    });
    const enhance = find("enhance"), cancel = find("cancel"), apply = find("apply"), restore = find("restore");
    const result = find("result"), status = find("status"), background = find("background"), lighting = find("lighting");
    let original = null, enhanced = null, originalUrl = null, enhancedUrl = null, selectedUrl = null, pending = null;
    function previewSelected(file) {
        if (selectedUrl) URL.revokeObjectURL(selectedUrl);
        selectedUrl = file ? URL.createObjectURL(file) : null;
        if (selectedUrl) find("selected").src = selectedUrl;
        else if (panel.dataset.defaultPhoto) find("selected").src = panel.dataset.defaultPhoto;
        else find("selected").removeAttribute("src");
    }
    let crop = null, drag = null;
    const stage = find("crop-stage"), box = find("crop-box"), sourceImage = find("original");
    const cropFields = ["x", "y", "width", "height"].map(name => find("crop-" + name));
    cropFields.forEach(field => field.disabled = true);
    function drawSelection(syncFields = true) {
        if (!crop || !sourceImage.naturalWidth) { box.hidden = true; return; }
        const area = stage.getBoundingClientRect();
        const scale = Math.min(area.width / sourceImage.naturalWidth, area.height / sourceImage.naturalHeight);
        const width = sourceImage.naturalWidth * scale, height = sourceImage.naturalHeight * scale;
        Object.assign(box.style, { left:((area.width-width)/2+crop.x*width)+"px", top:((area.height-height)/2+crop.y*height)+"px",
            width:(crop.width*width)+"px", height:(crop.height*height)+"px" });
        box.hidden = false;
        if (syncFields) cropFields.forEach((field,index) => field.value = Math.round(crop[["x","y","width","height"][index]]*100));
    }
    cropFields.forEach(field => field.addEventListener("input", () => {
        if (pending || !original) return;
        const [x,y,width,height] = cropFields.map(field => Number(field.value)/100);
        if (![x,y,width,height].every(Number.isFinite) || x<0 || y<0 || x>.95 || y>.95 || width<.05 || height<.05) return;
        crop = {x,y,width:Math.min(width,1-x),height:Math.min(height,1-y)};
        drawSelection(false);
    }));
    new ResizeObserver(() => drawSelection(false)).observe(stage);
    function point(event) {
        const area = stage.getBoundingClientRect();
        const scale = Math.min(area.width / sourceImage.naturalWidth, area.height / sourceImage.naturalHeight);
        const width = sourceImage.naturalWidth * scale, height = sourceImage.naturalHeight * scale;
        const left = (area.width - width) / 2, top = (area.height - height) / 2;
        return { x: Math.max(0, Math.min(1, (event.clientX - area.left - left) / width)),
            y: Math.max(0, Math.min(1, (event.clientY - area.top - top) / height)), width, height, left, top };
    }
    stage.addEventListener("pointerdown", event => {
        if (!original || pending || !sourceImage.naturalWidth) return;
        drag = point(event); stage.setPointerCapture(event.pointerId); event.preventDefault();
    });
    stage.addEventListener("pointermove", event => {
        if (!drag) return;
        const end = point(event);
        crop = { x: Math.min(drag.x,end.x), y: Math.min(drag.y,end.y),
            width: Math.abs(drag.x-end.x), height: Math.abs(drag.y-end.y) };
        drawSelection();
    });
    stage.addEventListener("pointerup", () => {
        drag = null;
        if (crop && (crop.width < .05 || crop.height < .05)) { crop = null; box.hidden = true; }
    });
    stage.addEventListener("pointercancel", () => { drag = null; crop = null; box.hidden = true; });
    function resetSelection() {
        crop = null; box.hidden = true;
        cropFields.forEach((field,index) => field.value = index < 2 ? 0 : 100);
    }
    find("reset-crop").addEventListener("click", resetSelection);
    async function processingPhoto() {
        if (!crop && original.size <= 1572864) return original;
        const canvas = document.createElement("canvas");
        const area = crop ?? { x: 0, y: 0, width: 1, height: 1 };
        const width = sourceImage.naturalWidth * area.width, height = sourceImage.naturalHeight * area.height;
        const scale = Math.min(1, 1400 / Math.max(width,height));
        canvas.width = Math.round(width*scale); canvas.height = Math.round(height*scale);
        canvas.getContext("2d").drawImage(sourceImage, area.x*sourceImage.naturalWidth,
            area.y*sourceImage.naturalHeight, width, height, 0, 0, canvas.width, canvas.height);
        let blob = await new Promise(resolve => canvas.toBlob(resolve,"image/webp",.9));
        if (blob?.size > 1572864) blob = await new Promise(resolve => canvas.toBlob(resolve,"image/webp",.76));
        if (!blob || blob.size > 1572864) throw new Error("photoInvalid");
        return new File([blob], "product-focus.webp", {type:"image/webp"});
    }
    const messages = {
        ready: ["Original photo selected. Enhance it to preview the result.", "الصورة الأصلية محددة. اضغط تحسين لمعاينة النتيجة."],
        loadingDefault: ["Loading the photo from your listing…", "جارٍ تحميل صورة المنتج من قائمتك…"],
        working: ["Preparing your photo with AI… The first run may take longer.", "جارٍ تجهيز الصورة بالذكاء الاصطناعي… قد تستغرق أول محاولة وقتًا أطول."],
        preview: ["Preview ready. Choose “Use enhanced photo” to use it in your listing.", "المعاينة جاهزة. اضغط «استخدام الصورة المحسّنة» لاستخدامها في إعلان المنتج."],
        manualRecommended: ["Background removed. Automatic product framing was unavailable; select the product area and enhance again if needed.", "تمت إزالة الخلفية. تعذّر تحديد المنتج تلقائيًا؛ حدّد منطقته في الصورة ثم أعد التحسين إذا لزم."],
        applied: ["Enhanced photo selected for your listing.", "تم اختيار الصورة المحسّنة لإعلان المنتج."],
        cancelled: ["Enhancement cancelled.", "تم إلغاء التحسين."],
        photoInvalid: ["Choose a valid JPG, PNG or WEBP up to 1.5 MB.", "اختر صورة JPG أو PNG أو WEBP صالحة بحجم لا يتجاوز 1.5 ميغابايت."],
        photoUnclear: ["The product could not be separated clearly. Try a closer photo with a simpler background.", "تعذّر عزل المنتج بوضوح. جرّب صورة أقرب بخلفية أبسط."],
        photoBusy: ["Photo enhancement is busy. Try again shortly.", "تحسين الصور مشغول حاليًا. حاول بعد قليل."],
        photoTimeout: ["Enhancement took too long. Try again.", "استغرق التحسين وقتًا طويلًا. حاول مرة أخرى."],
        photoUnavailable: ["Photo enhancement is temporarily unavailable. Try again shortly.", "تحسين الصور غير متاح مؤقتًا. حاول بعد قليل."],
        signIn: ["Sign in with your seller account to enhance this photo.", "سجّل الدخول بحساب البائع لتحسين الصورة."],
        uncertain: ["Could not prepare the photo. Your original is still available.", "تعذّر تجهيز الصورة. ما زالت الصورة الأصلية متاحة."],
        wait: ["Finish or cancel photo enhancement before submitting.", "انتظر انتهاء تحسين الصورة أو ألغِه قبل الإرسال."]
    };
    let statusKey = null;
    function showFilename() {
        find("filename").textContent = input.files[0]?.name || (document.documentElement.lang === "ar" ? "لم تُحدّد صورة بعد" : "No photo selected");
    }
    function report(key) {
        statusKey = key;
        status.textContent = messages[key]?.[document.documentElement.lang === "ar" ? 1 : 0] ?? "";
        status.classList.toggle("is-error", key && !["ready", "working", "preview", "manualRecommended", "applied", "cancelled"].includes(key));
        find("dialog-status").textContent = status.textContent;
        find("dialog-status").classList.toggle("is-error", status.classList.contains("is-error"));
    }
    window.addEventListener("stockMindLanguageChanged", () => { if (statusKey) report(statusKey); showFilename(); });
    showFilename();
    function busy(active) {
        panel.setAttribute("aria-busy", String(active));
        enhance.disabled = active;
        apply.disabled = active;
        restore.disabled = active;
        cropFields.forEach(field => field.disabled = active || !dialog.open);
        cancel.hidden = !active;
    }
    function attach(file) {
        const files = new DataTransfer();
        files.items.add(file);
        input.files = files.files;
        previewSelected(file);
        showFilename();
        const listingPreview = form.querySelector('.market-image-preview');
        if (listingPreview) { listingPreview.querySelector('img').src = selectedUrl; listingPreview.querySelector('img').hidden = false; listingPreview.querySelector('span').hidden = true; }
    }
    function discardResult() {
        enhanced = null;
        if (enhancedUrl) URL.revokeObjectURL(enhancedUrl);
        enhancedUrl = null;
        find("enhanced").removeAttribute("src");
        result.hidden = true;
    }
    input.addEventListener("change", () => {
        pending?.abort();
        pending = null;
        busy(false);
        original = input.files[0] ?? null;
        if (defaultCard) defaultCard.hidden = !!original;
        showFilename();
        resetSelection(); drag = null;
        if (originalUrl) URL.revokeObjectURL(originalUrl);
        originalUrl = null;
        discardResult();
        restore.hidden = false;
        selection.hidden = true;
        previewSelected(null);
        find("workspace").hidden = true;
        if (!original) { report(null); return; }
        if (original.size <= 0 || original.size > Number(input.dataset.maxFileBytes || 1572864) || !["image/jpeg", "image/png", "image/webp"].includes(original.type)) {
            original = null;
            input.value = "";
            if (defaultCard) defaultCard.hidden = false;
            showFilename();
            report("photoInvalid");
            find("original").removeAttribute("src");
            return;
        }
        originalUrl = URL.createObjectURL(original);
        find("original").src = originalUrl;
        previewSelected(original);
        selection.hidden = false;
        find("workspace").hidden = false;
        report("ready");
        showEditor();
    });
    enhance.addEventListener("click", async () => {
        if (!original || pending) return;
        const source = original;
        const controller = new AbortController();
        pending = controller;
        busy(true);
        report("working");
        try {
            const data = new FormData();
            data.set("photo", await processingPhoto());
            data.set("background", background.value);
            data.set("improveLighting", String(lighting.checked));
            data.set("automaticFocus", String(!crop && find("auto-focus").checked));
            data.set("productName", form.querySelector('[name="ProductName"], [name="Name"]')?.value ?? "");
            data.set("__RequestVerificationToken", form.querySelector('[name="__RequestVerificationToken"]')?.value ?? "");
            const response = await fetch(panel.dataset.enhanceUrl, {
                method: "POST", credentials: "same-origin", headers: { Accept: "image/jpeg,image/webp,application/json" },
                body: data, signal: AbortSignal.any([controller.signal, AbortSignal.timeout(160000)])
            });
            if (controller.signal.aborted || original !== source) return;
            if (response.redirected || response.status === 401 || response.status === 403) throw new Error("signIn");
            if (!response.ok) {
                const error = await response.json().catch(() => ({}));
                throw new Error(error.error ?? (response.status === 429 ? "photoBusy" : response.status === 504 ? "photoTimeout" : "photoUnavailable"));
            }
            const mime = response.headers.get("Content-Type")?.split(";")[0];
            if (!["image/jpeg", "image/webp"].includes(mime)) throw new Error("uncertain");
            const blob = await response.blob();
            if (controller.signal.aborted || original !== source) return;
            if (blob.size <= 0 || blob.size > 1572864) throw new Error("uncertain");
            discardResult();
            enhanced = new File([blob], "product-enhanced." + (mime === "image/webp" ? "webp" : "jpg"), { type: mime });
            enhancedUrl = URL.createObjectURL(enhanced);
            find("enhanced").src = enhancedUrl;
            result.hidden = false;
            apply.hidden = false;
            report(response.headers.get("X-Product-Framing") === "manual-recommended" ? "manualRecommended" : "preview");
        } catch (error) {
            if (pending !== controller || original !== source) return;
            report(controller.signal.aborted ? "cancelled" : error.name === "TimeoutError" ? "photoTimeout"
                : messages[error.message] ? error.message : "uncertain");
        } finally {
            if (pending === controller) { pending = null; busy(false); }
        }
    });
    cancel.addEventListener("click", () => pending?.abort());
    apply.addEventListener("click", () => {
        if (!enhanced || pending) return;
        attach(enhanced);
        restore.hidden = false;
        apply.hidden = true;
        report("applied");
        closeEditor();
    });
    restore.addEventListener("click", () => {
        if (!original || pending) return;
        attach(original);
        restore.hidden = false;
        apply.hidden = !enhanced;
        report("ready");
        closeEditor();
    });
    form.addEventListener("submit", event => {
        if (!pending) return;
        event.preventDefault();
        event.stopImmediatePropagation();
        report("wait");
    }, true);
    window.addEventListener("pagehide", () => {
        pending?.abort();
        dialog.close();
        document.documentElement.classList.remove("photo-editor-open");
        if (originalUrl) URL.revokeObjectURL(originalUrl);
        if (enhancedUrl) URL.revokeObjectURL(enhancedUrl);
        if (selectedUrl) URL.revokeObjectURL(selectedUrl);
    });
    window.addEventListener("pageshow", event => {
        if (event.persisted) { input.value = ""; input.dispatchEvent(new Event("change")); }
    });
})();

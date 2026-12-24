(() => {
    "use strict";

    const visual = document.getElementById("mp-visual");
    if (visual) {
        const form = visual.querySelector("form");
        const file = visual.querySelector("[data-photo-file]");
        const capture = visual.querySelector("[data-photo-capture]");
        const camera = visual.querySelector("[data-photo-camera]");
        const snap = visual.querySelector("[data-photo-snap]");
        const preview = visual.querySelector("img");
        const video = visual.querySelector("video");
        const submit = form.querySelector("[type=submit]");
        const status = visual.querySelector("[data-photo-status]");
        const label = (en, ar) => visual.dir === "rtl" ? ar : en;
        window.addEventListener("stockMindLanguageChanged", event => {
            visual.dir = event.detail.language === "ar" ? "rtl" : "ltr";
            const trigger = document.querySelector(".mp-camera");
            trigger.title = label("Search by image", "بحث بالصورة");
            trigger.setAttribute("aria-label", trigger.title);
        });
        let photo, request, previewUrl, cameraOperation = 0;
        const stopCamera = () => {
            cameraOperation++;
            video.srcObject?.getTracks().forEach(track => track.stop());
            video.srcObject = null;
            video.hidden = snap.hidden = true;
            camera.hidden = false;
        };
        function selectPhoto(image) {
            if (!image || request) return;
            stopCamera();
            if (previewUrl) URL.revokeObjectURL(previewUrl);
            photo = null;
            preview.hidden = true;
            submit.disabled = true;
            if (!["image/jpeg", "image/png", "image/webp"].includes(image.type) || image.size > 10 * 1024 * 1024) {
                status.textContent = label("Select a JPG, PNG or WebP under 10 MB.", "اختاري صورة JPG أو PNG أو WebP حتى 10 ميجابايت.");
                return;
            }
            status.textContent = "";
            photo = image;
            previewUrl = URL.createObjectURL(image);
            preview.src = previewUrl;
            preview.hidden = false;
            submit.disabled = false;
        }
        document.querySelector(".mp-camera").addEventListener("click", () => visual.showModal());
        visual.querySelector("[data-photo-close]").addEventListener("click", () => visual.close());
        visual.querySelector("[data-photo-choose]").addEventListener("click", () => file.click());
        for (const picker of [file, capture]) picker.addEventListener("change", () => {
            selectPhoto(picker.files[0]);
            picker.value = "";
        });
        camera.addEventListener("click", async () => {
            if (!navigator.mediaDevices?.getUserMedia) { capture.click(); return; }
            status.textContent = "";
            camera.disabled = true;
            const operation = ++cameraOperation;
            try {
                const stream = await navigator.mediaDevices.getUserMedia({
                    video: { facingMode: { ideal: "environment" }, width: { ideal: 1600 } }, audio: false
                });
                if (operation !== cameraOperation || !visual.open || request) { stream.getTracks().forEach(track => track.stop()); return; }
                video.srcObject = stream;
                preview.hidden = camera.hidden = submit.disabled = true;
                snap.hidden = video.hidden = false;
            } catch {
                if (operation !== cameraOperation) return;
                status.textContent = label("Camera unavailable. Allow access or upload a photo.", "تعذّر فتح الكاميرا. اسمحي باستخدامها أو ارفعي صورة.");
            } finally { camera.disabled = false; }
        });
        snap.addEventListener("click", () => {
            if (!video.videoWidth) return;
            const canvas = document.createElement("canvas");
            canvas.width = video.videoWidth;
            canvas.height = video.videoHeight;
            canvas.getContext("2d").drawImage(video, 0, 0);
            stopCamera();
            canvas.toBlob(blob => {
                if (blob && visual.open) selectPhoto(new File([blob], "camera.jpg", { type:"image/jpeg" }));
            }, "image/jpeg", .94);
        });
        window.addEventListener("pagehide", () => visual.close());
        visual.addEventListener("close", () => {
            stopCamera();
            request?.abort();
            if (previewUrl) URL.revokeObjectURL(previewUrl);
            photo = previewUrl = null;
            preview.removeAttribute("src");
            preview.hidden = submit.disabled = true;
            status.textContent = "";
        });
        form.addEventListener("submit", async event => {
            event.preventDefault();
            if (!photo || request) return;
            const data = new FormData(form);
            data.set("photo", photo);
            request = new AbortController();
            form.querySelector(".mp-visual-options").inert = true;
            form.setAttribute("aria-busy", "true");
            submit.disabled = true;
            status.textContent = label("Comparing product photos…", "جاري مقارنة صور المنتجات…");
            try {
                const response = await fetch(form.action, { method:"POST", body:data, signal:request.signal });
                if (response.status === 429) throw new Error(label("Try again in a minute.", "جرّبي مرة ثانية بعد دقيقة."));
                const result = await response.json().catch(() => null);
                if (!response.ok || !result?.photo) throw new Error(result?.message || label("Try another photo.", "جرّبي صورة ثانية."));
                const url = new URL(document.querySelector(".mp-search").action);
                url.searchParams.set("photo", result.photo);
                location.assign(url);
            } catch (error) {
                if (!request.signal.aborted) status.textContent = error.message;
            } finally {
                form.removeAttribute("aria-busy");
                form.querySelector(".mp-visual-options").inert = false;
                submit.disabled = !photo;
                request = null;
            }
        });
    }

    function categoryRail(carousel, previous, next, revealSelected = false) {
        if (!carousel || !previous || !next) return;
        const rtl = () => getComputedStyle(carousel).direction === "rtl";
        function syncCategories() {
            const offset = Math.abs(carousel.scrollLeft);
            const maximum = Math.max(0, carousel.scrollWidth - carousel.clientWidth);
            previous.disabled = offset < 2;
            next.disabled = offset >= maximum - 2;
            previous.hidden = next.hidden = maximum <= 2;
        }
        function moveCategories(direction) {
            carousel.scrollBy({ left: direction * (rtl() ? -1 : 1) * carousel.clientWidth * .85,
                behavior: matchMedia("(prefers-reduced-motion: reduce)").matches ? "instant" : "smooth" });
        }
        previous.addEventListener("click", () => moveCategories(-1));
        next.addEventListener("click", () => moveCategories(1));
        carousel.addEventListener("scroll", syncCategories, { passive: true });
        function revealCurrent() {
            if (revealSelected) {
                const active = carousel.querySelector('[aria-current="page"]');
                if (active) {
                    const view = carousel.getBoundingClientRect();
                    const item = active.getBoundingClientRect();
                    const delta = item.left < view.left ? item.left - view.left - 4
                        : item.right > view.right ? item.right - view.right + 4 : 0;
                    if (delta) carousel.scrollBy({ left: delta, behavior: "instant" });
                }
            }
            syncCategories();
        }
        new ResizeObserver(revealCurrent).observe(carousel);
        // Language changes also change the scroll direction and text widths.
        new MutationObserver(() => requestAnimationFrame(revealCurrent)).observe(document.documentElement, { attributes: true, attributeFilter: ["dir", "lang"] });
        requestAnimationFrame(revealCurrent);
    }
    categoryRail(document.querySelector("[data-category-carousel]"), document.querySelector("[data-category-prev]"), document.querySelector("[data-category-next]"));
    categoryRail(document.querySelector(".mp-departments"), document.querySelector("[data-department-prev]"), document.querySelector("[data-department-next]"), true);

    // Keep the category icon visible if a decorative thumbnail fails to load.
    document.querySelectorAll("[data-category-photo]").forEach(photo => {
        const fallback = () => photo.remove();
        photo.addEventListener("error", fallback, { once: true });
        if (photo.complete && !photo.naturalWidth) fallback();
    });

    const filters = document.getElementById("marketplace-filter");
    const panel = filters.closest("details");
    const compact = window.matchMedia("(max-width: 960px)");
    function setFilterLayout() {
        panel.open = !compact.matches;
    }
    setFilterLayout();
    compact.addEventListener("change", setFilterLayout);
    filters.addEventListener("invalid", () => { panel.open = true; }, true);

    const sort = document.querySelector("[data-market-sort]");
    sort.addEventListener("change", () => {
        // A chosen sort replaces the server's popularity ordering.
        const trends = filters.elements.namedItem("trends");
        if (trends) trends.disabled = true;
        filters.requestSubmit();
    });

    document.querySelector("[data-market-help]")?.addEventListener("click", () => {
        document.querySelector('.customer-ai-launcher[aria-expanded="false"]')?.click();
    });
})();

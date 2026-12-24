const listingForm = document.querySelector('#market-product-form');
if (listingForm) {
    const method = listingForm.elements.WholeLot;
    const minimum = listingForm.elements.Minimum;
    const quantity = listingForm.elements.Quantity;
    const upload = listingForm.elements.Photo;
    const preview = listingForm.querySelector('.market-image-preview');
    const image = preview.querySelector('img');
    const placeholder = preview.querySelector('span');
    let objectUrl;
    let skipAutoPhotoDraft = false;
    const draft = listingForm.querySelector('[data-draft-photo]');
    const draftStatus = listingForm.querySelector('[data-draft-status]');
    draft?.addEventListener('click', async () => {
        const file = upload.files[0];
        if (!file || file.size > 5 * 1024 * 1024) {
            draftStatus.textContent = 'Select a valid photo up to 5 MB first.';
            return;
        }
        const data = new FormData();
        data.append('photo', file);
        data.append('__RequestVerificationToken', listingForm.querySelector('[name="__RequestVerificationToken"]').value);
        draft.disabled = true;
        draftStatus.textContent = 'Reading your product photo…';
        try {
            const response = await fetch(draft.dataset.url, { method: 'POST', body: data });
            const result = await response.json().catch(() => ({ error: 'Could not connect to AI. Restart the site and try again.' }));
            if (!response.ok) throw new Error(result.error || 'AI drafting is unavailable.');
            const name = listingForm.elements.Name;
            const description = listingForm.elements.Description;
            if ((!name.value.trim() && !description.value.trim()) || window.confirm('Replace the current name and description with the AI suggestions?')) {
                name.value = result.name;
                description.value = result.description;
                draftStatus.textContent = 'Draft ready. Review the name and description, then enter your price and quantity.';
            } else draftStatus.textContent = 'Your current details were kept.';
        } catch (error) {
            draftStatus.textContent = error.message || 'Could not draft this photo. Try again.';
        } finally { draft.disabled = false; }
    });

    function updateMethod() {
        const whole = method.value === 'true';
        minimum.disabled = whole;
        minimum.closest('label').hidden = whole;
        quantity.min = whole ? '1' : '0';
        const lotUnits = listingForm.elements.LotUnits;
        if (lotUnits) {
            lotUnits.disabled = !whole;
            lotUnits.closest('label').hidden = !whole;
        }
        listingForm.querySelector('#market-price-label').textContent = 'Price per unit (JOD) *';
        listingForm.querySelector('#market-quantity-label').textContent = whole && !lotUnits ? 'Units in the lot *' : 'Available quantity *';
        const preview = listingForm.querySelector('#market-lot-preview');
        preview.hidden = !whole;
        const units = Number(lotUnits?.value || quantity.value) || 0;
        const price = Number(listingForm.elements.Price.value) || 0;
        listingForm.querySelector('#market-lot-calculation').textContent = `${units} × ${price.toFixed(2)} = JOD ${(units * price).toFixed(2)}`;
    }

    function updatePhoto() {
        if (objectUrl) URL.revokeObjectURL(objectUrl);
        const file = upload.files[0];
        objectUrl = file && file.size <= 5 * 1024 * 1024 && /^image\/(png|jpeg|webp|gif)$/.test(file.type)
            ? URL.createObjectURL(file) : undefined;
        const source = objectUrl || preview.dataset.currentPhoto;
        if (source) image.src = source;
        else image.removeAttribute('src');
        image.hidden = !source;
        placeholder.hidden = Boolean(source);
    }

    async function takeAiListingDraft(id) {
        if (!window.indexedDB) throw new Error('Draft storage is unavailable in this browser.');
        const database = await new Promise((resolve, reject) => {
            const request = indexedDB.open('StockMindAiListingDrafts', 1);
            request.onupgradeneeded = () => {
                if (!request.result.objectStoreNames.contains('drafts')) request.result.createObjectStore('drafts', { keyPath:'id' });
            };
            request.onsuccess = () => resolve(request.result);
            request.onerror = () => reject(request.error || new Error('Could not open AI draft storage.'));
        });
        try {
            return await new Promise((resolve, reject) => {
                const transaction = database.transaction('drafts', 'readwrite');
                const store = transaction.objectStore('drafts');
                const request = store.get(id);
                let record = null;
                request.onsuccess = () => {
                    record = request.result || null;
                    if (record) store.delete(id);
                };
                request.onerror = () => reject(request.error || new Error('Could not read AI draft.'));
                transaction.oncomplete = () => resolve(record);
                transaction.onerror = () => reject(transaction.error || new Error('Could not read AI draft.'));
                transaction.onabort = () => reject(transaction.error || new Error('Could not read AI draft.'));
            });
        } finally { database.close(); }
    }

    async function applyAiListingDraft(id) {
        try {
            const record = await takeAiListingDraft(id);
            if (!record || Date.now() - record.createdAt > 60 * 60 * 1000) {
                draftStatus.textContent = 'This AI draft has expired. Ask StockMind AI to prepare it again.';
                return;
            }
            const fields = record.fields || {};
            if (typeof fields.name === 'string') listingForm.elements.Name.value = fields.name;
            if (typeof fields.description === 'string') listingForm.elements.Description.value = fields.description;
            if (fields.categoryId && Array.from(listingForm.elements.CategoryId.options).some(option => option.value === String(fields.categoryId))) listingForm.elements.CategoryId.value = String(fields.categoryId);
            if (Number.isFinite(Number(fields.price)) && Number(fields.price) > 0) listingForm.elements.Price.value = String(fields.price);
            if (Number.isInteger(Number(fields.quantity)) && Number(fields.quantity) > 0) quantity.value = String(fields.quantity);
            if (typeof fields.wholeLot === 'boolean') method.value = String(fields.wholeLot);
            if (['New', 'Like new', 'Good', 'Refurbished'].includes(fields.condition)) listingForm.elements.Condition.value = fields.condition;
            const imageFile = record.image;
            if (imageFile instanceof File && imageFile.size <= 5 * 1024 * 1024) {
                const transfer = new DataTransfer();
                transfer.items.add(imageFile);
                upload.files = transfer.files;
                skipAutoPhotoDraft = true;
                upload.dispatchEvent(new Event('change', { bubbles:true }));
            }
            updateMethod();
            draftStatus.textContent = imageFile instanceof File
                ? 'AI draft ready. Review every field and the photo before submitting for approval.'
                : 'AI draft ready. Review every field and choose a product photo before submitting for approval.';
            const cleaned = new URL(location.href);
            cleaned.searchParams.delete('aiDraft');
            history.replaceState(history.state, '', cleaned.pathname + cleaned.search + cleaned.hash);
        } catch {
            draftStatus.textContent = 'Could not load the AI draft. Ask StockMind AI to prepare it again.';
        }
    }

    method.addEventListener('change', updateMethod);
    listingForm.elements.Price.addEventListener('input', updateMethod);
    quantity.addEventListener('input', updateMethod);
    listingForm.elements.LotUnits?.addEventListener('input', updateMethod);
    upload.addEventListener('change', updatePhoto);
    upload.addEventListener('change', () => {
        if (skipAutoPhotoDraft) { skipAutoPhotoDraft = false; return; }
        if (upload.files[0] && listingForm.elements.Id.value === '0') draft?.click();
    });
    image.addEventListener('error', () => {
        image.hidden = true;
        placeholder.hidden = false;
    });
    listingForm.addEventListener('reset', () => setTimeout(() => {
        updateMethod();
        updatePhoto();
    }, 0));
    updateMethod();
    const aiDraftId = new URLSearchParams(location.search).get('aiDraft');
    if (aiDraftId) void applyAiListingDraft(aiDraftId);
}

document.querySelectorAll('[data-confirm-archive]').forEach(form => {
    form.addEventListener('submit', event => {
        if (!window.confirm('Archive this listing? It will be removed from the marketplace.')) event.preventDefault();
    });
});

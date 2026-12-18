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
        listingForm.querySelector('#market-price-label').textContent = whole ? 'Price for the entire lot (JOD) *' : 'Price per unit (JOD) *';
        listingForm.querySelector('#market-quantity-label').textContent = whole && !lotUnits ? 'Units in the lot *' : 'Available quantity *';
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

    method.addEventListener('change', updateMethod);
    upload.addEventListener('change', updatePhoto);
    upload.addEventListener('change', () => {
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
}

document.querySelectorAll('[data-confirm-archive]').forEach(form => {
    form.addEventListener('submit', event => {
        if (!window.confirm('Archive this listing? It will be removed from the marketplace.')) event.preventDefault();
    });
});

(() => {
    const body = document.body;
    const menu = document.querySelector('.sm-menu');
    const nav = document.getElementById(menu.getAttribute('aria-controls'));
    const content = document.querySelector('main');
    const topbar = menu.closest('header');
    const compact = matchMedia('(max-width: 1000px)');
    const setOpen = open => {
        body.classList.toggle('sm-expanded', open);
        menu.setAttribute('aria-expanded', String(open));
        content.inert = open;
        topbar.inert = open;
        if (open) nav.querySelector('[aria-current="page"],a').focus();
        else menu.focus();
    };
    menu.addEventListener('click', () => setOpen(true));
    nav.querySelector('.sm-close').addEventListener('click', () => setOpen(false));
    document.addEventListener('click', e => {
        if (body.classList.contains('sm-expanded') && !nav.contains(e.target) && !menu.contains(e.target)) {
            e.preventDefault();
            setOpen(false);
        }
    }, true);
    document.addEventListener('keydown', e => {
        if (e.key === 'Tab' && body.classList.contains('sm-expanded')) {
            const stops = [...nav.querySelectorAll('a,button')].filter(el => el.offsetParent !== null);
            const first = stops[0];
            const last = stops.at(-1);
            if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
            else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
        }
        if (e.key === 'Escape' && body.classList.contains('sm-expanded')) setOpen(false);
    });
    compact.addEventListener('change', () => {
        if (body.classList.contains('sm-expanded')) setOpen(false);
    });

    document.querySelector('.sm-welcome button')?.addEventListener('click', event => {
        event.currentTarget.closest('aside').hidden = true;
        content.focus();
    });
    const current = nav.querySelector('[aria-current="page"]');
    if (current) current.scrollIntoView({ block: 'nearest' });

    for (const table of content.querySelectorAll('table')) {
        const parent = table.parentElement;
        if (!parent.matches('.ws-table-wrap,.table-wrap,.sv-table,.delivery-table,.table-scroll')) {
            const wrapper = document.createElement('div');
            wrapper.className = 'table-wrap';
            table.before(wrapper);
            wrapper.append(table);
        }
        table.parentElement.tabIndex = 0;
    }

    for (const form of content.querySelectorAll('form[method="get"]')) {
        if (!form.querySelector('input:not([type=hidden]),select') || form.querySelector('a:not([download]),button[type=reset],a[href*="reset"],.sm-reset')) continue;
        if (form.querySelector('[name=id]') && !location.pathname.split('/').at(-1).match(/^\d+$/)) continue;
        const reset = document.createElement('a');
        reset.className = 'ws-link sm-reset';
        reset.textContent = 'Reset';
        reset.href = location.pathname;
        form.append(reset);
    }

    // Preserve the current local search for downloads, including keyboard activation.
    for (const link of content.querySelectorAll('[data-pdf-search]')) {
        const search = link.dataset.pdfSearch === 'orders'
            ? content.querySelector('[data-workspace-search]')
            : content.querySelector('[data-ws-search="' + link.dataset.pdfSearch + '"]');
        const status = content.querySelector('[data-workspace-filter]');
        const update = () => {
            const url = new URL(link.href);
            if (search?.value.trim()) url.searchParams.set('q', search.value.trim());
            else url.searchParams.delete('q');
            if (status) url.searchParams.set('status', status.value);
            link.href = url.href;
        };
        search?.addEventListener('input', update);
        status?.addEventListener('change', update);
        link.addEventListener('click', update);
        update();
    }
    for (const section of content.querySelectorAll('.ws-filters:not(form),.ws-filter-line:has([data-workspace-search])')) {
        const search = section.querySelector('input[type=search]');
        const status = section.querySelector('select');
        if (!search || !status) continue;
        const clear = document.createElement('button');
        clear.type = 'button';
        clear.className = 'ws-button secondary';
        clear.textContent = 'Reset';
        clear.addEventListener('click', () => {
            status.selectedIndex = 0;
            search.value = '';
            search.dispatchEvent(new Event('input'));
            status.dispatchEvent(new Event('change'));
            search.focus();
        });
        section.append(clear);
    }
})();

(() => {
    const inputs = document.querySelectorAll('input[data-suggest]');
    if (!inputs.length) return;

    // Share one popup outside scrolling containers so it can open upwards.
    const list = document.createElement('div');
    list.id = 'suggestions';
    list.className = 'suggestions list-group shadow';
    list.setAttribute('role', 'listbox');
    list.setAttribute('aria-label', 'Suggestions');
    list.hidden = true;
    const status = document.createElement('div');
    status.className = 'visually-hidden';
    status.setAttribute('role', 'status');
    document.body.append(list, status);

    let current;
    let timer;
    let request;
    let active = -1;
    let results = [];

    function close() {
        clearTimeout(timer);
        request?.abort();
        current?.setAttribute('aria-expanded', 'false');
        current?.removeAttribute('aria-activedescendant');
        current = null;
        active = -1;
        results = [];
        list.hidden = true;
        list.replaceChildren();
        status.textContent = '';
    }

    function position() {
        if (list.hidden) return;
        const rect = current.getBoundingClientRect();
        const width = document.documentElement.clientWidth;
        const height = window.visualViewport?.height ?? window.innerHeight;
        const top = window.visualViewport?.offsetTop ?? 0;
        const above = rect.top - top;
        const below = top + height - rect.bottom;
        if (!rect.width || rect.right < 0 || rect.left > width || above < 0 || below < 0) {
            close();
            return;
        }

        const upwards = below < 260 && above > below;
        list.style.width = Math.max(300, rect.width) + 'px';
        list.style.maxHeight = Math.min(360, (upwards ? above : below) - 12) + 'px';
        list.style.left = Math.max(8, Math.min(rect.left, width - list.offsetWidth - 8)) + 'px';
        list.style.top = (upwards ? rect.top - list.offsetHeight - 4 : rect.bottom + 4) + 'px';
    }

    function highlight(element, text, term) {
        const start = text.toLowerCase().indexOf(term.toLowerCase());
        if (!term || start < 0) {
            element.textContent = text;
            return;
        }

        const match = document.createElement('mark');
        match.textContent = text.slice(start, start + term.length);
        element.append(text.slice(0, start), match, text.slice(start + term.length));
    }

    function show(items, term, emptyText = 'No matches') {
        results = items;
        for (const [index, item] of items.entries()) {
            const option = document.createElement('div');
            option.id = 'suggestion-' + index;
            option.className = 'list-group-item list-group-item-action';
            option.setAttribute('role', 'option');
            option.setAttribute('aria-selected', 'false');
            if (item.badge) {
                const badge = document.createElement('span');
                badge.className = 'badge text-bg-light border float-end ms-2';
                badge.textContent = item.badge;
                option.append(badge);
            }
            const label = document.createElement('span');
            highlight(label, item.label, term);
            option.append(label);
            if (item.detail) {
                const detail = document.createElement('small');
                detail.className = 'd-block text-body-secondary';
                highlight(detail, item.detail, term);
                option.append(detail);
            }
            option.addEventListener('click', () => choose(item));
            list.append(option);
        }
        if (!items.length) {
            const message = document.createElement('div');
            message.className = 'list-group-item text-body-secondary';
            message.setAttribute('role', 'presentation');
            message.textContent = emptyText;
            list.append(message);
        }

        list.hidden = false;
        list.scrollTop = 0;
        current.setAttribute('aria-expanded', 'true');
        status.textContent = items.length ? items.length + ' suggestions available' : emptyText;
        position();
    }

    function lookup(input) {
        close();
        const kind = input.dataset.suggest;
        const url = new URL(input.dataset.source, location.href);
        let term = input.value.trim();
        if (kind === 'domain') {
            const parts = term.match(/^[^@\s]+@([^@\s]*)$/);
            if (!parts) return;
            term = parts[1];
            url.searchParams.set('prefix', term);
        } else {
            if (term.replace(/\s/g, '').length < 2) return;
            if (kind === 'credentials') {
                for (const [key, value] of new FormData(input.form)) url.searchParams.set(key, value);
            } else {
                url.searchParams.set('term', term);
                if (kind === 'member' && input.form.elements.namedItem('role').value === 'Owner') {
                    url.searchParams.set('ownerOnly', 'true');
                }
                if (kind === 'credential-owner') {
                    url.searchParams.set('vaultId', input.form.elements.namedItem('Input.VaultId').value);
                }
            }
        }

        current = input;
        timer = setTimeout(async () => {
            request = new AbortController();
            const { signal } = request;
            try {
                const response = await fetch(url, { signal, cache: 'no-store', redirect: 'error' });
                if (!response.ok) throw new Error();
                const items = await response.json();
                if (signal.aborted) return;
                show(kind === 'domain' ? items.map(domain => ({ label: domain, value: domain })) : items, term);
            } catch {
                if (!signal.aborted) show([], term, 'Suggestions unavailable');
            }
        }, 200);
    }

    function choose(item) {
        const input = current;
        const kind = input.dataset.suggest;
        close();
        if (kind === 'credentials') {
            const url = new URL(input.form.action);
            url.search = new URLSearchParams(new FormData(input.form));
            url.searchParams.set('id', item.value);
            location.assign(url);
            return;
        }
        if (kind === 'users') {
            input.value = item.value;
            input.form.requestSubmit();
            return;
        }
        if (kind === 'domain') {
            input.value = input.value.split('@')[0] + '@' + item.value;
        } else if (kind === 'credential-owner') {
            input.value = item.value;
        } else {
            input.form.elements.namedItem(input.dataset.selection).value = item.value;
            input.dataset.memberName = item.label;
            input.dataset.memberEmail = item.detail;
            input.dataset.adminReminder = item.showAdminReminder ? 'true' : '';
            input.value = kind === 'member' ? item.detail : item.label + ' (' + item.detail + ')';
            if (kind === 'member') {
                input.form.querySelector('option[value="Owner"]').disabled = item.badge === 'Pending';
            }
            input.setCustomValidity('');
        }
        // Notify the existing form validation without treating a selection as more typing.
        input.dispatchEvent(new Event('change', { bubbles: true }));
    }

    function navigate(event) {
        if (event.isComposing) return;
        if (event.key === 'Escape' && current) {
            event.preventDefault();
            close();
        } else if (event.key === 'Enter' && active >= 0) {
            event.preventDefault();
            choose(results[active]);
        } else if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
            event.preventDefault();
            if (!current) lookup(event.target);
            if (!results.length) return;
            list.children[active]?.setAttribute('aria-selected', 'false');
            const last = results.length - 1;
            if (event.key === 'ArrowDown') active = active === last ? 0 : active + 1;
            else active = active <= 0 ? last : active - 1;
            const option = list.children[active];
            option.setAttribute('aria-selected', 'true');
            current.setAttribute('aria-activedescendant', option.id);
            option.scrollIntoView({ block: 'nearest' });
        }
    }

    for (const input of inputs) {
        const kind = input.dataset.suggest;
        const selection = input.dataset.selection && input.form.elements.namedItem(input.dataset.selection);
        input.setAttribute('role', 'combobox');
        input.setAttribute('aria-autocomplete', 'list');
        input.setAttribute('aria-expanded', 'false');
        input.setAttribute('aria-controls', list.id);
        input.addEventListener('input', event => {
            if (selection) {
                selection.value = '';
                delete input.dataset.memberName;
                delete input.dataset.memberEmail;
                delete input.dataset.adminReminder;
            }
            if (kind === 'member') input.form.querySelector('option[value="Owner"]').disabled = false;
            if (kind === 'owner') input.setCustomValidity(input.value ? 'Choose an Owner from the list.' : '');
            if (event.isComposing) close();
            else lookup(input);
        });
        input.addEventListener('keydown', navigate);
        input.addEventListener('blur', close);
        input.addEventListener('focus', () => {
            if (!selection?.value) lookup(input);
        });
        if (kind === 'credential-owner') {
            input.form.elements.namedItem('Input.VaultId').addEventListener('change', close);
        }
        if (kind === 'credentials') {
            input.form.addEventListener('change', event => {
                if (event.target !== input) close();
            });
        }
    }

    list.addEventListener('mousedown', event => event.preventDefault());
    window.addEventListener('scroll', position, true);
    window.addEventListener('resize', position);
    window.visualViewport?.addEventListener('resize', position);
    window.addEventListener('pagehide', close);
})();

for (const toast of document.querySelectorAll('.toast')) bootstrap.Toast.getOrCreateInstance(toast).show();
const today = new Date();
const yesterday = new Date(today);
yesterday.setDate(today.getDate() - 1);

for (const element of document.querySelectorAll('time[datetime$="Z"]')) {
    const date = new Date(element.dateTime);
    if (!Number.isFinite(date.getTime())) continue;

    const relativeDay = date.toDateString() === today.toDateString() ? 'Today'
        : date.toDateString() === yesterday.toDateString() ? 'Yesterday' : null;
    const day = relativeDay || date.toLocaleDateString(undefined, {month: 'short', day: 'numeric'});
    const localTime = date.toLocaleTimeString(undefined, {timeStyle: 'short'});
    element.title = date.toUTCString();

    switch (element.dataset.time) {
        case 'split': {
            element.textContent = day;
            const time = document.createElement('span');
            time.className = 'd-block text-body-secondary';
            time.textContent = localTime;
            element.append(time);
            break;
        }
        case 'day':
            element.textContent = relativeDay || date.toLocaleDateString(undefined, {dateStyle: 'medium'});
            break;
        case 'activity':
            element.textContent = day + ', ' + localTime;
            break;
        default:
            element.textContent = date.toLocaleString(undefined, {dateStyle: 'medium', timeStyle: 'short'});
    }
}

for (const button of document.querySelectorAll('[data-show-on-change]')) {
    const select = button.form.querySelector('select');
    // Keep the Save button's space so changing a role never moves the dropdown.
    const update = () => button.classList.toggle('invisible', select.selectedOptions[0].defaultSelected);
    select.addEventListener('change', update);
    update();
}

const logout = document.querySelector('#endSession');
if (logout) {
    const warning = document.querySelector('#idleWarning');
    const counter = document.querySelector('#remaining');
    const idle = 15 * 60 * 1000;
    let deadline = Date.now() + idle;
    let pending = false;
    const channel = 'BroadcastChannel' in window ? new BroadcastChannel('vault-session') : null;
    function extend(until) {
        deadline = until;
        warning.close();
    }
    if (channel) {
        channel.onmessage = event => event.data === 'end' ? location.replace('/Auth/Login') : extend(event.data);
        channel.postMessage(deadline);
        logout.addEventListener('submit', () => channel.postMessage('end'));
    }
    async function ping(handler) {
        return fetch(logout.action + '?handler=' + handler, {method: 'POST', body: new FormData(logout)});
    }
    async function renew() {
        if (pending || Date.now() >= deadline) return;
        pending = true;
        try {
            const response = await ping('KeepAlive');
            if (response.status !== 204) return location.replace('/Auth/Login?idle=true');
            extend(Date.now() + idle);
            channel?.postMessage(deadline);
        } finally { pending = false; }
    }
    document.querySelector('#stay').addEventListener('click', renew);
    document.querySelector('#closeWarning').addEventListener('click', renew);
    warning.addEventListener('cancel', event => event.preventDefault());
    for (const name of ['keydown', 'pointerdown', 'scroll', 'input']) {
        document.addEventListener(name, event => {
            if (event.isTrusted && !warning.open && deadline - Date.now() < idle - 30000) renew();
        }, {passive:true});
    }
    const timer = setInterval(async () => {
        const left = Math.ceil((deadline - Date.now()) / 1000);
        // Send the final sign-out while the server can still audit this session.
        if (left <= 1) {
            clearInterval(timer);
            document.body.hidden = true;
            try { await ping('Idle'); } finally { location.replace('/Auth/Login?idle=true'); }
        } else if (left <= 60) {
            counter.textContent = Math.floor(left / 60) + ':' + String(left % 60).padStart(2, '0');
            if (!warning.open) warning.showModal();
        }
    }, 500);
    window.addEventListener('pageshow', event => { if (event.persisted) location.reload(); });
}

// Only the latest copy attempt can display feedback or write a delayed response.
let activeCopy;
function clearCopyFeedback() {
    if (!activeCopy) return;
    const { button, status, timer } = activeCopy;
    activeCopy = null;
    clearTimeout(timer);
    const tooltip = bootstrap.Tooltip.getInstance(button);
    tooltip.hide();
    tooltip.setContent({ '.tooltip-inner': button.getAttribute('aria-label') || 'Copied!' });
    const icon = button.querySelector('use');
    if (icon) {
        icon.setAttribute('href', '/icons.svg#copy');
        icon.classList.remove('text-success');
    }
    status.textContent = '';
}

function beginCopy(button, onFailure) {
    clearCopyFeedback();
    const status = button.closest('.card, dialog').querySelector('[data-copy-status]');
    status.textContent = '';
    const attempt = { button, status };
    activeCopy = attempt;

    function fail(message) {
        if (attempt !== activeCopy) return;
        clearCopyFeedback();
        onFailure?.();
        status.textContent = message;
    }

    async function write(value) {
        if (attempt !== activeCopy) return;
        try {
            await navigator.clipboard.writeText(value);
        } catch {
            fail('Clipboard unavailable. Check your browser permissions.');
            return;
        }
        if (attempt !== activeCopy) return;

        const icon = button.querySelector('use');
        if (icon) {
            icon.setAttribute('href', '/icons.svg#check');
            icon.classList.add('text-success');
        }

        const announcement = document.createElement('span');
        announcement.className = 'visually-hidden';
        announcement.textContent = 'Copied to clipboard.';
        status.replaceChildren(announcement);

        const tooltip = bootstrap.Tooltip.getInstance(button);
        tooltip.hide();
        tooltip.setContent({ '.tooltip-inner': 'Copied!' });
        tooltip.show();
        attempt.timer = setTimeout(clearCopyFeedback, 1500);
    }

    return { write, fail };
}

for (const button of document.querySelectorAll('[data-copy-field], #secret-actions [data-operation], #generator-copy, #generator-refresh')) {
    const label = button.getAttribute('aria-label');
    bootstrap.Tooltip.getOrCreateInstance(button, {
        title: label || 'Copied!',
        container: button.closest('dialog') || false,
        trigger: label ? 'hover focus' : 'manual',
        animation: false,
        fallbackPlacements: ['bottom'],
        customClass: 'pe-none'
    });
    if (button.hasAttribute('data-copy-field')) {
        button.addEventListener('click', () => {
            const value = button.closest('dd').querySelector('[data-copy-value]').textContent;
            beginCopy(button).write(value);
        });
    }
}

if (document.querySelector('[data-copy-status]')) {
    document.addEventListener('copy', clearCopyFeedback);
    window.addEventListener('blur', clearCopyFeedback);
    window.addEventListener('pagehide', clearCopyFeedback);
    document.addEventListener('visibilitychange', () => {
        if (document.hidden) clearCopyFeedback();
    });
    document.addEventListener('keydown', event => {
        if (event.key !== 'Escape') return;
        clearCopyFeedback();
        for (const button of document.querySelectorAll('[data-copy-field], #credential-details [aria-describedby]')) {
            bootstrap.Tooltip.getInstance(button)?.hide();
        }
    });
}

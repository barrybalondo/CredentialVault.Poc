(() => {
    const confirmation = document.querySelector('#confirmAction');
    let approved;

    function confirmAction(form, button, options) {
        confirmation.returnValue = '';
        confirmation.querySelector('#confirmTitle').textContent = options.confirmTitle || 'Confirm action';
        confirmation.querySelector('#confirmMessage strong').textContent = options.confirmSubject || '';
        const message = confirmation.querySelector('#confirmMessage span');
        message.textContent = options.confirm;
        if (options.confirmTeam) {
            const team = document.createElement('strong');
            team.textContent = options.confirmTeam;
            message.append(' ', team, '.');
        }
        const hint = confirmation.querySelector('#confirmHint');
        hint.hidden = !options.confirmHint;
        hint.textContent = options.confirmHint || '';
        const action = confirmation.querySelector('[value=ok]');
        action.textContent = options.confirmLabel || 'Confirm';
        action.classList.toggle('btn-primary', options.confirmStyle === 'primary');
        action.classList.toggle('btn-danger', options.confirmStyle !== 'primary');
        confirmation.onclose = () => {
            if (confirmation.returnValue !== 'ok') return;
            approved = form;
            form.requestSubmit(button);
            approved = null;
        };
        confirmation.showModal();
    }

    function focusError(target) {
        if (!target) return;
        const focus = () => {
            target.focus({ preventScroll: true });
            target.scrollIntoView({ block: 'center', inline: 'nearest' });
        };
        const modal = target.closest('.modal:not(.show)');
        const collapsed = target.closest('.collapse:not(.show)');
        if (modal) {
            modal.addEventListener('shown.bs.modal', focus, { once: true });
            bootstrap.Modal.getOrCreateInstance(modal).show();
        } else if (collapsed) {
            const previous = document.activeElement;
            collapsed.addEventListener('shown.bs.collapse', () => {
                // The user may already be correcting a different field during the transition.
                if (document.activeElement === previous && !target.closest('[hidden]')) focus();
            }, { once: true });
            bootstrap.Collapse.getOrCreateInstance(collapsed, { toggle: false }).show();
        } else {
            focus();
        }
    }

    function feedbackMessage(field) {
        if (!field.willValidate || field.closest('[hidden]')) return '';
        const validity = field.validity;
        if (validity.customError) return field.validationMessage;
        if (validity.badInput && field.type === 'date') return 'Enter a complete, valid date.';
        if (validity.valueMissing || (field.required && !field.value.trim())) {
            if (field.dataset.requiredMessage) return field.dataset.requiredMessage;
            const label = field.labels[0]?.textContent.replace('*', '').trim() || field.getAttribute('aria-label');
            return label ? label + ' is required.' : 'Complete this field.';
        }
        if (validity.typeMismatch && field.type === 'email') return 'Enter a valid email address.';
        if (validity.patternMismatch && field.dataset.requiredMessage) return field.dataset.requiredMessage;
        return field.validationMessage;
    }

    let nextId = 0;
    function showFeedback(field, message) {
        let feedback = field.dataset.feedback && document.getElementById(field.dataset.feedback);
        const group = field.closest('.input-group');
        group?.classList.toggle('has-validation', !!message);
        if (!message && !feedback) return;

        if (!feedback) {
            feedback = document.createElement('div');
            feedback.className = 'invalid-feedback';
            feedback.id = 'feedback-' + ++nextId;
            field.dataset.feedback = feedback.id;
            const description = field.getAttribute('aria-describedby') || '';
            field.setAttribute('aria-describedby', (description + ' ' + feedback.id).trim());
            field.after(feedback);
        }

        field.classList.toggle('is-invalid', !!message);
        if (message) {
            field.setAttribute('aria-invalid', 'true');
            if (feedback.textContent !== message) feedback.textContent = message;
            // Bootstrap expects feedback after all of the group's buttons.
            if (group && group.lastElementChild !== feedback) group.append(feedback);
        } else {
            const ids = field.getAttribute('aria-describedby').split(' ').filter(id => id !== feedback.id);
            if (ids.length) field.setAttribute('aria-describedby', ids.join(' '));
            else field.removeAttribute('aria-describedby');
            field.removeAttribute('aria-invalid');
            field.classList.remove('input-validation-error');
            delete field.dataset.feedback;
            feedback.remove();
        }
    }

    function prepare(field) {
        const label = field.labels[0];
        if (field.required && label && !label.querySelector('.text-danger')) {
            const marker = document.createElement('span');
            marker.className = 'text-danger';
            marker.setAttribute('aria-hidden', 'true');
            marker.textContent = ' *';
            label.append(marker);
        }
        const feedback = field.dataset.feedback && document.getElementById(field.dataset.feedback);
        if (feedback) showFeedback(field, feedback.textContent);

        const correct = () => {
            if (field.dataset.feedback) showFeedback(field, feedbackMessage(field));
        };
        field.addEventListener('input', correct);
        field.addEventListener('change', correct);
        field.addEventListener('focusout', event => {
            if (field.dataset.feedback) return;
            if (event.relatedTarget?.type === 'submit' && event.relatedTarget.matches(':active')) return;
            if (field.value || field.validity.badInput) showFeedback(field, feedbackMessage(field));
        });
    }

    function pending(form, button, actions, event) {
        const enabled = actions.filter(action => !action.disabled);
        const content = [...button.childNodes];
        const label = button.getAttribute('aria-label');
        const size = button.getBoundingClientRect();
        const spinner = document.createElement('span');
        spinner.className = 'spinner-border spinner-border-sm flex-shrink-0';
        spinner.setAttribute('aria-hidden', 'true');
        const text = document.createElement('span');
        text.textContent = button.dataset.pending;

        form.setAttribute('aria-busy', 'true');
        button.setAttribute('aria-label', button.dataset.pending);
        button.style.width = size.width + 'px';
        button.style.height = size.height + 'px';
        button.classList.add('submitting');
        button.replaceChildren(spinner, text);
        if (button.scrollWidth > button.clientWidth) text.hidden = true;

        // A dropped navigation may leave the page open without firing navigateerror.
        // Offer a way back without automatically resending a potentially completed action.
        let help;
        const timer = setTimeout(() => {
            help = document.querySelector('#pending-help').content.firstElementChild.cloneNode(true);
            help.querySelector('button').addEventListener('click', restore);
            (button.closest('.input-group') || button).after(help);
        }, 30000);

        const listeners = new AbortController();
        function restore() {
            clearTimeout(timer);
            help?.remove();
            listeners.abort();
            form.removeAttribute('aria-busy');
            for (const action of enabled) action.disabled = false;
            button.classList.remove('submitting');
            button.style.width = button.style.height = '';
            if (label) button.setAttribute('aria-label', label);
            else button.removeAttribute('aria-label');
            button.replaceChildren(...content);
        }

        // Disable only after the browser has captured the clicked button's name and value.
        const options = { once: true, signal: listeners.signal };
        form.addEventListener('formdata', () => {
            for (const action of enabled) action.disabled = true;
        }, options);
        window.addEventListener('pageshow', restore, options);
        window.navigation?.addEventListener('navigateerror', restore, options);
        setTimeout(() => {
            if (event.defaultPrevented) restore();
        });
    }

    for (const form of document.forms) {
        const actions = [...form.elements].filter(element => element.matches('button[data-pending]'));
        if (!actions.length) continue;
        const fields = [...form.elements].filter(element => element.matches('.form-control, .form-select'));
        fields.forEach(prepare);
        form.noValidate = true;
        form.addEventListener('change', event => {
            if (event.target.type !== 'radio') return;
            for (const field of fields) {
                if (field.dataset.feedback) showFeedback(field, feedbackMessage(field));
            }
        });
        form.addEventListener('submit', event => {
            if (event.defaultPrevented) return;
            if (form.hasAttribute('aria-busy')) {
                event.preventDefault();
                return;
            }

            for (const field of fields) showFeedback(field, feedbackMessage(field));
            const invalid = fields.find(field => field.dataset.feedback);
            if (invalid) {
                event.preventDefault();
                focusError(invalid);
                return;
            }

            const button = event.submitter || actions[0];
            const options = button.dataset.confirm ? button.dataset : form.dataset;
            if (options.confirm && approved !== form) {
                event.preventDefault();
                confirmAction(form, button, options);
                return;
            }
            pending(form, button, actions, event);
        });
    }

    focusError(document.querySelector('.is-invalid') || document.querySelector('.alert-danger[tabindex]'));
})();

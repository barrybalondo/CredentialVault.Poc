for (const form of document.querySelectorAll('[data-owner-team]')) {
    // Set the shared dialog text before forms.js validates and opens it.
    form.addEventListener('submit', () => {
        const options = form.dataset;
        const role = form.elements.namedItem('role')?.value ?? 'Owner';
        const currentRole = form.elements.namedItem('currentRole')?.value;
        if (role === currentRole || (role !== 'Owner' && currentRole !== 'Owner')) {
            delete options.confirm;
            return;
        }

        const input = form.querySelector('[data-suggest]');
        const name = options.member || input?.dataset.memberName || input?.value.trim();
        const email = options.memberEmail || input?.dataset.memberEmail;
        const userId = form.elements.namedItem(input?.dataset.selection || 'userId').value;
        const self = userId.toLowerCase() === form.closest('[data-current-user]').dataset.currentUser;
        const address = email && !self ? '(' + email + ') ' : '';
        const admin = options.adminReminder === 'true' || input?.dataset.adminReminder === 'true';

        options.confirmTeam = options.ownerTeam;
        options.confirmSubject = self ? 'You' : name;
        if (role === 'Owner') {
            options.confirmTitle = 'Make ' + (self ? 'yourself' : name) + ' an Owner?';
            options.confirmLabel = 'Make Owner';
            options.confirm = address + 'will gain ownership of';
            options.confirmHint = 'Existing Owners will keep their roles.';
        } else {
            options.confirmTitle = 'Change ' + (self ? 'your ' : '') + 'role to ' + role + '?';
            options.confirmLabel = 'Change to ' + role;
            options.confirm = address + 'will no longer be an Owner of';
            options.confirmHint = self ? 'You’ll lose permission to manage this team’s members.' : '';
        }

        if (admin) {
            const reminder = self
                ? 'Your Admin access stays the same.'
                : 'This change only affects their role in this team. Their Admin access stays the same.';
            options.confirmHint = [options.confirmHint, reminder].filter(Boolean).join(' ');
        }
    }, true);
}

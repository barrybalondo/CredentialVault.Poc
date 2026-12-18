for (const form of document.querySelectorAll('[data-owner-team]')) {
    // Set the shared dialog text before forms.js validates and opens it.
    form.addEventListener('submit', () => {
        const options = form.dataset;
        const role = form.elements.namedItem('role').value;
        const currentRole = form.elements.namedItem('currentRole')?.value;
        const input = form.querySelector('[data-suggest]');
        const name = options.member || input?.dataset.memberName || input?.value.trim();
        const email = options.memberEmail || input?.dataset.memberEmail;
        const userId = form.elements.namedItem('userId').value;
        const viewer = form.closest('[data-current-user]').dataset;
        // Exact name or email entry is supported without selecting a suggestion.
        const self = userId ? userId.toLowerCase() === viewer.currentUser
            : !!name && [viewer.currentName, viewer.currentEmail].some(value => value?.toLowerCase() === name.toLowerCase());
        const selfAdmin = self && viewer.currentAdmin === 'true';

        if (role === currentRole || (!selfAdmin && role !== 'Owner' && currentRole !== 'Owner')) {
            delete options.confirm;
            return;
        }

        const address = email && !self ? '(' + email + ') ' : '';
        const admin = options.adminReminder === 'true' || input?.dataset.adminReminder === 'true';
        options.confirmTeam = options.ownerTeam;
        options.confirmSubject = self ? 'You' : name;
        if (role === 'Owner') {
            options.confirmTitle = 'Make ' + (self ? 'yourself' : name) + ' an Owner?';
            options.confirmLabel = 'Make Owner';
            options.confirm = address + 'will gain ownership of';
            options.confirmHint = 'Existing Owners will keep their roles.';
        } else if (currentRole === 'Owner') {
            options.confirmTitle = 'Change ' + (self ? 'your ' : '') + 'role to ' + role + '?';
            options.confirmLabel = 'Change to ' + role;
            options.confirm = address + 'will no longer be an Owner of';
            options.confirmHint = self && !selfAdmin ? 'You’ll lose permission to manage this team’s members.' : '';
        } else {
            options.confirmTitle = currentRole ? 'Change your role to ' + role + '?' : 'Join as ' + role + '?';
            options.confirmLabel = currentRole ? 'Change to ' + role : 'Join team';
            options.confirm = role === 'Editor' ? 'will be able to edit credentials in' : 'will have read-only access to credentials in';
            options.confirmHint = '';
        }

        if (selfAdmin || admin) {
            const reminder = self
                ? 'Your Admin access stays the same.'
                : 'This change only affects their role in this team. Their Admin access stays the same.';
            options.confirmHint = [options.confirmHint, reminder].filter(Boolean).join(' ');
        }
    }, true);
}

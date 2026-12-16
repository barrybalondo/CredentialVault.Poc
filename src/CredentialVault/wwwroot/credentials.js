(() => {
    const editor = document.querySelector("#credential-form");
    if (editor) {
        const secret = editor.querySelector("#secret");
        const toggle = editor.querySelector("#toggle-secret");
        const generator = setupPasswordGenerator(password => {
            showInput(false);
            secret.value = password;
            secret.dispatchEvent(new Event("input", { bubbles: true }));
            secret.focus();
        });
        const url = editor.querySelector("#Input_Url");
        const warning = editor.querySelector("#http-warning");
        const editing = !!editor.elements["Id"].value;
        const initialUrl = url.defaultValue;
        let urlEdited = false;

        function completeUrl(value) {
            const candidate = /^https?:\/\//i.test(value) ? value : "https://" + value;
            const authority = candidate.slice(candidate.indexOf("://") + 3).split(/[/?#]/, 1)[0];
            if (!authority || authority.includes("@") || authority.endsWith(":") || /[\s\x00-\x1f\x7f\\]/.test(candidate)) {
                return null;
            }

            try {
                const parsed = new URL(candidate);
                const host = parsed.hostname;
                if (!host.startsWith("[") && !host.replace(/\.$/, "").split(".").every(label => /^[a-z0-9][a-z0-9_-]{0,62}$/i.test(label))) {
                    return null;
                }
                return candidate;
            } catch {
                return null;
            }
        }

        function validateUrl(complete) {
            // A browser can restore a different value without the user editing this field.
            const unchanged = editing && !urlEdited;
            if (unchanged && url.value !== initialUrl) url.value = initialUrl;

            const value = url.disabled ? "" : url.value.trim();
            const completed = value ? completeUrl(value) : "";
            const invalid = completed === null;
            if (complete && !unchanged && !url.disabled && !invalid) {
                url.value = completed;
            }

            let message = "";
            if (invalid) {
                message = "Enter a host or an HTTP or HTTPS URL without embedded credentials.";
            } else if (url.maxLength > 0 && completed.length > url.maxLength) {
                message = "Use " + url.maxLength + " characters or fewer, including the scheme.";
            }
            url.setCustomValidity(message);
            if (warning) warning.hidden = invalid || !/^http:\/\//i.test(completed);
        }

        url.addEventListener("input", () => {
            urlEdited = true;
            validateUrl(false);
        });
        window.addEventListener("pageshow", () => validateUrl(false));
        url.addEventListener("blur", () => validateUrl(true));
        editor.addEventListener("submit", () => validateUrl(true));

        function fieldLabel(input, text, required) {
            const label = input.labels[0];
            input.required = required;
            label.querySelector("span").textContent = text;
            label.querySelector(".text-danger").hidden = !required;
        }

        function updateType() {
            const type = editor.elements["Input.Type"].value;
            const description = editor.querySelector("#type-description");
            if (description) {
                description.textContent = {
                    Website: "A site or web app you sign in to.",
                    Database: "A database server and its sign-in details.",
                    ApiKey: "A token for accessing an API.",
                    Account: "A user or service account.",
                    OAuthClient: "An application's tenant ID, client ID and client secret."
                }[type] || "";
            }

            for (const field of editor.querySelectorAll("[data-types]")) {
                field.hidden = !field.dataset.types.split(" ").includes(type);
                field.querySelector("input").disabled = field.hidden;
            }

            const username = editor.querySelector("#Input_Username");
            username.placeholder = type === "Website" ? "Email or username" : "";
            fieldLabel(url, type === "Website" ? "URL" : "Endpoint (optional)", type === "Website");
            fieldLabel(editor.querySelector("#Input_Host"), type === "Database" ? "Server" : "Host (optional)", type === "Database");
            fieldLabel(username, type === "OAuthClient" ? "Client ID" : "Username", type === "OAuthClient");

            const label = { ApiKey: "Token", OAuthClient: "Client secret" }[type] || "Password";
            editor.querySelector("#secret-name").textContent = label;
            toggle.setAttribute("aria-label", "Show " + label.toLowerCase());
            generator.setAvailable(label === "Password");
            validateUrl(false);
        }

        function showInput(visible) {
            secret.type = visible ? "text" : "password";
            toggle.setAttribute("aria-pressed", String(visible));
            toggle.classList.toggle("active", visible);
        }

        for (const choice of editor.querySelectorAll('input[type="radio"]')) {
            choice.addEventListener("change", () => {
                secret.value = "";
                showInput(false);
                updateType();
            });
        }
        updateType();
        editor.querySelector("#replace-secret")?.addEventListener("click", () => {
            editor.querySelector("#stored-secret").hidden = true;
            editor.querySelector("#new-secret").hidden = false;
            editor.elements.replace.disabled = false;
            secret.disabled = false;
            const label = editor.querySelector("#secret-label");
            label.htmlFor = secret.id;
            label.querySelector(".text-danger").hidden = false;
            secret.focus();
        });
        toggle.addEventListener("click", () => showInput(secret.type === "password"));
        window.addEventListener("pagehide", () => secret.value = "");
    }

    const picker = document.querySelector(".expiry-picker");
    const date = picker?.querySelector("input");
    if (date?.type === "date" && date.showPicker) {
        const button = picker.querySelector("button");
        picker.classList.add("input-group");
        button.hidden = false;
        button.addEventListener("click", () => {
            date.focus();
            try {
                date.showPicker();
            } catch {
                // If the browser blocks the picker, leave the native date control available.
                button.hidden = true;
                picker.classList.remove("input-group");
            }
        });
    }

    document.querySelectorAll("[data-credential]").forEach(row => {
        row.addEventListener("click", event => {
            if (!event.target.closest("a") && !window.getSelection().toString()) {
                row.querySelector("a").click();
            }
        });
    });

    const form = document.querySelector("#secret-actions");
    if (!form) {
        return;
    }

    const status = document.querySelector("#secret-status");
    const display = document.querySelector("#secret-display");
    const reveal = form.querySelector('[data-operation="reveal"]');
    const revealLabel = reveal.getAttribute("aria-label");
    const buttons = form.querySelectorAll("[data-operation]");
    let visible = false;
    let hideTimer;
    let pending;

    const badge = document.querySelector('#credential-details [data-bs-toggle="tooltip"]');
    if (badge) {
        bootstrap.Tooltip.getOrCreateInstance(badge);
        badge.addEventListener("click", () => badge.focus());
    }

    function setSecret(value) {
        visible = value !== null;
        display.textContent = visible ? value : "••••••••••••";
        const label = visible ? reveal.dataset.hideLabel : revealLabel;
        reveal.setAttribute("aria-label", label);
        reveal.querySelector("use").setAttribute("href", visible ? "/icons.svg#eye-off" : "/icons.svg#eye");
        bootstrap.Tooltip.getInstance(reveal).setContent({ ".tooltip-inner": label });
    }

    function hide() {
        pending?.abort();
        clearTimeout(hideTimer);
        setSecret(null);
    }

    window.addEventListener("pagehide", hide);
    document.addEventListener("visibilitychange", () => {
        if (document.hidden) {
            hide();
        }
    });

    for (const button of buttons) {
        button.addEventListener("click", async () => {
            if (pending) return;
            if (button === reveal) {
                clearCopyFeedback();
                status.textContent = "";
                if (visible) {
                    hide();
                    return;
                }
            }

            const copy = button === reveal ? null : beginCopy(button, hide);
            buttons.forEach(other => other.setAttribute("aria-disabled", "true"));
            pending = new AbortController();
            try {
                const data = new FormData(form);
                data.set("operation", button.dataset.operation);
                const response = await fetch(form.action, {
                    method: "POST",
                    body: data,
                    cache: "no-store",
                    redirect: "error",
                    signal: pending.signal
                });
                if (!response.ok) {
                    throw new Error();
                }

                const { value } = await response.json();
                if (pending.signal.aborted || document.hidden) {
                    return;
                }

                if (button === reveal) {
                    setSecret(value);
                    hideTimer = setTimeout(hide, 30000);
                } else {
                    await copy.write(value);
                }
            } catch {
                if (pending.signal.aborted) return;
                if (copy) {
                    copy.fail("Couldn’t copy. Check your access and try again.");
                } else {
                    hide();
                    status.textContent = "Couldn’t reveal the secret. Check your access and try again.";
                }
            } finally {
                pending = null;
                buttons.forEach(other => other.removeAttribute("aria-disabled"));
            }
        });
    }
})();

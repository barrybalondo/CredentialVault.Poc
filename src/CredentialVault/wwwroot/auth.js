(() => {
    const toggle = document.querySelector("[data-password-toggle]");
    const password = document.getElementById("newPassword");
    const confirm = document.getElementById("confirmPassword");
    const fields = password ? [password, confirm] : [document.getElementById("password")];
    toggle.addEventListener("click", () => {
        const show = fields[0].type === "password";
        fields.forEach(input => input.type = show ? "text" : "password");
        toggle.classList.toggle("active", show);
        toggle.setAttribute("aria-label", (show ? "Hide" : "Show") + (password ? " passwords" : " password"));
    });

    const forgetForm = document.getElementById("forgetEmail");
    if (forgetForm) {
        const remember = document.getElementById("rememberEmail");
        const error = document.getElementById("forgetEmailError");
        let pending = false;
        remember.addEventListener("change", async function forgetEmail() {
            if (remember.checked || pending) return;

            error.hidden = true;
            pending = true;
            try {
                const response = await fetch(forgetForm.action, {
                    method: "POST",
                    body: new FormData(forgetForm),
                    keepalive: true
                });
                if (response.status !== 204) throw new Error();
                remember.removeEventListener("change", forgetEmail);
            } catch {
                remember.checked = true;
                error.hidden = false;
            } finally {
                pending = false;
            }
        });
    }

    if (!password) return;
    const rules = [...document.querySelectorAll("#rules li")];
    const validate = event => {
        const value = password.value;
        const results = [
            value.length >= password.minLength,
            /[A-Z]/.test(value) && /[a-z]/.test(value),
            /[0-9]/.test(value),
            /[^A-Za-z0-9]/.test(value),
            !!value && value === confirm.value
        ];
        rules.forEach((rule, index) => {
            rule.classList.toggle("text-success", results[index]);
            rule.classList.toggle("text-body-secondary", !results[index]);
            rule.querySelector("use").setAttribute("href", results[index] ? "/icons.svg#check" : "/icons.svg#circle");
            rule.querySelector(".visually-hidden").textContent = results[index] ? "(met)" : "(not yet)";
        });
        password.setCustomValidity(value && !results.slice(0, -1).every(Boolean) ? "Meet all the password requirements below." : "");
        confirm.setCustomValidity(confirm.value && value !== confirm.value ? "Both passwords must match." : "");

        if (event?.target === password && confirm.value) {
            confirm.dispatchEvent(new Event("change", { bubbles: true }));
        }
    };
    password.form.addEventListener("input", validate, true);
    password.form.addEventListener("submit", validate, true);
    window.addEventListener("pageshow", validate);
    validate();
})();

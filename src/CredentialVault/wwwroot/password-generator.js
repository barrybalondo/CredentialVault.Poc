// Draw uniformly from the allowed alphabet, including when its size doesn't divide 256.
// Retrying the whole password keeps required characters out of predictable positions.
function randomPassword(length, groups) {
    const alphabet = groups.join("");
    const limit = 256 - 256 % alphabet.length;
    const bytes = new Uint8Array(128);
    let index = bytes.length;

    function character() {
        let byte;
        do {
            if (index === bytes.length) {
                crypto.getRandomValues(bytes);
                index = 0;
            }
            byte = bytes[index++];
        } while (byte >= limit);
        return alphabet[byte % alphabet.length];
    }

    let result;
    do {
        result = Array.from({ length }, character);
    } while (!groups.every(group => result.some(value => group.includes(value))));
    return result.join("");
}

// Count strings containing every required group. At each step subtract the
// strings that omit that group, keeping the other requirements in place.
function generatedPasswordStrength(length, groups) {
    function count(index, alphabetSize) {
        if (index === groups.length) return BigInt(alphabetSize) ** BigInt(length);
        return count(index + 1, alphabetSize + groups[index].length) - count(index + 1, alphabetSize);
    }

    const possibilities = count(0, 0);
    if (possibilities < 2n ** 60n) return "Weak";
    if (possibilities < 2n ** 80n) return "Moderate";
    return "Strong";
}

function setupPasswordGenerator(fillPassword) {
    const button = document.querySelector("#generate-password");
    const dialog = document.querySelector("#password-generator");
    const form = dialog.querySelector("form");
    const status = document.querySelector("#generator-status");
    const preview = form.querySelector("#generator-preview");
    const strength = form.querySelector("#generator-strength");
    const refresh = form.querySelector("#generator-refresh");
    const copy = form.querySelector("#generator-copy");
    const accept = form.querySelector('[type="submit"]');
    const slider = form.querySelector("#generator-slider");
    const length = form.querySelector("#generator-length");
    const switches = [...form.querySelectorAll(".generator-switches input")];
    const upper = form.querySelector("#generator-uppercase");
    const lower = form.querySelector("#generator-lowercase");
    const numbers = form.querySelector("#generator-numbers");
    const symbols = form.querySelector("#generator-symbols");
    const allowed = form.querySelector("#generator-allowed");
    const exclude = form.querySelector("#generator-exclude");
    const error = form.querySelector("#generator-error");
    const copyStatus = form.querySelector("[data-copy-status]");

    function clearFeedback() {
        clearCopyFeedback();
        copyStatus.textContent = "";
    }

    function clearPreview() {
        preview.value = "";
        strength.hidden = true;
        refresh.disabled = copy.disabled = accept.disabled = true;
    }

    function invalid(field, message) {
        clearPreview();
        field.setAttribute("aria-invalid", "true");
        error.textContent = message;
        error.hidden = false;
    }

    function generate() {
        clearFeedback();
        error.hidden = true;
        form.querySelector('[aria-invalid]')?.removeAttribute("aria-invalid");
        allowed.disabled = !symbols.checked;
        const selected = switches.filter(input => input.checked);
        for (const input of switches) input.disabled = input.checked && selected.length === 1;

        if (!length.validity.valid) {
            return invalid(length, "Enter a whole number from 8 to 64.");
        }
        slider.value = length.value;
        const progress = (slider.valueAsNumber - slider.min) / (slider.max - slider.min);
        slider.style.setProperty("--progress", progress * 100 + "%");

        const groups = [];
        if (upper.checked) groups.push("ABCDEFGHIJKLMNOPQRSTUVWXYZ");
        if (lower.checked) groups.push("abcdefghijklmnopqrstuvwxyz");
        if (numbers.checked) groups.push("0123456789");
        if (symbols.checked) {
            if (!allowed.value || /[a-zA-Z0-9]|[^\x21-\x7E]/.test(allowed.value)) {
                return invalid(allowed, "Use punctuation only, such as !@#$%.");
            }
            const unique = [...new Set(allowed.value)].join("");
            if (!groups.length && unique.length === 1) {
                return invalid(allowed, "Choose at least two different symbols or enable another character type.");
            }
            groups.push(unique);
        }
        if (!groups.length) return invalid(upper, "Choose at least one character type.");

        const alphabet = exclude.checked ? groups.map(group => group.replace(/[0O1lI]/g, "")) : groups;
        preview.value = randomPassword(length.valueAsNumber, alphabet);
        preview.scrollLeft = 0;
        const rating = generatedPasswordStrength(length.valueAsNumber, alphabet);
        const level = rating.toLowerCase();
        if (strength.dataset.level !== level) {
            strength.dataset.level = level;
            strength.querySelector("use").setAttribute("href", "/icons.svg#shield-" + level);
            strength.querySelector("span").textContent = rating + " password";
        }
        strength.hidden = false;
        refresh.disabled = copy.disabled = accept.disabled = false;
    }

    button.addEventListener("click", () => {
        status.textContent = "";
        generate();
        dialog.showModal();
        form.querySelector(".modal-body").scrollTop = 0;
    });
    dialog.querySelector(".btn-close").addEventListener("click", () => dialog.close());
    dialog.addEventListener("close", () => {
        // A queued close event can arrive after the next preview has opened.
        if (dialog.open) return;
        clearFeedback();
        clearPreview();
        bootstrap.Tooltip.getInstance(copy).hide();
        bootstrap.Tooltip.getInstance(refresh).hide();
    });
    window.addEventListener("pagehide", () => {
        if (dialog.open) dialog.close();
    });

    form.addEventListener("input", event => {
        if (event.target === slider) length.value = slider.value;
        generate();
    });
    form.querySelector("#generator-reset").addEventListener("click", () => {
        form.reset();
        generate();
    });
    refresh.addEventListener("click", generate);
    copy.addEventListener("click", () => beginCopy(copy).write(preview.value));
    form.addEventListener("submit", event => {
        event.preventDefault();
        if (!dialog.open || accept.disabled) return;
        const password = preview.value;
        dialog.close();
        fillPassword(password);
        status.textContent = "Password generated.";
    });

    return {
        setAvailable(available) {
            button.hidden = !available || typeof dialog.showModal !== "function";
            if (!available && dialog.open) dialog.close();
            status.textContent = "";
        }
    };
}

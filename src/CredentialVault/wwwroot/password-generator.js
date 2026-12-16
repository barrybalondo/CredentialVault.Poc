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

function setupPasswordGenerator(fillPassword) {
    const button = document.querySelector("#generate-password");
    const panel = document.querySelector("#password-generator");
    const content = panel.querySelector(".generator-content");
    const status = document.querySelector("#generator-status");
    const slider = panel.querySelector("#generator-slider");
    const length = panel.querySelector("#generator-length");
    const symbols = panel.querySelector("#generator-symbols");
    const allowed = panel.querySelector("#generator-allowed");
    const error = panel.querySelector("#generator-error");
    const viewport = window.visualViewport;
    const supported = typeof panel.showPopover === "function";
    panel.hidden = !supported;

    function updateTrack() {
        const progress = (slider.valueAsNumber - slider.min) / (slider.max - slider.min);
        slider.style.setProperty("--progress", progress * 100 + "%");
    }

    function position() {
        if (!supported || !panel.matches(":popover-open")) return;
        const rect = button.getBoundingClientRect();
        const top = viewport?.offsetTop ?? 0;
        const bottom = top + (viewport?.height ?? window.innerHeight);
        const above = rect.top - top;
        const below = bottom - rect.bottom;
        if (rect.bottom < top || rect.top > bottom) {
            panel.hidePopover();
            return;
        }
        const upwards = below < content.scrollHeight + 24 && above > below;
        const space = (upwards ? above : below) - 24;
        const left = Math.max(16, Math.min(rect.right + 16, document.documentElement.clientWidth - 16) - panel.offsetWidth);

        content.style.maxHeight = Math.max(120, space) + "px";
        panel.style.left = left + "px";
        panel.style.top = (upwards ? rect.top - panel.offsetHeight - 11 : rect.bottom + 11) + "px";
        panel.classList.toggle("above", upwards);
        panel.style.setProperty("--tip", (rect.left + rect.width / 2 - left) + "px");
    }

    function clearError() {
        error.hidden = true;
        panel.querySelector('[aria-invalid]')?.removeAttribute("aria-invalid");
    }

    function invalid(field, message) {
        field.setAttribute("aria-invalid", "true");
        error.textContent = message;
        error.hidden = false;
        position();
        field.focus();
    }

    panel.addEventListener("beforetoggle", event => {
        if (event.newState === "open") {
            status.textContent = "";
            updateTrack();
            requestAnimationFrame(position);
        }
    });
    panel.addEventListener("toggle", () => {
        if (panel.matches(":popover-open")) {
            content.scrollTop = 0;
            position();
        }
    });
    window.addEventListener("resize", position);
    window.addEventListener("scroll", position);
    viewport?.addEventListener("resize", position);
    viewport?.addEventListener("scroll", position);

    panel.addEventListener("input", event => {
        if (event.target === slider) length.value = slider.value;
        if (event.target === length && length.validity.valid) slider.value = length.value;
        updateTrack();
        allowed.disabled = !symbols.checked;
        clearError();
        position();
    });
    panel.addEventListener("reset", () => {
        allowed.disabled = false;
        clearError();
        requestAnimationFrame(() => {
            updateTrack();
            position();
        });
    });

    panel.addEventListener("submit", event => {
        event.preventDefault();
        if (!panel.matches(":popover-open") || button.hidden) return;
        clearError();
        if (!length.validity.valid) {
            return invalid(length, "Enter a whole number from 8 to 64.");
        }

        const upper = panel.querySelector("#generator-uppercase");
        const groups = [];
        if (upper.checked) groups.push("ABCDEFGHIJKLMNOPQRSTUVWXYZ");
        if (panel.querySelector("#generator-lowercase").checked) groups.push("abcdefghijklmnopqrstuvwxyz");
        if (panel.querySelector("#generator-numbers").checked) groups.push("0123456789");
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

        const exclude = panel.querySelector("#generator-exclude").checked;
        const alphabet = exclude ? groups.map(group => group.replace(/[0O1lI]/g, "")) : groups;
        const password = randomPassword(length.valueAsNumber, alphabet);
        panel.hidePopover();
        fillPassword(password);
        status.textContent = "Password generated.";
    });

    return {
        setAvailable(available) {
            button.hidden = !available || !supported;
            if (!available && supported) panel.hidePopover();
            status.textContent = "";
        }
    };
}

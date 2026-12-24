/* Inline validation for MVC forms and preview pages. */
(() => {
    "use strict";
    if (window.stockMindValidationReady) return;
    window.stockMindValidationReady = true;

    const controls = "input, select, textarea";
    const ignoredTypes = new Set(["button", "submit", "reset", "hidden", "image"]);
    const records = new WeakMap();
    let nextId = 0;
    let firstNativeInvalid;

    function eligible(control) {
        return control.matches?.(controls) && control.willValidate
            && !ignoredTypes.has(control.type)
            && !(control.type === "file" ? control.parentElement?.closest("[hidden]") : control.closest("[hidden]"));
    }

    function group(control) {
        if (control.type !== "radio" || !control.name || !control.form) return [control];
        return [...control.form.elements].filter(item =>
            item.type === "radio" && item.name === control.name && !item.disabled);
    }

    function messageFor(control) {
        const value = control.value.trim();
        const validity = control.validity;
        const data = control.dataset;
        if (validity.badInput) return "Enter a valid value.";
        if (validity.valueMissing || (control.required && !value)) {
            if (control.type === "checkbox") return "Please confirm this checkbox to continue.";
            if (control.type === "radio" || control.matches("select")) return "Choose an option to continue.";
            return "This field is required.";
        }
        if (validity.customError) return control.validationMessage;
        if (!value && control.type !== "radio") return "";
        if (validity.typeMismatch) {
            if (control.type === "email") return "Enter a valid email address.";
            if (control.type === "url") return "Enter a valid URL starting with http:// or https://.";
            return "Enter a valid value.";
        }
        if (control.type === "tel" || data.valPhone) {
            const digits = value.replace(/\D/g, "");
            if (digits.length < 7 || digits.length > 15 || /[^+\d().\s-]/.test(value))
                return "Enter a valid phone number.";
        }
        const minimumLength = control.minLength >= 0 ? control.minLength : Number(data.valLengthMin ?? data.valMinlengthMin ?? 0);
        const maximumLength = control.maxLength >= 0 ? control.maxLength : Number(data.valLengthMax ?? data.valMaxlengthMax ?? Infinity);
        if (validity.tooShort || (value && value.length < minimumLength))
            return `Enter at least ${minimumLength} characters.`;
        if (validity.tooLong || value.length > maximumLength)
            return `Use no more than ${maximumLength} characters.`;
        if (validity.rangeUnderflow) return `Enter a value of at least ${control.min}.`;
        if (validity.rangeOverflow) return `Enter a value no greater than ${control.max}.`;
        if (validity.stepMismatch) return "Enter a valid amount for this field.";
        if (validity.patternMismatch) return control.title || "Enter a value in the requested format.";
        if (data.valRange && control.type === "number" && value) {
            const number = control.valueAsNumber;
            if (Number.isFinite(number)) {
                if (data.valRangeMin !== undefined && number < Number(data.valRangeMin))
                    return `Enter a value of at least ${data.valRangeMin}.`;
                if (data.valRangeMax !== undefined && number > Number(data.valRangeMax))
                    return `Enter a value no greater than ${data.valRangeMax}.`;
            }
        }
        const matchingField = data.validationMatch && control.form?.querySelector(data.validationMatch);
        if (matchingField && control.value !== matchingField.value) return "Passwords do not match.";
        const comparison = data.valEqualtoOther;
        if (comparison && control.form) {
            const prefix = control.name.includes(".") ? control.name.slice(0, control.name.lastIndexOf(".") + 1) : "";
            const other = control.form.elements.namedItem(comparison.startsWith("*.") ? prefix + comparison.slice(2) : comparison);
            if (other && control.value !== other.value) return "Passwords do not match.";
        }
        if (control.hasAttribute("data-map-coordinates") && value) {
            const parts = value.split(",").map(part => part.trim());
            const decimal = /^[+-]?(?:\d+(?:\.\d*)?|\.\d+)$/;
            if (parts.length !== 2 || parts.some(part => !decimal.test(part))
                || Math.abs(Number(parts[0])) > 90 || Math.abs(Number(parts[1])) > 180)
                return "Enter the latitude and longitude separated by a comma. Use a dot for decimals.";
        }
        if (control.type === "file" && control.files?.length && control.dataset.maxFileBytes) {
            const bytes = Number(control.dataset.maxFileBytes);
            if ([...control.files].some(file => file.size > bytes))
                return `Choose a file up to ${(bytes / 1048576).toLocaleString("en-US")} MB.`;
        }
        if (control.type === "file" && control.files?.length && control.accept) {
            const accepted = control.accept.toLowerCase().split(",").map(type => type.trim()).filter(Boolean);
            if ([...control.files].some(file => file.type && !accepted.some(type =>
                type.startsWith(".") ? file.name.toLowerCase().endsWith(type)
                    : type.endsWith("/*") ? file.type.toLowerCase().startsWith(type.slice(0, -1))
                    : file.type.toLowerCase() === type)))
                return "Choose a valid file type.";
        }
        return "";
    }

    function anchorFor(control) {
        if (control.type === "hidden" && control.name) {
            const selector = `[data-validation-anchor="${CSS.escape(control.name)}"]`;
            return control.form?.querySelector(selector) || document.querySelector(selector);
        }
        if (control.type === "file" && !control.getClientRects().length && control.labels?.length)
            return control.labels[0];
        if (control.type === "radio") return control.closest("label") || control;
        return control;
    }

    function placeMessage(control, error) {
        const anchor = anchorFor(control);
        if (!anchor) return false;
        const last = group(control).at(-1);
        const wrapper = anchor.closest("label,.field,.form-field,.sm-field,.field-wrap");
        if (control.type === "radio") {
            (last.closest("label") || last).after(error);
        } else if (control.type === "checkbox") {
            (wrapper || anchor).after(error);
        } else if (control.type === "file" && anchor !== control && !anchor.contains(control)) {
            control.after(error);
        } else if (wrapper) {
            wrapper.append(error);
        } else {
            anchor.after(error);
        }
        return true;
    }

    function setError(control, message) {
        const members = group(control);
        const first = members[0] || control;
        const anchor = anchorFor(first);
        if (!anchor) return;
        let error = records.get(first);
        if (!message && !error && !first.classList.contains("site-invalid")) return;
        if (!error && message) {
            const existing = first.name && first.form
                ? [...first.form.querySelectorAll("[data-valmsg-for]")].find(item => item.dataset.valmsgFor === first.name)
                : null;
            error = existing || document.createElement("span");
            error.classList.add("site-field-error");
            if (!error.id) error.id = `site-validation-error-${++nextId}`;
            error.setAttribute("role", "alert");
            if (!existing && !placeMessage(first, error)) return;
            records.set(first, error);
        }
        if (error) {
            error.textContent = message;
            error.hidden = !message;
            error.classList.toggle("field-validation-error", Boolean(message));
            error.classList.toggle("field-validation-valid", !message);
        }
        for (const member of members) {
            member.classList.toggle("site-invalid", Boolean(message));
            if (!message) member.classList.remove("input-validation-error");
            if (message) member.setAttribute("aria-invalid", "true");
            else member.removeAttribute("aria-invalid");
            const descriptions = (member.getAttribute("aria-describedby") || "").split(/\s+/).filter(id => id && id !== error?.id);
            if (message && error) descriptions.push(error.id);
            if (descriptions.length) member.setAttribute("aria-describedby", [...new Set(descriptions)].join(" "));
            else member.removeAttribute("aria-describedby");
        }
        anchor.classList.toggle("site-invalid", Boolean(message));
        if (control.type === "file") anchor.closest("label")?.classList.toggle("site-invalid-group", Boolean(message));
    }

    function validate(control, clearServerError = false) {
        if (!eligible(control)) return true;
        if (clearServerError) {
            for (const member of group(control)) delete member.dataset.serverValidation;
        }
        const message = messageFor(control);
        // Keep server feedback until the field is edited, but allow a new
        // submission when a server-only condition may have changed.
        const serverMessage = group(control).find(member => member.dataset.serverValidation)?.dataset.serverValidation;
        setError(control, message || serverMessage || "");
        return !message;
    }

    function expandDetails(anchor) {
        for (let details = anchor.closest("details"); details; details = details.parentElement?.closest("details"))
            details.open = true;
    }

    function reveal(control) {
        let anchor = anchorFor(control);
        if (!anchor) return;
        expandDetails(anchor);
        if (!anchor.getClientRects().length) anchor = anchor.closest("label") || anchor;
        anchor.scrollIntoView({ block: "center", behavior: "auto" });
        if (control.getClientRects().length && control.type !== "hidden") control.focus({ preventScroll: true });
    }

    document.addEventListener("invalid", event => {
        const control = event.target;
        if (!eligible(control)) return;
        event.preventDefault();
        setError(control, messageFor(control) || "Enter a valid value.");
        if (!firstNativeInvalid) {
            firstNativeInvalid = control;
            setTimeout(() => {
                if (firstNativeInvalid?.isConnected) reveal(firstNativeInvalid);
                firstNativeInvalid = null;
            }, 0);
        }
    }, true);

    document.addEventListener("blur", event => {
        const control = event.target;
        if (eligible(control) && (control.required || control.value || records.has(control))) validate(control);
    }, true);

    function onEdit(event) {
        const control = event.target;
        if (!eligible(control)) return;
        if (control.dataset.serverValidation || control.getAttribute("aria-invalid") === "true" || records.has(group(control)[0]))
            validate(control, true);
        if (control.form) {
            for (const other of control.form.querySelectorAll("[data-val-equalto-other],[data-validation-match]")) {
                if (other !== control && other.value && other.getAttribute("aria-invalid") === "true") validate(other, true);
            }
        }
    }
    document.addEventListener("input", onEdit);
    document.addEventListener("change", onEdit);
    document.addEventListener("click", event => {
        const anchor = event.target.closest?.("[data-validation-anchor]");
        if (!anchor) return;
        const control = [...document.querySelectorAll("input[type=hidden][data-server-validation]")].find(
            input => input.name === anchor.dataset.validationAnchor);
        if (control) {
            delete control.dataset.serverValidation;
            setError(control, "");
        }
    });

    document.addEventListener("submit", event => {
        const form = event.target;
        if (!(form instanceof HTMLFormElement) || event.submitter?.formNoValidate) return;
        const fields = [...form.elements].filter(eligible);
        const invalid = fields.filter((control, index) =>
            (control.type !== "radio" || fields.indexOf(group(control)[0]) === index) && !validate(control));
        if (invalid.length) {
            event.preventDefault();
            event.stopImmediatePropagation();
            reveal(invalid[0]);
        }
    }, true);

    document.addEventListener("reset", event => {
        const form = event.target;
        setTimeout(() => {
            for (const control of form.elements) {
                if (!control.matches?.(controls)) continue;
                delete control.dataset.serverValidation;
                if (records.has(group(control)[0])) setError(control, "");
            }
        }, 0);
    });

    function initialize() {
        const serverFields = [...document.querySelectorAll("[data-server-validation]")];
        let first = null;
        for (const control of serverFields) {
            const anchor = anchorFor(control);
            if (!anchor) continue;
            expandDetails(anchor);
            setError(control, control.dataset.serverValidation);
            if (!first) first = control;
        }
        if (first) requestAnimationFrame(() => reveal(first));
    }
    if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", initialize, { once: true });
    else initialize();
})();

// Moves focus into the rename field and selects its text, which Blazor's own FocusAsync can't do.
export function focusAndSelect(element) {
    element?.focus();
    element?.select();
}

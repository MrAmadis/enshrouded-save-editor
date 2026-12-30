// Keeps the keyboard in an open dialog: it takes the focus (its [data-autofocus] element, else itself), Tab goes round
// inside it, and Esc presses its Close button. Closing gives the focus back to what had it, or to the selected slot when
// that is gone (adding an item replaces the "+" that opened the dialog).
const FOCUSABLE = "a[href], button:not(:disabled), input:not(:disabled), select:not(:disabled), textarea:not(:disabled), [tabindex]:not([tabindex='-1'])";
let release = null;

export function open(el) {
    close();
    const before = document.activeElement;
    const key = e => {
        if (e.key === "Escape") {
            // In a search box with text, Esc clears the text first (the browser does it).
            if (e.target.type === "search" && e.target.value) return;
            e.preventDefault();
            el.querySelector(".btn.close")?.click();
        } else if (e.key === "Tab") {
            const items = [...el.querySelectorAll(FOCUSABLE)].filter(x => x.getClientRects().length > 0);
            if (items.length === 0) { e.preventDefault(); return; }
            const first = items[0], last = items[items.length - 1], at = document.activeElement;
            const outside = !el.contains(at);
            if (e.shiftKey ? outside || at === first || at === el : outside || at === last) {
                e.preventDefault();
                (e.shiftKey ? last : first).focus();
            }
        }
    };
    document.addEventListener("keydown", key, true);
    (el.querySelector("[data-autofocus]") ?? el).focus({ preventScroll: true });
    release = () => {
        document.removeEventListener("keydown", key, true);
        // After Blazor has drawn the page without the dialog.
        setTimeout(() => {
            const back = before?.isConnected && before !== document.body ? before : document.querySelector(".slot.sel");
            back?.focus({ preventScroll: true });
        });
    };
}

export function close() {
    release?.();
    release = null;
}

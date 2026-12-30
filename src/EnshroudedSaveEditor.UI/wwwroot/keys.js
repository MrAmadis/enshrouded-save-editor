// The editor's shortcuts: Ctrl+Z undoes the last edit, Ctrl+S saves. Typing that isn't applied yet, and any search box,
// keep the browser's own Ctrl+Z. Ctrl+S applies the field being typed in first (a blur does that), as clicking Save would.
let off = null;

export function attach(editor) {
    detach();
    let typing = null;
    const input = e => { typing = e.target; };
    const applied = () => { typing = null; };
    const key = e => {
        if (!e.ctrlKey || e.altKey || e.shiftKey || e.metaKey) return;
        const k = e.key.toLowerCase(), field = document.activeElement;
        if (k !== "z" && k !== "s") return;
        if (k === "z" && (typing === field || field?.type === "search")) return;
        e.preventDefault();
        if (document.querySelector("[aria-modal='true']")) return;
        if (k === "z") { editor.invokeMethodAsync("UndoKey"); return; }
        if (e.repeat) return;
        if (typing === field && field) { field.blur(); field.focus(); }
        editor.invokeMethodAsync("SaveKey");
    };
    const all = [["input", input], ["change", applied], ["focusout", applied], ["keydown", key]];
    all.forEach(([type, fn]) => document.addEventListener(type, fn));
    off = () => all.forEach(([type, fn]) => document.removeEventListener(type, fn));
}

export function detach() {
    off?.();
    off = null;
}

// Scales a screen to the window with CSS zoom, keeping its proportions (owner, 2026-10-26: "resize everything to fit
// the window size"). "fill": the element grows or shrinks to its parent's width and the window's height below its top,
// less the bottom bar.
// "dialog": it takes up to 96 % by 92 % of the window. "window": it grows with the window against the default one
// (MainForm's 1440 by 900) and never shrinks, for a screen too small to fill the window with (owner: "not fit the whole
// screen"). Blazor calls update after each render; a window resize does too.
const tracked = new Map();
// A [data-scrolls] part (the Selected panel) has no say in a "fill" element's scale, so selecting another item never
// resizes the screen (owner, 2026-12-30). It gets the window's height, and scrolls when that isn't enough.
// "fill" stops here on a Full HD screen, so the slots don't get huge (owner, 2026-12-30); a larger window raises it.
const FILL_MAX = 1.15, FILL_W = 1920, FILL_H = 1000;
const MIN_ZOOM = 0.5, MAX_ZOOM = 4, BASE_W = 1440, BASE_H = 900;

function room(el, mode) {
    if (mode === "dialog") return { w: innerWidth * 0.96, h: innerHeight * 0.92 };
    const parent = el.parentElement, cs = getComputedStyle(parent);
    const bar = document.querySelector(".pending-bar")?.offsetHeight ?? 0;     // the bottom bar sticks over the page
    return {
        w: parent.clientWidth - parseFloat(cs.paddingLeft) - parseFloat(cs.paddingRight),
        h: innerHeight - el.getBoundingClientRect().top - parseFloat(cs.paddingBottom) - bar - 2,     // 2: rounding
    };
}

export function update(el) {
    const mode = tracked.get(el);
    if (!mode) return;
    if (mode === "window") {
        el.style.zoom = Math.min(MAX_ZOOM, Math.max(1, Math.min(innerWidth / BASE_W, innerHeight / BASE_H))).toFixed(3);
        return;
    }
    el.style.zoom = "1";                                   // measure the natural size
    const part = mode === "fill" ? el.querySelector("[data-scrolls]") : null, fields = part?.querySelector(".fields");
    const scrolled = fields?.scrollTop ?? 0;
    if (part) part.style.maxHeight = "0";
    const r = room(el, mode);
    const size = el.getBoundingClientRect();
    if (size.width <= 0 || size.height <= 0) return;
    const most = mode === "fill" ? FILL_MAX * Math.max(1, Math.min(innerWidth / FILL_W, innerHeight / FILL_H)) : MAX_ZOOM;
    const z = Math.min(MAX_ZOOM, most, Math.max(MIN_ZOOM, Math.min(r.w / size.width, r.h / size.height)));
    el.style.zoom = z.toFixed(3);
    // Text doesn't scale in exact proportion, so it can end up a few pixels too tall, which would add a scrollbar.
    const over = el.getBoundingClientRect().height / r.h;
    const fitted = over > 1 && z > MIN_ZOOM ? Math.floor(z / over * 1000) / 1000 : Number(z.toFixed(3));
    el.style.zoom = fitted.toFixed(3);
    if (part) part.style.maxHeight = Math.floor(r.h / fitted) + "px";
    if (fields) fields.scrollTop = scrolled;
}

const updateAll = () => tracked.forEach((_, el) => update(el));

export function attach(el, mode) {
    tracked.set(el, mode);
    el.classList.add("fitted");
    if (tracked.size === 1) addEventListener("resize", updateAll);
    update(el);
}

export function detach(el) {
    if (!tracked.delete(el)) return;
    el.style.zoom = "";
    el.classList.remove("fitted");
    if (tracked.size === 0) removeEventListener("resize", updateAll);
}

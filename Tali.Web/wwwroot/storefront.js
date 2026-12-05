let activeDialog = null;
let returnTarget = null;
let dotnet = null;
let previousOverflow = "";
let storyObserver = null;
let storyEntrance = null;
let motionPreference = null;
let showcaseCleanup = null;
let showcaseElement = null;

export function initializeShowcase(reference) {
    const element = document.querySelector("[data-hero-swipe]");
    if (element === showcaseElement) return;
    disposeShowcase();
    if (!element) return;
    showcaseElement = element;
    let start = null;
    const down = event => {
        if (!event.isPrimary || event.button !== 0) return;
        start = { x: event.clientX, y: event.clientY, id: event.pointerId };
        element.setPointerCapture(event.pointerId);
    };
    const up = event => {
        if (!start || event.pointerId !== start.id) return;
        const dx = event.clientX - start.x, dy = event.clientY - start.y;
        start = null;
        if (element.hasPointerCapture(event.pointerId)) element.releasePointerCapture(event.pointerId);
        if (Math.abs(dx) >= 48 && Math.abs(dx) > Math.abs(dy) * 1.25) {
            reference.invokeMethodAsync("MoveFeatured", dx < 0 ? 1 : -1);
        }
    };
    const cancel = () => { start = null; };
    const preventDrag = event => event.preventDefault();
    element.addEventListener("pointerdown", down);
    element.addEventListener("pointerup", up);
    element.addEventListener("pointercancel", cancel);
    element.addEventListener("lostpointercapture", cancel);
    element.addEventListener("dragstart", preventDrag);
    showcaseCleanup = () => {
        element.removeEventListener("pointerdown", down);
        element.removeEventListener("pointerup", up);
        element.removeEventListener("pointercancel", cancel);
        element.removeEventListener("lostpointercapture", cancel);
        element.removeEventListener("dragstart", preventDrag);
    };
}

export function disposeShowcase() {
    showcaseCleanup?.();
    showcaseCleanup = null;
    showcaseElement = null;
}

// Content is visible without JS. Only the first encounter gets an entrance.
export function initializeStory() {
    disposeStory();
    const story = document.querySelector(".thread-art");
    if (!story || !("IntersectionObserver" in window)) return;
    motionPreference = window.matchMedia("(prefers-reduced-motion: reduce)");
    motionPreference.addEventListener("change", cancelStoryEntrance);
    storyObserver = new IntersectionObserver(entries => {
        if (!entries.some(entry => entry.isIntersecting)) return;
        storyObserver.disconnect();
        const reduced = motionPreference.matches;
        storyEntrance = story.animate([
            { opacity: 0.35, transform: reduced ? "none" : "translateY(12px)" },
            { opacity: 1, transform: "none" }
        ], { duration: reduced ? 120 : 450, easing: getComputedStyle(document.documentElement).getPropertyValue("--ease").trim() });
    }, { threshold: 0.25 });
    storyObserver.observe(story);
}

function cancelStoryEntrance() { storyEntrance?.cancel(); }

export function disposeStory() {
    storyObserver?.disconnect();
    cancelStoryEntrance();
    motionPreference?.removeEventListener("change", cancelStoryEntrance);
    storyObserver = null;
    storyEntrance = null;
    motionPreference = null;
}

export function openDialog(id, reference) {
    const next = document.getElementById(id);
    if (!next) return;
    if (!activeDialog) {
        returnTarget = document.activeElement;
        previousOverflow = document.body.style.overflow;
        document.body.style.overflow = "hidden";
        document.addEventListener("keydown", onKeydown);
    }
    activeDialog = next;
    dotnet = reference;
    document.getElementById("store-content")?.setAttribute("inert", "");
    next.querySelector("[data-dialog-close]")?.focus();
}

function onKeydown(event) {
    if (!activeDialog) return;
    if (event.key === "Escape") {
        event.preventDefault();
        dotnet.invokeMethodAsync("CloseOverlay");
    }
    if (event.key !== "Tab") return;
    const elements = [...activeDialog.querySelectorAll('button:not([disabled]), a[href], input, select, textarea, [tabindex="0"]')]
        .filter(el => el.getClientRects().length);
    if (!elements.length) { event.preventDefault(); activeDialog.focus(); return; }
    const first = elements[0], last = elements[elements.length - 1];
    if (event.shiftKey && (document.activeElement === first || !activeDialog.contains(document.activeElement))) {
        event.preventDefault(); last.focus();
    } else if (!event.shiftKey && (document.activeElement === last || !activeDialog.contains(document.activeElement))) {
        event.preventDefault(); first.focus();
    }
}

export function closeDialog() {
    if (!activeDialog) return;
    document.removeEventListener("keydown", onKeydown);
    document.getElementById("store-content")?.removeAttribute("inert");
    document.body.style.overflow = previousOverflow;
    activeDialog = null;
    dotnet = null;
    if (returnTarget?.isConnected) returnTarget.focus();
    returnTarget = null;
}

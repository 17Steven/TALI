let activeDialog = null;
let returnTarget = null;
let dotnet = null;
let previousOverflow = "";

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

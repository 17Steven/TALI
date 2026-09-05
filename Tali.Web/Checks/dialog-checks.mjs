import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
const source = await readFile(new URL("../wwwroot/storefront.js", import.meta.url), "utf8");
let passed = 0;
const check = (condition, label) => { assert.ok(condition, label); console.log("PASS: " + label); passed++; };
let keydown;
let escaped = false;
const trigger = { isConnected: true, focus() { document.activeElement = this; } };
const first = { focus() { document.activeElement = this; }, getClientRects: () => [1] };
const last = { focus() { document.activeElement = this; }, getClientRects: () => [1] };
let inert = false;
const content = { setAttribute() { inert = true; }, removeAttribute() { inert = false; } };
const dialog = { querySelector: () => first, querySelectorAll: () => [first, last], contains: el => el === first || el === last };
globalThis.document = {
    body: { style: { overflow: "auto" } }, activeElement: trigger,
    getElementById: id => id === "store-dialog" ? dialog : content,
    addEventListener: (_, fn) => { keydown = fn; },
    removeEventListener: () => { keydown = null; }
};
const module = await import("data:text/javascript;base64," + Buffer.from(source).toString("base64"));
module.openDialog("store-dialog", { invokeMethodAsync(name) { escaped = name === "CloseOverlay"; return Promise.resolve(); } });
check(document.activeElement === first, "Dialog receives initial focus");
check(inert && document.body.style.overflow === "hidden", "Background inert and scroll locked");
let prevented = false;
document.activeElement = last;
keydown({ key: "Tab", shiftKey: false, preventDefault() { prevented = true; } });
check(prevented && document.activeElement === first, "Tab cycles from last to first");
keydown({ key: "Tab", shiftKey: true, preventDefault() {} });
check(document.activeElement === last, "Shift+Tab cycles from first to last");
keydown({ key: "Escape", preventDefault() {} });
check(escaped, "Escape dispatches close to Blazor");
module.openDialog("store-dialog", { invokeMethodAsync() {} });
check(document.activeElement === first, "Checkout transition refocuses dialog close");
module.closeDialog();
check(document.activeElement === trigger, "Close restores opener focus");
check(!inert && document.body.style.overflow === "auto" && keydown === null, "Close restores background and removes handler");
console.log(passed + " dialog checks passed.");

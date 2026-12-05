# TALI motion regression checklist

## Implemented boundary
- Stable page root, header, bottom navigation and floating action anchor. Only the scrollable body is refreshed.
- Existing transparent TALI + bag image replaces the square blue header JPEG; original owner JPEG files remain byte-identical.
- 130–170 ms fades with 6–8 dp travel, without spring/scale bounce. Android disabled animations skip these animations.
- One guarded interaction per main-page workflow. One dialog per host and one accepted close result; backdrop and card appear together after layout.
- Closing forms requests keyboard dismissal and observes actual IME visibility (bounded to 600 ms), then exits before publishing the result.
- Tabs reset scroll to the top; same-page data refresh preserves it. Opening/closing quick actions or dialogs never remounts the scroll container.

## Automated checks
Run `powershell -ExecutionPolicy Bypass -File qa/motion-audit/verify-motion-source.ps1` from the repository.
This is a structural/source and artwork-integrity regression check, not proof of frame timing, Android keyboard behavior or accessibility.

## Runtime matrix (pending emulator/device verification)
1. Navigate all five tabs, then More → Clients / Settings. Verify logo, header, nav and plus anchor do not jump or touch the status bar; body transitions are short and gentle.
2. Scroll a long list, open and close plus repeatedly. Verify scroll is unchanged and actions appear/disappear without moving the plus anchor.
3. Open each available form through quick actions and list buttons. Cancel with X, Cancel and Android Back; no stale overlay or untouchable page remains.
4. Focus a client text field and show the keyboard; close by X and Cancel. The underlying page must not be exposed behind a lingering keyboard. Back may first hide the IME, then dismiss the form.
5. Tap submit rapidly, tap other actions while a form closes, and rapidly alternate tabs/plus/More. Expect at most one dialog, one save, no application exit and no stale navigation result.
6. Exercise required/invalid-number validation and one successful disposable-data save. Success closes onto already-refreshed data. Never reset a real device's data for QA.
7. Set Android animator scale to 0; repeat tabs, plus, form and alert. They should settle directly with no hidden/inert controls. Restore the previous system setting.
8. Check small-screen/large-font layouts, long lists and at least one physical device. Low-powered device frame smoothness and IME timing remain device-dependent.

## Rollback scope
Pre-edit copies of `MainPage.cs`, `LoginPage.cs`, `TaliFormDialog.cs` and `TaliAlertDialog.cs` are under `.tools/motion-before/`. Revert only the motion/compact-header work against those copies (not against Git HEAD), and remove new `TaliMotion.cs`, `TaliOverlaySession.cs` and this check harness if rolling back. Existing branding/auth/data changes and all image resources must stay intact. No commits were created.

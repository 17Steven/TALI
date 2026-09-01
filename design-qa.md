# Design QA — TALI Android MAUI

## Evidence

- Source visual truth:
  - `C:\Users\DEVELO~1\AppData\Local\Temp\codex-clipboard-724db29a-6d6d-4337-aca7-5d579b71199f.png` — expanded floating action menu and bottom navigation reference.
  - `C:\Users\DEVELO~1\AppData\Local\Temp\codex-clipboard-472d24ac-acec-47cf-96af-fe70de461369.png` — selected bottom tab, product card and floating add button reference.
- Implementation screenshots:
  - `E:\Jhonny\TALI\qa\implementation-insumos.png`
  - `E:\Jhonny\TALI\qa\implementation-quick-menu.png`
- Combined comparison evidence:
  - `E:\Jhonny\TALI\qa\comparison-insumos.png`
  - `E:\Jhonny\TALI\qa\comparison-quick-menu.png`
  - `E:\Jhonny\TALI\qa\modal-design\comparison-movement.png`
- Modal reference:
  - `C:\Users\Developer_PC\Videos\Captures\TALI - Mochilas a Crochet & Ge _ Google AI Studio y 11 páginas más - Perfil 1_ Microsoft​ Edge 2026-09-01 14-55-56.mp4`
  - `E:\Jhonny\TALI\qa\video-reference\frame-35.png` — movement form.
  - `E:\Jhonny\TALI\qa\video-reference\frame-150.png` — order form.
- Modal implementation screenshots:
  - `E:\Jhonny\TALI\qa\modal-design\movement-modal-final-debug.png`
  - `E:\Jhonny\TALI\qa\modal-design\release-movement-modal.png`
  - `E:\Jhonny\TALI\qa\modal-design\client-modal-final-debug.png`
  - `E:\Jhonny\TALI\qa\modal-design\product-modal-final-debug.png`
  - `E:\Jhonny\TALI\qa\modal-design\order-modal-qa.png`
  - `E:\Jhonny\TALI\qa\modal-design\quote-modal-qa.png`
- Device viewport: Pixel 7 emulator, Android API 36, 1080 × 2400 physical px at 420 dpi; approximately 411 × 914 density-independent px.
- Source dimensions: 347 × 198 px and 354 × 337 px. Implementation dimensions: 1080 × 2400 px.
- Density normalization: implementation regions were cropped from the 1080 px device capture and downsampled to the corresponding source width and height before comparison.
- State: Insumos selected; floating menu closed and expanded.

## Full-view comparison

- The implementation preserves the reference's five-option fixed bottom navigation, icon-over-label hierarchy, selected tab outline, count badge, right-aligned floating add button and vertically expanded quick-action menu.
- The aqua-blue palette is an intentional replacement requested by the user; it replaces the earthy palette without changing the interaction model.
- The full Android screen adds an app header, scrollable content and system chrome because TALI is a complete native app while the sources are partial screen crops.

## Focused region comparison

- Bottom navigation: matched five equal destinations, compact icon/label layout and prominent selected state. TALI uses Font Awesome Free icons instead of approximated glyphs.
- Floating menu: matched pill labels on the left, circular icon buttons on the right, vertical stacking and a dark close action.
- Product card: matched suggested price, gain, action controls and floating add affordance; content was adapted to TALI's real data model.

## Required fidelity surfaces

- Fonts and typography: native sans-serif hierarchy is consistent and readable; bold headers, compact labels and monetary emphasis match the reference's role hierarchy.
- Spacing and layout rhythm: rounded cards, compact bottom navigation, vertical action spacing and card padding are consistent across the tested viewport.
- Colors and visual tokens: aqua primary, teal emphasis, pale aqua surfaces, dark blue-green text and muted gray form a coherent requested palette with sufficient contrast.
- Image quality and asset fidelity: no raster placeholders are used; all UI icons come from the bundled Font Awesome Free icon font and remain sharp at device density.
- Copy and content: navigation and quick-action labels use TALI's actual modules while preserving the reference structure.

## Modal form comparison

- The video was treated only as visual reference. The implementation carries over the dimmed backdrop, centered white card, large rounded corners, icon-led header, title/subtitle hierarchy, close action, section dividers, segmented control, rounded form fields and fixed Cancel/Save footer.
- TALI intentionally retains its aqua palette, native Font Awesome icons and current data fields rather than copying the reference's earthy colors or business content.
- Short forms use content-aware card height while long product, quote, order and movement forms cap their height and keep the field area scrollable, so the header and action footer remain visible.
- Android's native input underlines were removed from Entry, Editor, Picker and DatePicker handlers; the aqua rounded containers are now the only visible field treatment.
- The combined board `comparison-movement.png` confirms the same component hierarchy and interaction state at normalized card height.

## Interaction verification

- App launched from a directly installed APK after a cold stop.
- Reportes and Insumos tabs were opened successfully.
- Floating action menu opened and displayed four actions.
- Movement, client, product, order and quote forms opened successfully on the Pixel 7 emulator.
- Client and product test records were entered through the redesigned forms to unlock and visually verify the dependent order and quote forms.
- Close and cancel actions were exercised; required-field and nonnegative-number validation were verified in the shared component and in the warning-free build.
- Release 1.4 (versionCode 6) was installed, its app data was cleared, and the empty Reportes state was captured before reopening the movement form.
- Android `logcat` showed no fatal or unhandled application errors after the standalone APK launch.
- The SQLite database survived an app restart and contained the expected nine tables and migrated records.

## Findings

- No actionable P0, P1 or P2 mismatches remain for the requested navigation and quick-action pattern.
- No actionable P0, P1 or P2 mismatch remains in the reusable modal form pattern.
- P3: the full-screen implementation naturally shows more content than the partial references; this is intentional and does not affect fidelity of the referenced controls.

## Comparison history

- Pass 1: the normalized combined boards showed the requested structure, selected state, palette and expanded menu without actionable P0/P1/P2 differences. No visual fixes were required after this pass.

## Final result

final result: passed

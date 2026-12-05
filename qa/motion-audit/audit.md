# TALI current video motion audit

Source: E:/Jhonny/TALI/qa/video-reference/VideoDeUso.mp4 (2,605,101 bytes).
272 decoded frames, 480x1054, approximately 35.894 seconds, variable frame rate (reported average 7.578 fps; transition frames commonly ~33 ms). Last frame timestamp 35.861s.

Evidence is freshly decoded in this run. Product Design context preflight succeeded with no saved context. No app source was modified.

## Accepted evidence
- sequential-contact-1.jpg and sequential-contact-2.jpg: sequential decode, real timestamps.
- transition-tabs.jpg: all source frames in tab-change interval.
- transition-plus.jpg: all source frames around plus opening/closing.
- actual-more.jpg: first More dialog opening.
- actual-close.jpg: first More dismissal and Configuration entry.
- actual-client.jpg: later More close, plus open and client form entry.
- actual-client-end.jpg: form closure while keyboard remains visible.

WARNING: contact-1.jpg, contact-2.jpg and tNNN.png use random OpenCV seeking and are NOT accepted timing evidence. VFR seeking was inaccurate. Use sequential files and actual timestamps only.

## Observed flow and health
1. Reports at 0s: branding presentation poor. Large hard-edged navy rectangle appears pasted onto pale mint shell; wordmark itself is small inside it. Preserve artwork, integrate existing transparent brand/icon instead.
2. Orders ~4.514s, Quotes 6.608s, Finance 8.234s, Supplies 9.381s: unstable. Entire header/content jumps upward close to status bar and snaps down in next frame(s). This is layout/inset remeasurement, not merely a missing fade. Persistent shell is the important fix.
3. Plus opens 10.924s, closes 12.484s: unstable. Full action cluster appears at once and underlying header/content also jumps; plus and close controls change location. Keep trigger anchored and animate action group independent of page content.
4. More opens 14.660s: mixed. Card already has visible fade-in, but full dark backdrop appears a frame before card and lands instantly. Animate backdrop and card together.
5. More closes 18.232-18.362s then Configuration enters 18.529s: mixed. Card fade is present, but destination repeats full-shell up/down jump.
6. Reports re-enters 20.987s: unstable shell jump again. Second More opens 25.219s and dismisses 27.560-27.693s with same backdrop/card contrast.
7. Plus opens 29.145s and Register Client form appears 30.864s: unstable. Form and backdrop snap in with page layout displacement; shell briefly exposes more report content.
8. Keyboard visible ~32.824s onward. Closing form at 33.455s removes dialog/backdrop while keyboard is still visible over Reports. Keyboard then exits through 33.655s. Coordinate unfocus/keyboard exit and modal fade before removing overlay; preserve underlying layout.

## Boundaries
Video supports visual defects, not exact runtime FPS, frame-budget measurements, screen-reader behavior or root-cause claims without source review. Small low-contrast secondary text is a visible accessibility risk but contrast compliance requires testing. Do not insert a fake progress bar for local tab changes; retain a stable shell and use progress only for actual pending work.

skill_resolution: paths-injected

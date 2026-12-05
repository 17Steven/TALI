# Resolved global plus obstruction — native verification

## Candidate
- TALI1.8/code10, com.tali.crochetstudio.
- APK: E:\Jhonny\TALI\artifacts\TALI.apk
- SHA256: AEEEB13146E5F4D02F0AEECE63572B3E21E76735B3B23DC93C057E77A36373E2
- Signing certificate SHA256 unchanged: f35ac7fe86e5dc84a910c95f2ff0d372d5ccb7839e2bff3f72bbbd3341d1cbc0.
- Prior blocked candidate preserved as TALI-rejected-fab-overlay-1.8-code10.apk (CA4616389BD3D65EE3C1CE76B99B417C6DE3001BCA708FFD1ECD79AD438DCC78).
- Known1.7 backup preserved: TALI-before-native-refinement-1.7-20261005-141511.apk (1058917584FF1E38FDE6885DE6314425704673870A7649A26B9DE450EEFE5860).

## Narrow correction
User explicitly requested temporarily hiding the global + instead of relocating it. Only its owner grid receives IsVisible=false/InputTransparent=true. Menu shortcut code, module creation actions, all bottom destinations, filters, pagination, AP/accounting, customer-copy and authentication behavior remain intact.

## Functional/source/build proof
-174 offline regression checks using real isolated SQLite with workspace TEMP/TMP:162 preserved +12 scoped integration checks.
-42 current mobile source/resource hashes; zero drift after publication.
-Release publication succeeded; no compiler warning/error diagnostics. QA Release build:0warnings/0errors.
-apksigner verifies APK, applicationId/version/code and original certificate retained.
-git diff --check succeeds. No Git delivery or database migration.

## One bounded native confirmation batch
Fresh workspace-only tali_refinement_qa AVD reused; actual MainPage/components linked into separate unshipped com.tali.uireview host. Only synthetic seeded records, fake signed-out auth/sync, no INTERNET permission. Android36,360dp viewport (945x2100 at420dpi), system font scale130%.

Five actual host lifecycle checks confirm hidden/non-intercepting parent through initial shell, module refresh, menu-open path, menu-close path and repeated refresh. UI hierarchy confirms Por pagar label wholly inside the selected visible tab. An actual tap on Filtros at the formerly obstructed position opens the native panel. Pixels confirm no floating + covers either action.

Captures:
- resolved-ap-font130.png — formerly blocked AP Filtros and selected Por pagar now unobstructed.
- resolved-ap-expanded-font130.png — actual panel opened by that tap; persistent Estado/Proveedor/date labels.

Logs: hidden-overlay-lifecycle.log, resolved-native-checks.log, build-resolved.log. During cold emulator startup SystemUI displayed an ANR; Wait recovered it before QA-only captures. This is an isolated emulator limitation, not evidence of a commercial-app failure.

The exact QA AVD identity was verified and emulator-5556 stopped afterward. Existing AVD, physical devices and customer data were not touched. No commercial TALI APK was installed. This proves the scoped native correction, not physical-device, production authentication or cloud acceptance.

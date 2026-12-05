# TALI corrected motion runtime QA

- Date: 2026-09-04
- Target: emulator-5554 only; package com.tali.crochetstudio.
- APK: E:/Jhonny/TALI/artifacts/Tali.apk; parent-confirmed SHA256 0F867CC90656BE31E3551646B354EE2B30B11234F0897BDC6072558A11F87499.
- Install: adb -s emulator-5554 install -r returned Success.
- Source/build/commit changes: none by this QA worker.

## Test matrix

| Flow | Actual observed result | Evidence |
| --- | --- | --- |
| First PIN setup | Reached main via normal local PIN setup; only synthetic temporary PIN used | main-corrected.png |
| Logo | Transparent TALI+bag integrates into background; no square blue JPEG panel | main-corrected.png |
| Five tabs | Reportes -> Pedidos -> Cotizador -> Finanzas -> Insumos -> Reportes reached | motion-tabs-corrected.mp4; tabs-overview.jpg |
| Tab motion | Outgoing body fades down, incoming body fades up; logo/header/+ and nav stay fixed. Observed Reportes->Pedidos sequence ~13.424-13.826s | tabs-transition-detail.jpg |
| Plus | Quick actions open over content without moving persistent shell | plus-corrected.png; motion-tabs-corrected.mp4 |
| Client form | Nuevo cliente icon opens form; Name field focuses and opens keyboard | client-form-corrected.png; client-keyboard-corrected.png |
| Close while keyboard open | X closes form and keyboard; no keyboard left behind in stable page. A brief overlap exists during exit: 33.193s fading form+IME, 33.213s page+partial final keyboard, 33.237s no keyboard | motion-dialog-corrected.mp4; dialog-transition-detail.jpg |
| More options | Gear opens branded card/backdrop; real progressive card appearance captured | settings-corrected.png; dialog-transition-detail.jpg |
| Configuration | Selecting Configuracion reaches configuration body with stable shell; no settings mutated | configuration-corrected.png |
| Back after quick menu | Back returns to Reportes with no Nuevo action labels in fresh hierarchy | observed hierarchy readback immediately before restore |

## Preservation / rollback proof

1. Before installation/test, `adb -s emulator-5554 emu avd snapshot save motion_qa_fresh_20260904` returned `OK`.
2. No uninstall, clear-data, source-auth bypass, physical-device command, client save, configuration save or destructive UI action executed.
3. At end, `adb -s emulator-5554 emu avd snapshot load motion_qa_fresh_20260904` returned `OK`.
4. Relaunched com.tali.crochetstudio. Fresh hierarchy showed `Protege tus datos`, first-PIN creation instructions, `Nuevo PIN`, `Confirma el PIN`, `Guardar PIN`: temporary saved credential rolled back. Evidence: snapshot-restored.xml.
5. Snapshot preserved for recovery; no snapshot deletion performed.

## Limitations

- Emulator-only, not physical-device subjective smoothness/performance or 60fps certification.
- Native screenrecord uses variable frame timing and emits few frames when static; contact sheets use actual CAP_PROP_POS_MSEC timestamps, not assumed FPS. Requested 35/40-second recording windows; final video timestamps end at 20.154/36.214s because static tails have no new frames.
- Client close and keyboard exit overlap briefly; this is not proof keyboard fully disappears before modal fade starts. No persistent orphaned keyboard observed.
- No exhaustive business CRUD, rapid-tap stress, physical biometrics, or all modal variants tested.
- Initial launcher attempt used incorrect package com.tali.mobile and returned no activity; queried installed package, then launched correct package successfully. This was a QA command error, not app crash.
- First-PIN UI keyboard can cover the second field while XML retains its bounds. Hide keyboard and wait for exit before tapping second field; verify focused=true. This avoided previous QA mismatched PIN entry.

## Skills

skill_resolution: paths-injected
- C:/Users/Developer_PC/.codex/plugins/cache/engram/engram/0.1.4/skills/memory/SKILL.md
- C:/Users/Developer_PC/.codex/skills/work-unit-commits/SKILL.md

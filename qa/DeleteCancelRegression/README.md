# Delete/cancel and accounts-payable regression checks

Automatic-sync integration: `dotnet run --project qa/DeleteCancelRegression -- --automatic-sync`. This opt-in test pins the independent test Supabase host, uses private generated test credentials, and verifies fresh-login activation, initial download, actual Realtime notification, upload confirmation and cancellation. It adds clearly fictitious test clients; it never connects to production. Evidence for Release 1.17 is in `artifacts/auto-sync-live.log`. The internal migration-pause cases remain relevant to backup operations; normal app startup activates after authentication.

Run from the repository root:

```powershell
dotnet run --project qa/DeleteCancelRegression/DeleteCancelRegression.csproj
```

For domain and fake-HTTP proof without loading native SQLite (Windows Application Control may block the provider):

```powershell
dotnet run --project qa/DeleteCancelRegression/DeleteCancelRegression.csproj -p:DomainOnly=true
```

This mode uses an explicitly test-only in-memory SQLite API double, skips the real migration check, and DOES NOT prove native persistence. The normal command above retains the real SQLite test suite.

Pre-migration data validation (requires real SQLite):

```powershell
dotnet run --project qa/DeleteCancelRegression/DeleteCancelRegression.csproj -c Release --no-restore -p:DomainOnly=false -- --pre-migration --backup "Respaldos/tali-respaldo-20260923-183935.json"
```

The supplied JSON is opened read-only. A synthetic complete business and the supplied backup are independently recovered into new temporary SQLite stores, then reloaded and compared across every collection, nested detail and financial total. UTC timestamps compare by UTC ticks, calendar dates by their wall-clock value because SQLite does not retain the JSON timezone suffix. Business identity must match the new installation's configured business. Configuration is deliberately preserved from the destination and must be reviewed separately; Auth sessions and biometric enrollment are not part of JSON. This check does not certify that the file is the latest phone backup, that live sign-in works or that recovery through the Android file picker succeeds.

Use `--native-db <private-copy-of-Android-tali.db3>` together with `--backup` to compare a database already recovered through Android. The harness copies that database to its own temporary directory, checks SQLite integrity and compares all collections against the backup without first importing it. No authentication preferences or tokens are needed. Keep the native database copy outside Git; it contains business data.

The executable links the actual mobile models/store/sync implementation, uses isolated temporary SQLite databases and fake HTTP/authentication, and never accesses production or device data. No additional test framework is required.

Checks cover soft deletion, preserved sale references, guarded linked history, cancellation effects on receivables and financial totals, repeated cancellation, overpayment, SQLite upgrade/reload, backup contents, tombstone protection, old/new cloud schema compatibility, and packaged backup recovery.

Accounts-payable checks also cover liability versus actual cash, partial/full payments, cent rounding, stale selection and duplicate-operation guards, legitimate equal installments, same-device concurrent payment, payment voids after paid/partial/canceled states, history retention, legacy JSON upgrade, real SQLite supplier/account/payment reload, UUID-only cross-device identity, missing/partial AP schema fallback, HTTP partial failure, pending-change protection, upload acknowledgment races, pagination, and offline create/pay/cancel staging. Simulated cross-device conflict tests validate actionable app reconciliation behavior; they are NOT real database concurrency proof.

For the combined update, the operator must apply `docs/db/combined-payables-update.sql` after the authenticated base schema, following `docs/accounts-payable-rollout.md`. It includes the earlier movement-state addition, so applying `movement-cancellation.sql` separately is unnecessary. Until migration, ordinary compatible records continue syncing; AP records/payments and unsupported cancellations stay pending with a visible warning. No migration is applied by these tests or by the application.

Build/test proof does not establish Android visual/device behavior or live Supabase policy/migration correctness.

Migration mode checks exercise the real device-local consent file and production sync service: paused startup/reload, no HTTP/token acquisition for paused sync, rejection of a queued request after pause, explicit local review/activation, corruption/storage failure, backup exclusion, edit/restore invalidation, read-only cloud access and financial summaries, conflict detection and pagination. Existing sync fixtures explicitly opt into syncing so the original transport regressions retain their intended coverage.

Phase 1 also checks exported JSON through the existing first-load legacy migration and a subsequent SQLite reload: nested sale details, decimal amounts, cash/receivables, sync identities, archived input and protection of an existing database. The separate restore checks exercise the production missing-record recovery service: same-business validation, malformed/oversized input, explicit identities, duplicate and orphan rejection, preservation of current edits/tombstones/configuration, replay, durable safety copy, real SQLite rollback on a trigger-induced failure and refusal when the safety copy cannot be created. This is service-level proof; the Android file picker, confirmation and sharing flow still require device validation.

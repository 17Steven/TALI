# Delete/cancel and accounts-payable regression checks

Run from the repository root:

```powershell
dotnet run --project qa/DeleteCancelRegression/DeleteCancelRegression.csproj
```

For domain and fake-HTTP proof without loading native SQLite (Windows Application Control may block the provider):

```powershell
dotnet run --project qa/DeleteCancelRegression/DeleteCancelRegression.csproj -p:DomainOnly=true
```

This mode uses an explicitly test-only in-memory SQLite API double, skips the real migration check, and DOES NOT prove native persistence. The normal command above retains the real SQLite test suite.

The executable links the actual mobile models/store/sync implementation, uses isolated temporary SQLite databases and fake HTTP/authentication, and never accesses production or device data. No additional test framework is required.

Checks cover soft deletion, preserved sale references, guarded linked history, cancellation effects on receivables and financial totals, repeated cancellation, overpayment, SQLite upgrade/reload, backup contents, tombstone protection, old/new cloud schema compatibility, and packaged backup recovery.

Accounts-payable checks also cover liability versus actual cash, partial/full payments, cent rounding, stale selection and duplicate-operation guards, legitimate equal installments, same-device concurrent payment, payment voids after paid/partial/canceled states, history retention, legacy JSON upgrade, real SQLite supplier/account/payment reload, UUID-only cross-device identity, missing/partial AP schema fallback, HTTP partial failure, pending-change protection, upload acknowledgment races, pagination, and offline create/pay/cancel staging. Simulated cross-device conflict tests validate actionable app reconciliation behavior; they are NOT real database concurrency proof.

For the combined update, the operator must apply `docs/db/combined-payables-update.sql` after the authenticated base schema, following `docs/accounts-payable-rollout.md`. It includes the earlier movement-state addition, so applying `movement-cancellation.sql` separately is unnecessary. Until migration, ordinary compatible records continue syncing; AP records/payments and unsupported cancellations stay pending with a visible warning. No migration is applied by these tests or by the application.

Build/test proof does not establish Android visual/device behavior or live Supabase policy/migration correctness.

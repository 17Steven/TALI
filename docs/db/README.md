# TALI cloud sync production setup

Release 1.17 enables automatic authenticated synchronization and Supabase Realtime notifications. `realtime-sync.sql` was applied and its 13 publication tables verified in the independent test project and production, without changing records or RLS. See [Release 1.17](../mobile-release-1.17-auto-sync.md). This supersedes the manual device activation workflow of releases 1.13–1.16.

Latest security work: [UUID memberships, roles and in-app user administration](../user-security.md). `user-access.sql` supersedes email-based authorization after explicit administrator provisioning. It was tested in the independent project and subsequently deployed to production for the two explicitly authorized accounts. See [Release 1.15](../mobile-release-1.15-security.md) for verification and remaining phone/login steps; do not rerun the initial production bootstrap blindly.

Current local hardening and sandbox work is tracked in [phase 2](../phase-2-sync-validation.md) and [phase 3](../phase-3-web-payments.md). Follow the staged migration order there; the new SQL has not been runtime-verified against a test server. Public checkout is not production-enabled.

This folder contains the Supabase/Postgres schema and RLS policy template for TALI.
The mobile app remains local-first: it keeps using SQLite and can run without internet, but private cloud sync now requires a signed-in Supabase Auth session.

## Current state

- Local records carry stable sync metadata: `SyncId`, `UpdatedAtUtc`, `DeletedAtUtc`, and `LastSyncedAtUtc`.
- The mobile app stores Supabase URL, publishable/anon key, and `negocios.id` locally. The startup login is Supabase Auth email/password; refresh/access tokens are kept in SecureStorage.
- The publishable/anon key is used only as the `apikey` header. Private sync sends the Supabase Auth user access token as `Authorization: Bearer`.
- `service_role` is blocked from Android/browser paths.
- The web storefront remains compatible with publishable-key access: anon can read active products and insert order-intake rows only for the configured TALI business.

## Manual production step

1. Create or open the Supabase project.
2. Open the SQL editor.
3. Run `docs/db/supabase-schema.sql`.
4. Confirm the configured `negocios.id` exists: `123966e7-dfb6-471e-9f75-308d5bdae073`.
5. Create a Supabase Auth user for the production operator.
6. Insert or update the matching `usuarios` row for that same email and configured business.
7. Launch the mobile app, confirm or edit the Supabase URL, publishable/anon key, and business UUID on the startup login, then sign in with the Auth user email/password.
8. Use `Sincronizar ahora` from the app configuration screen.

Keep service-role keys only in secure backend/admin tooling, never inside the Android app or Blazor WebAssembly.

See docs/db/phase-2-sync.md for the current mobile sync contract.

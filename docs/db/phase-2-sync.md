# Phase 2: Supabase private sync

## Goal

Connect the MAUI app to Supabase for production private synchronization without embedding private secrets in source code.

## Implemented in the app

- Local configuration fields for:
  - Supabase project URL.
  - Supabase publishable/anon key.
  - Supabase Auth email/password sign-in with SecureStorage-backed session refresh.
  - `negocios.id` UUID for the active TALI business.
- Validation that the app uses an HTTPS Supabase URL.
- Guardrail that rejects obvious `service_role` keys in the Android app.
- Guardrail that blocks private sync unless a SecureStorage-backed Supabase Auth session can provide or refresh a valid access token.
- A REST/PostgREST sync service for TALI private tables plus web order-intake tables:
  - Downloads records by `negocio_id`.
  - Uploads pending local changes with idempotent `SyncId` upserts.
  - Merges remote records without replacing local-first SQLite behavior.
- Startup Supabase Auth gate: first entry uses email/password; later entries with a saved refresh session can use biometric unlock to refresh/get a valid access token.
- Honest UI states: the app separates base Supabase configuration from signed-in Auth session state.

## Manual setup required

1. Create or open the Supabase project.
2. Run `docs/db/supabase-schema.sql` in the Supabase SQL editor.
3. Confirm the TALI business row exists with UUID `123966e7-dfb6-471e-9f75-308d5bdae073`.
4. Create a Supabase Auth user for the production operator.
5. Add a `usuarios` row for the configured business where `email` equals the Auth user's email.
6. In the Android app startup login, confirm or edit:
   - Supabase URL.
   - publishable/anon key.
   - Auth user email and password in the normal sign-in dialog.
   - configured `negocios.id` UUID.
7. Press `Sincronizar ahora`.

## Security rules

- Never place a service-role key in the Android app or browser.
- Keep Row Level Security enabled on every TALI table.
- Public web access is intentionally minimal: active product reads and order-intake inserts only for the configured business.
- Private mobile sync requires the publishable/anon key as `apikey` plus a valid Supabase Auth access token from the app-owned session as Bearer.
- Private table policies require the configured business UUID and an authenticated user whose JWT email matches a `usuarios` row.

## Current limitation

This patch uses app-owned Supabase Auth session refresh. It does not call remote Supabase during build verification or rotate credentials.


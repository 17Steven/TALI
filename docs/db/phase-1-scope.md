# Phase 1 scope: shared database foundation

> Historical scope of the original database phase, not the current implementation or the new development phase 1. Current private sync and restricted public intake are described in [README](README.md) and [phase-2-sync](phase-2-sync.md). Current development phases are tracked in [project status](../project-status.md).

## Goal

Phase 1 prepares TALI for a future customer web ordering channel and a mobile management app that share the same Supabase/Postgres database.

## Included

- A Supabase schema extension for `solicitudes_pedido`, the public web order-request intake table.
- Local MAUI/SQLite storage for web order requests so the Android app stays usable offline.
- A visible management entry in the mobile app to review locally available web requests.
- Sync metadata on the request model so a later sync worker can upload/download changes without replacing the local-first store.

## Excluded

- No live Supabase client wiring.
- No Supabase URL, anon key, service-role key, password, or secret in the repository.
- No public website, Edge Function, or API endpoint yet.
- No fake remote fetch and no seeded fake web requests.
- No automatic conversion from web request to customer/order yet.

## Data ownership

- Postgres/Supabase is the future source of shared truth across devices.
- SQLite remains the local offline cache for the Android app.
- The public web channel may create request-intake records only through a controlled backend or Supabase Edge Function.
- The mobile management app owns approval, rejection, notes, and conversion decisions after a request is synchronized locally.

## Sync direction

- Future web channel to shared database: create `solicitudes_pedido` records with contact, requested product/customization, quantity, and customer notes.
- Shared database to mobile: download request records for the active `negocio_id`.
- Mobile to shared database: upload manager status changes, manager notes, and converted order references.
- Existing business records keep their current local-first sync metadata and are not connected to live cloud sync in this phase.

## Security assumptions

- Row-level security stays enabled and restrictive by default.
- Anonymous clients must not receive direct broad table write policies.
- Public intake should use a backend/Edge Function that validates allowed fields and `negocio_id`.
- Service-role keys belong only in secure backend/admin tooling.
- The Android app may later use a public anon key, but never a service-role key.

## Phase 2 handoff

Phase 2 can implement the web intake endpoint/site and the mobile sync worker. It should reuse `solicitudes_pedido.public_request_token` for idempotent public submissions and map approved/converted requests to `clientes`, `pedidos`, and `pedido_items` only after manager review.

-- Minimal public policies for the Blazor WebAssembly storefront.
-- Uses only the public publishable/anon key. Never use service_role in the browser or Android app.
-- Private mobile sync policies live in docs/db/supabase-schema.sql and require Supabase Auth.

grant usage on schema public to anon;

revoke all on productos from anon;
grant select (id, negocio_id, nombre, categoria, precio_sugerido, precio_mayorista, foto_url, activo, deleted_at) on productos to anon;
grant insert on solicitudes_pedido to anon;
grant insert on solicitud_pedido_items to anon;

drop policy if exists "tali_catalog_read_products" on productos;
drop policy if exists "tali_app_upsert_products" on productos;
drop policy if exists "tali_web_create_requests" on solicitudes_pedido;
drop policy if exists "tali_web_read_requests" on solicitudes_pedido;
drop policy if exists "tali_web_read_own_request_token" on solicitudes_pedido;
drop policy if exists "tali_web_create_request_items" on solicitud_pedido_items;
drop policy if exists "tali_web_read_request_items" on solicitud_pedido_items;

create policy "tali_catalog_read_products"
on productos
for select
to anon
using (
  negocio_id = '123966e7-dfb6-471e-9f75-308d5bdae073'::uuid
  and deleted_at is null
  and activo = true
);

create policy "tali_web_create_requests"
on solicitudes_pedido
for insert
to anon
with check (
  negocio_id = '123966e7-dfb6-471e-9f75-308d5bdae073'::uuid
  and estado = 'Pendiente'
  and pedido_convertido_id is null
  and pedido_convertido_local_id is null
  and deleted_at is null
);

create policy "tali_web_create_request_items"
on solicitud_pedido_items
for insert
to anon
with check (
  public.tali_public_request_item_allowed(negocio_id, solicitud_pedido_id, producto_id)
  and deleted_at is null and cantidad between 1 and 99 and precio_unitario >= 0
);

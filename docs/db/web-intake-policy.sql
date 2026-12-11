-- Allows the public TALI ordering page to create request-intake records only for the configured business.
-- Keep service_role keys out of client apps and websites. Private sync requires Supabase Auth.

grant usage on schema public to anon;
grant insert on solicitudes_pedido to anon;
grant insert on solicitud_pedido_items to anon;

drop policy if exists "tali_web_create_requests" on solicitudes_pedido;
drop policy if exists "tali_web_read_own_request_token" on solicitudes_pedido;
drop policy if exists "tali_web_create_request_items" on solicitud_pedido_items;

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

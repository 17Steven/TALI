-- Phase 2 additive security correction. Apply after supabase-schema.sql.
-- No rows are changed. Provision membership as an administrator, never from a public client.
begin;
drop policy if exists tali_private_insert_usuarios_self on public.usuarios;
create policy tali_private_insert_usuarios_self on public.usuarios
for insert to authenticated with check (
    negocio_id = public.tali_configured_negocio_id()
    and public.tali_authenticated_private_access(negocio_id)
    and coalesce(auth.jwt() ->> 'email', '') <> ''
    and lower(email) = lower(auth.jwt() ->> 'email')
);
revoke all on public.productos from anon;
grant select (id, negocio_id, nombre, categoria, precio_sugerido, precio_mayorista, foto_url, activo, deleted_at)
on public.productos to anon;
drop policy if exists tali_web_create_request_items on public.solicitud_pedido_items;
create policy tali_web_create_request_items on public.solicitud_pedido_items
for insert to anon with check (
    public.tali_public_request_item_allowed(negocio_id, solicitud_pedido_id, producto_id)
    and deleted_at is null and cantidad between 1 and 99 and precio_unitario >= 0
);
notify pgrst, 'reload schema';
commit;

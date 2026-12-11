-- Contract only AFTER the RPC and the new web client pass staging tests.
-- Old clients performing direct two-step inserts stop working after this change.
begin;
revoke insert on public.solicitudes_pedido, public.solicitud_pedido_items from anon;
drop policy if exists tali_web_create_requests on public.solicitudes_pedido;
drop policy if exists tali_web_create_request_items on public.solicitud_pedido_items;
notify pgrst, 'reload schema';
commit;

\set ON_ERROR_STOP on
\if :{?disposable}
\else
  \echo 'Use only a disposable database. Pass -v disposable=true after applying the documented migrations.'
  \quit 2
\endif
\if :disposable
\else
  \quit 2
\endif

-- All synthetic rows and role changes below are rolled back, including assertions on failure.
begin;
insert into public.productos(id, negocio_id, nombre, costo_produccion, precio_sugerido, activo)
values ('f0000000-0000-4000-8000-000000000001', public.tali_configured_negocio_id(), 'Synthetic QA product', 10, 1000, true);
create temporary table qa_results(request_id uuid, payment jsonb);
grant all on qa_results to anon, authenticated, service_role;

set local role authenticated;
select set_config('request.jwt.claims', '{"role":"authenticated","email":"unprovisioned@synthetic.invalid"}', true);
do $$ begin
    begin
        insert into public.usuarios(negocio_id, email) values (public.tali_configured_negocio_id(), 'unprovisioned@synthetic.invalid');
        raise exception 'FAIL: self enrollment was allowed';
    exception when insufficient_privilege then null;
    end;
    if exists (select 1 from public.clientes) then raise exception 'FAIL: unprovisioned user can read private clients'; end if;
end $$;
reset role;

set local role anon;
do $$ begin
    begin
        perform costo_produccion from public.productos;
        raise exception 'FAIL: public catalog exposed production costs';
    exception when insufficient_privilege then null;
    end;
end $$;
insert into qa_results(request_id)
select public.tali_submit_web_order('f0000000-0000-4000-8000-000000000002',
    '{"customer_name":"Synthetic QA customer","phone":"123456789","email":"","notes":"","items":[{"product_id":"f0000000-0000-4000-8000-000000000001","quantity":2,"personalization":"Blue","price":1}]}'::jsonb);
do $$ declare replay uuid; begin
    replay := public.tali_submit_web_order('f0000000-0000-4000-8000-000000000002',
        '{"customer_name":"Synthetic QA customer","phone":"123456789","email":"","notes":"","items":[{"product_id":"f0000000-0000-4000-8000-000000000001","quantity":2,"personalization":"Blue","price":1}]}'::jsonb);
    if replay <> (select request_id from qa_results) then raise exception 'FAIL: retry created another request'; end if;
    begin
        perform public.tali_submit_web_order('f0000000-0000-4000-8000-000000000002',
            '{"customer_name":"Changed payload","phone":"123456789","items":[]}'::jsonb);
        raise exception 'FAIL: changed retry accepted';
    exception when invalid_parameter_value then null;
    end;
    begin
        perform public.tali_submit_web_order('f0000000-0000-4000-8000-000000000003',
            '{"customer_name":"Synthetic QA customer","phone":"123456789","items":[{"product_id":"f0000000-0000-4000-8000-000000000099","quantity":1}]}'::jsonb);
        raise exception 'FAIL: nonexistent product accepted';
    exception when invalid_parameter_value then null;
    end;
end $$;
reset role;
do $$ begin
    if (select count(*) from public.solicitudes_pedido where public_request_token = 'f0000000-0000-4000-8000-000000000002') <> 1
        or exists (select 1 from public.solicitudes_pedido where public_request_token = 'f0000000-0000-4000-8000-000000000003')
        or (select sum(precio_unitario * cantidad) from public.solicitud_pedido_items where solicitud_pedido_id = (select request_id from qa_results)) <> 2000
    then raise exception 'FAIL: atomicity, idempotency or server pricing'; end if;
end $$;

set local role service_role;
update qa_results set payment = public.tali_prepare_web_payment(request_id, 'f0000000-0000-4000-8000-000000000002');
do $$ declare p jsonb; begin
    select payment into p from qa_results;
    if (p->>'amount_in_cents')::bigint <> 200000 then raise exception 'FAIL: payment cents'; end if;
    perform public.tali_apply_wompi_payment(p->>'reference', 'synthetic-transaction', 200000, 'COP', 'APPROVED');
    perform public.tali_apply_wompi_payment(p->>'reference', 'synthetic-transaction', 200000, 'COP', 'APPROVED');
end $$;
reset role;
do $$ declare order_id uuid; begin
    select pedido_convertido_id into order_id from public.solicitudes_pedido where id = (select request_id from qa_results);
    if order_id is null or (select saldo_pendiente from public.pedidos where id = order_id) <> 0
        or (select count(*) from public.movimientos_financieros where pedido_id = order_id) <> 1
        or (select sum(monto) from public.movimientos_financieros where pedido_id = order_id) <> 2000
    then raise exception 'FAIL: approved payment did not book exactly one paid order and receipt'; end if;
end $$;
rollback;
\echo 'PASS: staging RLS, request atomicity, server pricing and payment replay; all synthetic rows rolled back.'

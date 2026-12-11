-- Apply after atomic-web-intake.sql. Server-only payment state; no anon/authenticated table access.
begin;
create table if not exists public.tali_web_payments (
    id uuid primary key default gen_random_uuid(),
    solicitud_id uuid not null references public.solicitudes_pedido(id),
    reference text not null unique,
    amount_in_cents bigint not null check (amount_in_cents > 0),
    currency text not null default 'COP' check (currency = 'COP'),
    status text not null default 'PENDING',
    transaction_id text unique null,
    updated_at timestamptz not null default now()
);
alter table public.tali_web_payments enable row level security;
revoke all on public.tali_web_payments from anon, authenticated;
grant all on public.tali_web_payments to service_role;
create unique index if not exists tali_one_open_payment on public.tali_web_payments(solicitud_id)
where status in ('PENDING', 'APPROVED');

create or replace function public.tali_prepare_web_payment(p_request uuid, p_token uuid)
returns jsonb language plpgsql security definer set search_path = pg_catalog, public as $$
declare
    request_row public.solicitudes_pedido%rowtype;
    payment public.tali_web_payments%rowtype;
    cents bigint;
begin
    select * into request_row from public.solicitudes_pedido
    where id = p_request and public_request_token = p_token::text
      and negocio_id = public.tali_configured_negocio_id() and deleted_at is null for update;
    if not found or request_row.web_payload_hash is null or request_row.estado not in ('Pendiente', 'Convertida') then
        raise exception 'INVALID_PAYMENT_REQUEST' using errcode = '22023';
    end if;
    select * into payment from public.tali_web_payments
    where solicitud_id = p_request and status in ('PENDING', 'APPROVED') for update;
    if not found then
        select round(sum(cantidad * precio_unitario) * 100)::bigint into cents
        from public.solicitud_pedido_items where solicitud_pedido_id = p_request and deleted_at is null;
        if cents is null or cents <= 0 or cents > 999999999999 then
            raise exception 'INVALID_PAYMENT_AMOUNT' using errcode = '22023';
        end if;
        insert into public.tali_web_payments(solicitud_id, reference, amount_in_cents)
        values (p_request, 'TALI-' || gen_random_uuid()::text, cents) returning * into payment;
    end if;
    return jsonb_build_object('reference', payment.reference, 'amount_in_cents', payment.amount_in_cents,
        'currency', payment.currency, 'status', payment.status);
end;
$$;

create or replace function public.tali_apply_wompi_payment(p_reference text, p_transaction text,
    p_amount bigint, p_currency text, p_status text)
returns void language plpgsql security definer set search_path = pg_catalog, public as $$
declare
    payment public.tali_web_payments%rowtype;
    request_row public.solicitudes_pedido%rowtype;
    customer_id uuid;
    order_id uuid;
begin
    select * into payment from public.tali_web_payments where reference = p_reference for update;
    if not found or payment.amount_in_cents <> p_amount or payment.currency <> p_currency
        or nullif(p_transaction, '') is null or p_status not in ('PENDING','APPROVED','DECLINED','ERROR','VOIDED') then
        raise exception 'PAYMENT_MISMATCH' using errcode = '22023';
    end if;
    if payment.transaction_id is not null and payment.transaction_id <> p_transaction then
        raise exception 'PAYMENT_TRANSACTION_CONFLICT' using errcode = '22023';
    end if;
    -- Never undo a booked receipt from a delayed event; refunds need a separate reviewed operation.
    if payment.status = 'APPROVED' then return; end if;
    update public.tali_web_payments set status = p_status, transaction_id = p_transaction, updated_at = now()
    where id = payment.id;
    if p_status <> 'APPROVED' then return; end if;
    select * into request_row from public.solicitudes_pedido where id = payment.solicitud_id for update;
    if request_row.pedido_convertido_id is not null or request_row.deleted_at is not null or request_row.estado <> 'Pendiente' then
        raise exception 'PAYMENT_REQUIRES_RECONCILIATION' using errcode = '22023';
    end if;
    customer_id := gen_random_uuid();
    insert into public.clientes(id, negocio_id, nombre, telefono, notas)
    values (customer_id, request_row.negocio_id, request_row.cliente_nombre, request_row.cliente_telefono,
        'Cliente de solicitud web ' || request_row.id::text);
    order_id := gen_random_uuid();
    insert into public.pedidos(id, negocio_id, cliente_id, total, anticipo, saldo_pendiente, fecha_compromiso)
    values (order_id, request_row.negocio_id, customer_id, p_amount / 100.0, p_amount / 100.0, 0, current_date + 15);
    insert into public.pedido_items(negocio_id, pedido_id, producto_id, cantidad, personalizacion, precio_unitario, costo_unitario)
    select i.negocio_id, order_id, i.producto_id, i.cantidad, i.personalizacion, i.precio_unitario, p.costo_produccion
    from public.solicitud_pedido_items i join public.productos p on p.id = i.producto_id and p.negocio_id = i.negocio_id
    where i.solicitud_pedido_id = request_row.id and i.deleted_at is null;
    insert into public.movimientos_financieros(id, negocio_id, tipo, categoria, monto, pedido_id, descripcion)
    values (payment.id, request_row.negocio_id, 'Ingreso', 'Venta web', p_amount / 100.0, order_id, 'Wompi ' || p_reference);
    update public.solicitudes_pedido set estado = 'Convertida', pedido_convertido_id = order_id,
        notas_gestion = 'Pago Wompi confirmado: ' || p_reference || '. Entrega provisional: revisar con el cliente.', updated_at = now()
    where id = request_row.id;
end;
$$;
revoke all on function public.tali_prepare_web_payment(uuid, uuid) from public, anon, authenticated;
revoke all on function public.tali_apply_wompi_payment(text, text, bigint, text, text) from public, anon, authenticated;
grant execute on function public.tali_prepare_web_payment(uuid, uuid) to service_role;
grant execute on function public.tali_apply_wompi_payment(text, text, bigint, text, text) to service_role;
notify pgrst, 'reload schema';
commit;

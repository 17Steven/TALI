-- Expand first: apply after the base schema and access-hardening.sql.
-- Adds an RPC without removing the legacy web endpoint. No existing rows are rewritten.
begin;
alter table public.solicitudes_pedido add column if not exists web_payload_hash text null;

create or replace function public.tali_submit_web_order(p_token uuid, p_payload jsonb)
returns uuid
language plpgsql
security definer
set search_path = pg_catalog, public
as $$
declare
    business uuid := public.tali_configured_negocio_id();
    request_id uuid;
    previous_hash text;
    payload_hash text;
    line jsonb;
    product public.productos%rowtype;
    quantity integer;
    total_quantity integer := 0;
    summary text := '';
begin
    if p_token is null or p_payload is null or jsonb_typeof(p_payload) <> 'object'
        or octet_length(p_payload::text) > 65536 then
        raise exception 'INVALID_WEB_REQUEST' using errcode = '22023';
    end if;
    if length(btrim(coalesce(p_payload->>'customer_name', ''))) not between 1 and 120
        or length(btrim(coalesce(p_payload->>'phone', ''))) not between 5 and 40
        or length(coalesce(p_payload->>'email', '')) > 254
        or length(coalesce(p_payload->>'notes', '')) > 2000
        or jsonb_typeof(p_payload->'items') is distinct from 'array' then
        raise exception 'INVALID_CUSTOMER_OR_CART' using errcode = '22023';
    end if;
    if jsonb_array_length(p_payload->'items') not between 1 and 50 then
        raise exception 'INVALID_CART_SIZE' using errcode = '22023';
    end if;
    payload_hash := encode(sha256(convert_to(p_payload::text, 'UTF8')), 'hex');
    perform pg_advisory_xact_lock(hashtextextended(p_token::text, 0));
    select id, web_payload_hash into request_id, previous_hash
    from public.solicitudes_pedido where public_request_token = p_token::text;
    if found then
        if previous_hash is distinct from payload_hash then
            raise exception 'REQUEST_TOKEN_CONFLICT' using errcode = '22023';
        end if;
        return request_id;
    end if;

    -- Lock active catalog rows until both header and lines have committed.
    for line in select value from jsonb_array_elements(p_payload->'items') loop
        if jsonb_typeof(line) <> 'object' or coalesce(line->>'quantity', '') !~ '^[0-9]{1,2}$'
            or length(coalesce(line->>'personalization', '')) > 1000 then
            raise exception 'INVALID_CART_LINE' using errcode = '22023';
        end if;
        quantity := (line->>'quantity')::integer;
        if quantity not between 1 and 99 then
            raise exception 'INVALID_QUANTITY' using errcode = '22023';
        end if;
        select * into product from public.productos
        where id = (line->>'product_id')::uuid and negocio_id = business and activo and deleted_at is null
        for share;
        if not found or product.precio_sugerido < 0 then
            raise exception 'PRODUCT_UNAVAILABLE' using errcode = '22023';
        end if;
        total_quantity := total_quantity + quantity;
        summary := summary || case when summary = '' then '' else '; ' end || product.nombre || ' x' || quantity;
    end loop;
    request_id := gen_random_uuid();
    insert into public.solicitudes_pedido
        (id, negocio_id, public_request_token, cliente_nombre, cliente_telefono, cliente_email,
         producto_solicitado, cantidad, notas_cliente, estado, web_payload_hash)
    values (request_id, business, p_token::text, btrim(p_payload->>'customer_name'), btrim(p_payload->>'phone'),
        btrim(coalesce(p_payload->>'email', '')), summary, total_quantity, btrim(coalesce(p_payload->>'notes', '')),
        'Pendiente', payload_hash);
    for line in select value from jsonb_array_elements(p_payload->'items') loop
        insert into public.solicitud_pedido_items
            (negocio_id, solicitud_pedido_id, producto_id, cantidad, personalizacion, precio_unitario)
        select business, request_id, p.id, (line->>'quantity')::integer,
            btrim(coalesce(line->>'personalization', '')), p.precio_sugerido
        from public.productos p where p.id = (line->>'product_id')::uuid and p.negocio_id = business;
    end loop;
    return request_id;
end;
$$;
revoke all on function public.tali_submit_web_order(uuid, jsonb) from public;
grant execute on function public.tali_submit_web_order(uuid, jsonb) to anon, authenticated;
notify pgrst, 'reload schema';
commit;

-- TALI combined unpublished delete/cancel + operational accounts-payable update.
-- Apply once in the target Supabase SQL Editor after the existing base schema.
-- No existing obligations, movements, suppliers or stock are inferred/converted.
begin;

do $$ begin
    if to_regprocedure('public.tali_authenticated_private_access(uuid)') is null then
        raise exception 'Apply the existing TALI authenticated base schema/policies first.';
    end if;
end $$;

alter table public.movimientos_financieros add column if not exists estado text not null default 'Activo';
alter table public.movimientos_financieros add column if not exists cuenta_por_pagar_id uuid null;

create table if not exists public.proveedores (
    id uuid primary key default gen_random_uuid(),
    negocio_id uuid not null references public.negocios(id),
    local_id integer null,
    nombre text not null check (btrim(nombre) <> ''),
    telefono text not null default '', notas text not null default '', activo boolean not null default true,
    updated_at timestamptz not null default now(), deleted_at timestamptz null,
    unique (negocio_id, id)
);
create table if not exists public.cuentas_por_pagar (
    id uuid primary key default gen_random_uuid(),
    negocio_id uuid not null references public.negocios(id),
    local_id integer null,
    proveedor_id uuid not null,
    referencia text not null default '', concepto text not null check (btrim(concepto) <> ''),
    categoria text not null default 'Insumos', fecha date not null default current_date,
    fecha_vencimiento date not null default current_date,
    total numeric(12,2) not null check (total > 0),
    estado text not null default 'Activa' check (estado in ('Activa', 'Cancelada')),
    notas text not null default '', updated_at timestamptz not null default now(), deleted_at timestamptz null,
    check (fecha_vencimiento >= fecha), unique (negocio_id, id),
    foreign key (negocio_id, proveedor_id) references public.proveedores(negocio_id, id)
);
-- local_id is device-local metadata, NOT a unique business identity for these new domains.
create index if not exists idx_proveedores_uuid_sync on public.proveedores(negocio_id, updated_at, id);
create index if not exists idx_cuentas_por_pagar_uuid_sync on public.cuentas_por_pagar(negocio_id, updated_at, id);
create unique index if not exists idx_payable_supplier_reference on public.cuentas_por_pagar(negocio_id, proveedor_id, lower(btrim(referencia)))
    where deleted_at is null and estado <> 'Cancelada' and btrim(referencia) <> '';
create index if not exists idx_payable_payments on public.movimientos_financieros(negocio_id, cuenta_por_pagar_id);

do $$ begin
    if not exists (select 1 from pg_constraint where conname = 'tali_movement_payable_same_business' and conrelid = 'public.movimientos_financieros'::regclass) then
        alter table public.movimientos_financieros add constraint tali_movement_payable_same_business
            foreign key (negocio_id, cuenta_por_pagar_id) references public.cuentas_por_pagar(negocio_id, id);
    end if;
end $$;

alter table public.proveedores enable row level security;
alter table public.cuentas_por_pagar enable row level security;
revoke all on public.proveedores, public.cuentas_por_pagar from public, anon, authenticated;
grant select, insert, update on public.proveedores, public.cuentas_por_pagar to authenticated;
drop policy if exists tali_private_select_proveedores on public.proveedores;
drop policy if exists tali_private_insert_proveedores on public.proveedores;
drop policy if exists tali_private_update_proveedores on public.proveedores;
create policy tali_private_select_proveedores on public.proveedores for select to authenticated using (public.tali_authenticated_private_access(negocio_id));
create policy tali_private_insert_proveedores on public.proveedores for insert to authenticated with check (public.tali_authenticated_private_access(negocio_id));
create policy tali_private_update_proveedores on public.proveedores for update to authenticated using (public.tali_authenticated_private_access(negocio_id)) with check (public.tali_authenticated_private_access(negocio_id));
drop policy if exists tali_private_select_cuentas_por_pagar on public.cuentas_por_pagar;
drop policy if exists tali_private_insert_cuentas_por_pagar on public.cuentas_por_pagar;
drop policy if exists tali_private_update_cuentas_por_pagar on public.cuentas_por_pagar;
create policy tali_private_select_cuentas_por_pagar on public.cuentas_por_pagar for select to authenticated using (public.tali_authenticated_private_access(negocio_id));
create policy tali_private_insert_cuentas_por_pagar on public.cuentas_por_pagar for insert to authenticated with check (public.tali_authenticated_private_access(negocio_id));
create policy tali_private_update_cuentas_por_pagar on public.cuentas_por_pagar for update to authenticated using (public.tali_authenticated_private_access(negocio_id)) with check (public.tali_authenticated_private_access(negocio_id));

create or replace function public.tali_guard_supplier_history() returns trigger
language plpgsql set search_path = public as $$
begin
    if tg_op = 'DELETE' or (tg_op = 'UPDATE' and new.deleted_at is not null) then
        if exists (select 1 from cuentas_por_pagar where negocio_id = old.negocio_id and proveedor_id = old.id) then
            raise exception using errcode = '23514', message = 'AP_SUPPLIER_HISTORY: deactivate the supplier instead of deleting linked history.';
        end if;
    end if;
    if tg_op = 'DELETE' then return old; end if;
    if tg_op = 'UPDATE' then
        if new.negocio_id <> old.negocio_id or new.id <> old.id then raise exception 'AP_IDENTITY_IMMUTABLE'; end if;
        if old.deleted_at is not null then new.deleted_at := old.deleted_at; new.activo := false; end if;
    end if;
    return new;
end $$;

create or replace function public.tali_guard_payable() returns trigger
language plpgsql set search_path = public as $$
declare supplier public.proveedores%rowtype; existing public.cuentas_por_pagar%rowtype;
    paid numeric; earliest_payment date; history boolean;
begin
    if tg_op = 'DELETE' then
        if exists (select 1 from movimientos_financieros where negocio_id = old.negocio_id and cuenta_por_pagar_id = old.id) then raise exception 'AP_ACCOUNT_HISTORY'; end if;
        return old;
    end if;
    -- BEFORE INSERT also runs for upsert. Lock an existing parent before validating it,
    -- and distinguish an actual creation from editing an existing inactive supplier's account.
    select * into existing from cuentas_por_pagar where id = new.id for update;
    if found and existing.negocio_id <> new.negocio_id then raise exception 'AP_IDENTITY_IMMUTABLE'; end if;
    -- Account row updates already hold the same lock used by payment admission.
    select * into supplier from proveedores where negocio_id = new.negocio_id and id = new.proveedor_id for update;
    if not found or supplier.deleted_at is not null then raise exception 'AP_SUPPLIER_NOT_AVAILABLE'; end if;
    if (existing.id is null or new.proveedor_id is distinct from existing.proveedor_id) and not supplier.activo then raise exception 'AP_SUPPLIER_INACTIVE'; end if;
    select exists (select 1 from movimientos_financieros where negocio_id = new.negocio_id and cuenta_por_pagar_id = new.id) into history;
    select coalesce(sum(monto), 0), min(fecha) into paid, earliest_payment from movimientos_financieros
        where negocio_id = new.negocio_id and cuenta_por_pagar_id = new.id and deleted_at is null and estado = 'Activo' and tipo = 'Egreso';
    if new.total < paid then raise exception using errcode = '23514', message = 'AP_TOTAL_BELOW_PAYMENTS: refresh payment history before changing the total.'; end if;
    if earliest_payment is not null and new.fecha > earliest_payment then raise exception 'AP_DOCUMENT_AFTER_PAYMENT'; end if;
    if new.deleted_at is not null and history then raise exception 'AP_ACCOUNT_HISTORY: cancel the unpaid remainder, do not delete payments.'; end if;
    if tg_op = 'UPDATE' then
        if new.negocio_id <> old.negocio_id or new.id <> old.id then raise exception 'AP_IDENTITY_IMMUTABLE'; end if;
        if new.proveedor_id <> old.proveedor_id and history then raise exception 'AP_PAID_SUPPLIER_IMMUTABLE'; end if;
        if old.deleted_at is not null then new.deleted_at := old.deleted_at; end if;
        if old.estado = 'Cancelada' then new.estado := 'Cancelada'; end if;
    end if;
    return new;
end $$;

create or replace function public.tali_guard_payable_payment() returns trigger
language plpgsql set search_path = public as $$
declare existing public.movimientos_financieros%rowtype; account public.cuentas_por_pagar%rowtype;
    other_paid numeric; previous_active boolean := false; next_active boolean;
begin
    if tg_op = 'DELETE' then
        if old.cuenta_por_pagar_id is not null then raise exception 'AP_PAYMENT_HISTORY: void the erroneous payment, do not delete it.'; end if;
        return old;
    end if;
    if tg_op = 'UPDATE' and (new.id <> old.id or new.negocio_id <> old.negocio_id) then
        raise exception 'AP_IDENTITY_IMMUTABLE';
    end if;
    -- BEFORE INSERT also runs on PostgREST upsert before conflict resolution.
    -- Match globally unique identity first, so a cross-business rebind cannot hide its old link.
    select * into existing from movimientos_financieros where id = new.id;
    if found and existing.negocio_id <> new.negocio_id then raise exception 'AP_IDENTITY_IMMUTABLE'; end if;
    if found and existing.cuenta_por_pagar_id is not null then
        -- Older APKs omit AP fields. Preserve the relationship instead of unlinking real cash.
        new.cuenta_por_pagar_id := coalesce(new.cuenta_por_pagar_id, existing.cuenta_por_pagar_id);
        if new.cuenta_por_pagar_id <> existing.cuenta_por_pagar_id or new.negocio_id <> existing.negocio_id or
            new.monto <> existing.monto or new.tipo <> existing.tipo or new.fecha <> existing.fecha then raise exception 'AP_PAYMENT_IMMUTABLE: void an error and register its correction separately.'; end if;
        if existing.estado = 'Cancelado' then new.estado := 'Cancelado'; end if;
        if existing.deleted_at is not null then new.deleted_at := existing.deleted_at; end if;
        previous_active := existing.estado = 'Activo' and existing.deleted_at is null;
    elsif found and new.cuenta_por_pagar_id is not null then
        raise exception 'AP_NO_HISTORICAL_EXPENSE_CONVERSION';
    end if;
    if new.cuenta_por_pagar_id is null then return new; end if;
    -- Includes new linked inserts and legacy upserts after restoring their existing AP link.
    if new.deleted_at is not null then
        raise exception using errcode = '23514', message = 'AP_PAYMENT_HISTORY: linked payments cannot be deleted; void an erroneous record with estado=Cancelado and deleted_at=null.';
    end if;
    new.local_id := null; -- UUID is canonical; device local IDs may collide.
    if new.tipo <> 'Egreso' or new.pedido_id is not null or new.monto <= 0 or new.estado not in ('Activo', 'Cancelado') then raise exception 'AP_INVALID_PAYMENT'; end if;
    select * into account from cuentas_por_pagar where negocio_id = new.negocio_id and id = new.cuenta_por_pagar_id for update;
    if not found then raise exception 'AP_ACCOUNT_NOT_AVAILABLE'; end if;
    next_active := new.estado = 'Activo' and new.deleted_at is null;
    if next_active then
        if not previous_active and (account.deleted_at is not null or account.estado = 'Cancelada') then raise exception 'AP_ACCOUNT_CLOSED'; end if;
        if new.fecha < account.fecha or new.fecha > current_date then raise exception 'AP_INVALID_PAYMENT_DATE'; end if;
        select coalesce(sum(monto), 0) into other_paid from movimientos_financieros
            where negocio_id = new.negocio_id and cuenta_por_pagar_id = new.cuenta_por_pagar_id and id <> new.id
                and deleted_at is null and estado = 'Activo' and tipo = 'Egreso';
        if other_paid + new.monto > account.total then
            raise exception using errcode = '23514', message = 'AP_PAYMENT_CONFLICT: another device already paid this balance. Refresh history; retain and reconcile the pending local payment.';
        end if;
    end if;
    return new;
end $$;

drop trigger if exists tali_guard_supplier_history on public.proveedores;
create trigger tali_guard_supplier_history before update or delete on public.proveedores for each row execute function public.tali_guard_supplier_history();
drop trigger if exists tali_guard_payable on public.cuentas_por_pagar;
create trigger tali_guard_payable before insert or update or delete on public.cuentas_por_pagar for each row execute function public.tali_guard_payable();
drop trigger if exists tali_guard_payable_payment on public.movimientos_financieros;
create trigger tali_guard_payable_payment before insert or update or delete on public.movimientos_financieros for each row execute function public.tali_guard_payable_payment();

notify pgrst, 'reload schema';
commit;

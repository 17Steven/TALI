-- TALI Supabase/Postgres production schema template.
-- Run this in the Supabase SQL editor. Client apps use the publishable/anon key only as apikey.
-- Private mobile sync also requires a Supabase Auth session access token as Bearer.
-- Never put service_role in Android or the browser.

create extension if not exists pgcrypto;

create table if not exists negocios (
    id uuid primary key default gen_random_uuid(),
    nombre text not null default 'TALI',
    duena text not null default 'Tali',
    moneda text not null default 'COP',
    updated_at timestamptz not null default now(),
    deleted_at timestamptz null
);

create table if not exists usuarios (
    id uuid primary key default gen_random_uuid(),
    negocio_id uuid not null references negocios(id) on delete cascade,
    local_id integer null,
    nombre text not null default 'Tali',
    rol text not null default 'Dueña',
    email text null,
    updated_at timestamptz not null default now(),
    deleted_at timestamptz null,
    unique (negocio_id, local_id)
);

create table if not exists productos (
    id uuid primary key default gen_random_uuid(),
    negocio_id uuid not null references negocios(id) on delete cascade,
    local_id integer null,
    nombre text not null,
    categoria text not null default 'mediana',
    costo_produccion numeric(12,2) not null default 0,
    precio_sugerido numeric(12,2) not null default 0,
    precio_mayorista numeric(12,2) not null default 0,
    foto_url text not null default '',
    activo boolean not null default true,
    updated_at timestamptz not null default now(),
    deleted_at timestamptz null,
    unique (negocio_id, local_id)
);

create table if not exists clientes (
    id uuid primary key default gen_random_uuid(),
    negocio_id uuid not null references negocios(id) on delete cascade,
    local_id integer null,
    nombre text not null,
    telefono text not null default '',
    notas text not null default '',
    fecha_alta date not null default current_date,
    updated_at timestamptz not null default now(),
    deleted_at timestamptz null,
    unique (negocio_id, local_id)
);

create table if not exists presupuestos (
    id uuid primary key default gen_random_uuid(),
    negocio_id uuid not null references negocios(id) on delete cascade,
    local_id integer null,
    cliente_id uuid null references clientes(id),
    cliente_local_id integer null,
    fecha date not null default current_date,
    estado text not null default 'Borrador',
    tipo_venta text not null default 'Detal',
    total numeric(12,2) not null default 0,
    margen_estimado numeric(12,2) not null default 0,
    descuento numeric(12,2) not null default 0,
    notas text not null default '',
    updated_at timestamptz not null default now(),
    deleted_at timestamptz null,
    unique (negocio_id, local_id)
);

create table if not exists presupuesto_items (
    id uuid primary key default gen_random_uuid(),
    negocio_id uuid not null references negocios(id) on delete cascade,
    presupuesto_id uuid not null references presupuestos(id) on delete cascade,
    producto_id uuid null references productos(id),
    producto_local_id integer null,
    cantidad integer not null default 1,
    personalizacion text not null default '',
    precio_unitario numeric(12,2) not null default 0,
    updated_at timestamptz not null default now(),
    deleted_at timestamptz null
);

create table if not exists pedidos (
    id uuid primary key default gen_random_uuid(),
    negocio_id uuid not null references negocios(id) on delete cascade,
    local_id integer null,
    presupuesto_id uuid null references presupuestos(id),
    presupuesto_local_id integer null,
    cliente_id uuid null references clientes(id),
    cliente_local_id integer null,
    fecha_creacion date not null default current_date,
    fecha_compromiso date not null default current_date,
    estado text not null default 'Confirmado',
    tipo_venta text not null default 'Detal',
    total numeric(12,2) not null default 0,
    anticipo numeric(12,2) not null default 0,
    saldo_pendiente numeric(12,2) not null default 0,
    descuento numeric(12,2) not null default 0,
    updated_at timestamptz not null default now(),
    deleted_at timestamptz null,
    unique (negocio_id, local_id)
);

create table if not exists pedido_items (
    id uuid primary key default gen_random_uuid(),
    negocio_id uuid not null references negocios(id) on delete cascade,
    pedido_id uuid not null references pedidos(id) on delete cascade,
    producto_id uuid null references productos(id),
    producto_local_id integer null,
    cantidad integer not null default 1,
    personalizacion text not null default '',
    precio_unitario numeric(12,2) not null default 0,
    costo_unitario numeric(12,2) not null default 0,
    updated_at timestamptz not null default now(),
    deleted_at timestamptz null
);

create table if not exists solicitudes_pedido (
    id uuid primary key default gen_random_uuid(),
    negocio_id uuid not null references negocios(id) on delete cascade,
    local_id integer null,
    public_request_token text not null default encode(gen_random_bytes(16), 'hex'),
    cliente_nombre text not null,
    cliente_telefono text not null default '',
    cliente_email text not null default '',
    producto_solicitado text not null,
    personalizacion text not null default '',
    cantidad integer not null default 1 check (cantidad > 0),
    estado text not null default 'Pendiente'
        check (estado in ('Pendiente', 'Aprobada', 'Rechazada', 'Convertida')),
    notas_cliente text not null default '',
    notas_gestion text not null default '',
    pedido_convertido_id uuid null references pedidos(id),
    pedido_convertido_local_id integer null,
    fecha_solicitud timestamptz not null default now(),
    updated_at timestamptz not null default now(),
    deleted_at timestamptz null,
    unique (negocio_id, local_id),
    unique (public_request_token)
);

create table if not exists solicitud_pedido_items (
    id uuid primary key default gen_random_uuid(),
    negocio_id uuid not null references negocios(id) on delete cascade,
    solicitud_pedido_id uuid not null references solicitudes_pedido(id) on delete cascade,
    producto_id uuid not null references productos(id),
    producto_local_id integer null,
    cantidad integer not null default 1 check (cantidad > 0),
    personalizacion text not null default '',
    precio_unitario numeric(12,2) not null default 0,
    updated_at timestamptz not null default now(),
    deleted_at timestamptz null
);

create table if not exists movimientos_financieros (
    id uuid primary key default gen_random_uuid(),
    negocio_id uuid not null references negocios(id) on delete cascade,
    local_id integer null,
    tipo text not null default 'Ingreso',
    estado text not null default 'Activo',
    categoria text not null default 'Venta',
    monto numeric(12,2) not null default 0,
    fecha date not null default current_date,
    pedido_id uuid null references pedidos(id),
    pedido_local_id integer null,
    descripcion text not null default '',
    updated_at timestamptz not null default now(),
    deleted_at timestamptz null,
    unique (negocio_id, local_id)
);

create index if not exists idx_usuarios_email on usuarios (negocio_id, lower(email)) where deleted_at is null and email is not null;
create index if not exists idx_productos_sync on productos (negocio_id, updated_at) where deleted_at is null;
create index if not exists idx_clientes_sync on clientes (negocio_id, updated_at) where deleted_at is null;
create index if not exists idx_presupuestos_sync on presupuestos (negocio_id, updated_at) where deleted_at is null;
create index if not exists idx_presupuesto_items_sync on presupuesto_items (negocio_id, presupuesto_id) where deleted_at is null;
create index if not exists idx_pedidos_sync on pedidos (negocio_id, updated_at) where deleted_at is null;
create index if not exists idx_pedido_items_sync on pedido_items (negocio_id, pedido_id) where deleted_at is null;
create index if not exists idx_movimientos_sync on movimientos_financieros (negocio_id, updated_at) where deleted_at is null;
create index if not exists idx_solicitudes_pedido_sync on solicitudes_pedido (negocio_id, updated_at) where deleted_at is null;
create index if not exists idx_solicitud_pedido_items_sync on solicitud_pedido_items (negocio_id, solicitud_pedido_id) where deleted_at is null;

insert into negocios (id, nombre, duena, moneda)
values ('123966e7-dfb6-471e-9f75-308d5bdae073'::uuid, 'TALI', 'Tali', 'COP')
on conflict (id) do nothing;

create or replace function public.tali_configured_negocio_id()
returns uuid
language sql
stable
as $$
    select '123966e7-dfb6-471e-9f75-308d5bdae073'::uuid;
$$;

create or replace function public.tali_authenticated_private_access(row_negocio_id uuid)
returns boolean
language sql
stable
security definer
set search_path = public
as $$
    select auth.role() = 'authenticated'
        and row_negocio_id = public.tali_configured_negocio_id()
        and coalesce(auth.jwt() ->> 'email', '') <> ''
        and exists (
            select 1
            from public.usuarios u
            where u.negocio_id = row_negocio_id
              and u.deleted_at is null
              and lower(u.email) = lower(auth.jwt() ->> 'email')
        );
$$;

create or replace function public.tali_public_request_item_allowed(row_negocio_id uuid, request_id uuid, product_id uuid)
returns boolean
language sql
stable
security definer
set search_path = public
as $$
    select row_negocio_id = public.tali_configured_negocio_id()
        and exists (
            select 1
            from public.solicitudes_pedido s
            where s.id = request_id
              and s.negocio_id = row_negocio_id
              and s.estado = 'Pendiente'
              and s.deleted_at is null
        )
        and exists (
            select 1
            from public.productos p
            where p.id = product_id
              and p.negocio_id = row_negocio_id
              and p.activo = true
              and p.deleted_at is null
        );
$$;

revoke all on function public.tali_authenticated_private_access(uuid) from public;
revoke all on function public.tali_public_request_item_allowed(uuid, uuid, uuid) from public;
grant execute on function public.tali_configured_negocio_id() to anon, authenticated;
grant execute on function public.tali_authenticated_private_access(uuid) to authenticated;
grant execute on function public.tali_public_request_item_allowed(uuid, uuid, uuid) to anon;

alter table negocios enable row level security;
alter table usuarios enable row level security;
alter table productos enable row level security;
alter table clientes enable row level security;
alter table presupuestos enable row level security;
alter table presupuesto_items enable row level security;
alter table pedidos enable row level security;
alter table pedido_items enable row level security;
alter table solicitudes_pedido enable row level security;
alter table solicitud_pedido_items enable row level security;
alter table movimientos_financieros enable row level security;

grant usage on schema public to anon, authenticated;

revoke all on negocios from anon, authenticated;
revoke all on usuarios from anon, authenticated;
revoke all on productos from anon, authenticated;
revoke all on clientes from anon, authenticated;
revoke all on presupuestos from anon, authenticated;
revoke all on presupuesto_items from anon, authenticated;
revoke all on pedidos from anon, authenticated;
revoke all on pedido_items from anon, authenticated;
revoke all on solicitudes_pedido from anon, authenticated;
revoke all on solicitud_pedido_items from anon, authenticated;
revoke all on movimientos_financieros from anon, authenticated;

grant select (id, negocio_id, nombre, categoria, precio_sugerido, precio_mayorista, foto_url, activo, deleted_at) on productos to anon;
grant insert on solicitudes_pedido to anon;
grant insert on solicitud_pedido_items to anon;

grant select, insert, update on negocios to authenticated;
grant select, insert, update on usuarios to authenticated;
grant select, insert, update on productos to authenticated;
grant select, insert, update on clientes to authenticated;
grant select, insert, update on presupuestos to authenticated;
grant select, insert, update on presupuesto_items to authenticated;
grant select, insert, update on pedidos to authenticated;
grant select, insert, update on pedido_items to authenticated;
grant select, insert, update on solicitudes_pedido to authenticated;
grant select, insert, update on solicitud_pedido_items to authenticated;
grant select, insert, update on movimientos_financieros to authenticated;

drop policy if exists "tali_catalog_read_products" on productos;
drop policy if exists "tali_app_upsert_products" on productos;
drop policy if exists "tali_private_select_negocios" on negocios;
drop policy if exists "tali_private_insert_negocios" on negocios;
drop policy if exists "tali_private_update_negocios" on negocios;
drop policy if exists "tali_private_select_usuarios_self" on usuarios;
drop policy if exists "tali_private_insert_usuarios_self" on usuarios;
drop policy if exists "tali_private_update_usuarios_self" on usuarios;
drop policy if exists "tali_private_select_productos" on productos;
drop policy if exists "tali_private_insert_productos" on productos;
drop policy if exists "tali_private_update_productos" on productos;
drop policy if exists "tali_private_select_clientes" on clientes;
drop policy if exists "tali_private_insert_clientes" on clientes;
drop policy if exists "tali_private_update_clientes" on clientes;
drop policy if exists "tali_private_select_presupuestos" on presupuestos;
drop policy if exists "tali_private_insert_presupuestos" on presupuestos;
drop policy if exists "tali_private_update_presupuestos" on presupuestos;
drop policy if exists "tali_private_select_presupuesto_items" on presupuesto_items;
drop policy if exists "tali_private_insert_presupuesto_items" on presupuesto_items;
drop policy if exists "tali_private_update_presupuesto_items" on presupuesto_items;
drop policy if exists "tali_private_select_pedidos" on pedidos;
drop policy if exists "tali_private_insert_pedidos" on pedidos;
drop policy if exists "tali_private_update_pedidos" on pedidos;
drop policy if exists "tali_private_select_pedido_items" on pedido_items;
drop policy if exists "tali_private_insert_pedido_items" on pedido_items;
drop policy if exists "tali_private_update_pedido_items" on pedido_items;
drop policy if exists "tali_web_create_requests" on solicitudes_pedido;
drop policy if exists "tali_web_read_requests" on solicitudes_pedido;
drop policy if exists "tali_web_read_own_request_token" on solicitudes_pedido;
drop policy if exists "tali_private_select_solicitudes_pedido" on solicitudes_pedido;
drop policy if exists "tali_private_insert_solicitudes_pedido" on solicitudes_pedido;
drop policy if exists "tali_private_update_solicitudes_pedido" on solicitudes_pedido;
drop policy if exists "tali_web_create_request_items" on solicitud_pedido_items;
drop policy if exists "tali_web_read_request_items" on solicitud_pedido_items;
drop policy if exists "tali_private_select_solicitud_pedido_items" on solicitud_pedido_items;
drop policy if exists "tali_private_insert_solicitud_pedido_items" on solicitud_pedido_items;
drop policy if exists "tali_private_update_solicitud_pedido_items" on solicitud_pedido_items;
drop policy if exists "tali_private_select_movimientos_financieros" on movimientos_financieros;
drop policy if exists "tali_private_insert_movimientos_financieros" on movimientos_financieros;
drop policy if exists "tali_private_update_movimientos_financieros" on movimientos_financieros;

create policy "tali_catalog_read_products"
on productos
for select
to anon
using (
    negocio_id = public.tali_configured_negocio_id()
    and activo = true
    and deleted_at is null
);

create policy "tali_web_create_requests"
on solicitudes_pedido
for insert
to anon
with check (
    negocio_id = public.tali_configured_negocio_id()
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
    and deleted_at is null
);

create policy "tali_private_select_negocios"
on negocios
for select
to authenticated
using (id = public.tali_configured_negocio_id() and public.tali_authenticated_private_access(id));

create policy "tali_private_insert_negocios"
on negocios
for insert
to authenticated
with check (id = public.tali_configured_negocio_id() and auth.role() = 'authenticated');

create policy "tali_private_update_negocios"
on negocios
for update
to authenticated
using (id = public.tali_configured_negocio_id() and public.tali_authenticated_private_access(id))
with check (id = public.tali_configured_negocio_id() and public.tali_authenticated_private_access(id));

create policy "tali_private_select_usuarios_self"
on usuarios
for select
to authenticated
using (
    negocio_id = public.tali_configured_negocio_id()
    and auth.role() = 'authenticated'
    and coalesce(auth.jwt() ->> 'email', '') <> ''
    and lower(email) = lower(auth.jwt() ->> 'email')
);

create policy "tali_private_insert_usuarios_self"
on usuarios
for insert
to authenticated
with check (
    negocio_id = public.tali_configured_negocio_id()
    and auth.role() = 'authenticated'
    and public.tali_authenticated_private_access(negocio_id)
    and coalesce(auth.jwt() ->> 'email', '') <> ''
    and lower(email) = lower(auth.jwt() ->> 'email')
);

create policy "tali_private_update_usuarios_self"
on usuarios
for update
to authenticated
using (
    negocio_id = public.tali_configured_negocio_id()
    and auth.role() = 'authenticated'
    and coalesce(auth.jwt() ->> 'email', '') <> ''
    and lower(email) = lower(auth.jwt() ->> 'email')
)
with check (
    negocio_id = public.tali_configured_negocio_id()
    and auth.role() = 'authenticated'
    and coalesce(auth.jwt() ->> 'email', '') <> ''
    and lower(email) = lower(auth.jwt() ->> 'email')
);

create policy "tali_private_select_productos" on productos for select to authenticated using (public.tali_authenticated_private_access(negocio_id));
create policy "tali_private_insert_productos" on productos for insert to authenticated with check (public.tali_authenticated_private_access(negocio_id));
create policy "tali_private_update_productos" on productos for update to authenticated using (public.tali_authenticated_private_access(negocio_id)) with check (public.tali_authenticated_private_access(negocio_id));

create policy "tali_private_select_clientes" on clientes for select to authenticated using (public.tali_authenticated_private_access(negocio_id));
create policy "tali_private_insert_clientes" on clientes for insert to authenticated with check (public.tali_authenticated_private_access(negocio_id));
create policy "tali_private_update_clientes" on clientes for update to authenticated using (public.tali_authenticated_private_access(negocio_id)) with check (public.tali_authenticated_private_access(negocio_id));

create policy "tali_private_select_presupuestos" on presupuestos for select to authenticated using (public.tali_authenticated_private_access(negocio_id));
create policy "tali_private_insert_presupuestos" on presupuestos for insert to authenticated with check (public.tali_authenticated_private_access(negocio_id));
create policy "tali_private_update_presupuestos" on presupuestos for update to authenticated using (public.tali_authenticated_private_access(negocio_id)) with check (public.tali_authenticated_private_access(negocio_id));

create policy "tali_private_select_presupuesto_items" on presupuesto_items for select to authenticated using (public.tali_authenticated_private_access(negocio_id));
create policy "tali_private_insert_presupuesto_items" on presupuesto_items for insert to authenticated with check (public.tali_authenticated_private_access(negocio_id));
create policy "tali_private_update_presupuesto_items" on presupuesto_items for update to authenticated using (public.tali_authenticated_private_access(negocio_id)) with check (public.tali_authenticated_private_access(negocio_id));

create policy "tali_private_select_pedidos" on pedidos for select to authenticated using (public.tali_authenticated_private_access(negocio_id));
create policy "tali_private_insert_pedidos" on pedidos for insert to authenticated with check (public.tali_authenticated_private_access(negocio_id));
create policy "tali_private_update_pedidos" on pedidos for update to authenticated using (public.tali_authenticated_private_access(negocio_id)) with check (public.tali_authenticated_private_access(negocio_id));

create policy "tali_private_select_pedido_items" on pedido_items for select to authenticated using (public.tali_authenticated_private_access(negocio_id));
create policy "tali_private_insert_pedido_items" on pedido_items for insert to authenticated with check (public.tali_authenticated_private_access(negocio_id));
create policy "tali_private_update_pedido_items" on pedido_items for update to authenticated using (public.tali_authenticated_private_access(negocio_id)) with check (public.tali_authenticated_private_access(negocio_id));

create policy "tali_private_select_solicitudes_pedido" on solicitudes_pedido for select to authenticated using (public.tali_authenticated_private_access(negocio_id));
create policy "tali_private_insert_solicitudes_pedido" on solicitudes_pedido for insert to authenticated with check (public.tali_authenticated_private_access(negocio_id));
create policy "tali_private_update_solicitudes_pedido" on solicitudes_pedido for update to authenticated using (public.tali_authenticated_private_access(negocio_id)) with check (public.tali_authenticated_private_access(negocio_id));

create policy "tali_private_select_solicitud_pedido_items" on solicitud_pedido_items for select to authenticated using (public.tali_authenticated_private_access(negocio_id));
create policy "tali_private_insert_solicitud_pedido_items" on solicitud_pedido_items for insert to authenticated with check (public.tali_authenticated_private_access(negocio_id));
create policy "tali_private_update_solicitud_pedido_items" on solicitud_pedido_items for update to authenticated using (public.tali_authenticated_private_access(negocio_id)) with check (public.tali_authenticated_private_access(negocio_id));

create policy "tali_private_select_movimientos_financieros" on movimientos_financieros for select to authenticated using (public.tali_authenticated_private_access(negocio_id));
create policy "tali_private_insert_movimientos_financieros" on movimientos_financieros for insert to authenticated with check (public.tali_authenticated_private_access(negocio_id));
create policy "tali_private_update_movimientos_financieros" on movimientos_financieros for update to authenticated using (public.tali_authenticated_private_access(negocio_id)) with check (public.tali_authenticated_private_access(negocio_id));

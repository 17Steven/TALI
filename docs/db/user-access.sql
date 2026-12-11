-- Apply first in the TEST project. Never grant roles from public.usuarios.
begin;
create table if not exists public.app_memberships (
 id uuid primary key default gen_random_uuid(),
 negocio_id uuid not null references public.negocios(id),
 auth_user_id uuid not null references auth.users(id),
 nombre text not null check (length(btrim(nombre)) between 1 and 120),
 email text not null,
 role text not null check (role in ('admin','operator','viewer')),
 active boolean not null default true,
 created_at timestamptz not null default now(),
 unique (negocio_id,auth_user_id), unique (negocio_id,email)
);
create table if not exists public.access_audit (
 id bigint generated always as identity primary key,
 negocio_id uuid not null references public.negocios(id),
 actor_id uuid not null, target_id uuid not null,
 action text not null, role text not null, active boolean not null,
 created_at timestamptz not null default now()
);
alter table public.app_memberships enable row level security;
alter table public.access_audit enable row level security;
revoke all on public.app_memberships,public.access_audit from public,anon,authenticated;
grant all on public.app_memberships,public.access_audit to service_role;
grant usage,select on sequence public.access_audit_id_seq to service_role;

create or replace function public.tali_access_role(business uuid) returns text
language sql stable security definer set search_path=public as $$
 select role from public.app_memberships where negocio_id=business and auth_user_id=auth.uid() and active
 and business=public.tali_configured_negocio_id();
$$;
revoke all on function public.tali_access_role(uuid) from public,anon;
grant execute on function public.tali_access_role(uuid) to authenticated;
create or replace function public.tali_authenticated_private_access(row_negocio_id uuid) returns boolean
language sql stable security definer set search_path=public as $$
 select public.tali_access_role(row_negocio_id) is not null;
$$;
create or replace function public.tali_current_access(business uuid) returns jsonb
language sql stable security definer set search_path=public as $$
 select jsonb_build_object('role',public.tali_access_role(business));
$$;
revoke all on function public.tali_current_access(uuid) from public,anon;
grant execute on function public.tali_current_access(uuid) to authenticated;

-- Restrictive policies also constrain pre-existing permissive policies.
do $$ declare t text; begin
 foreach t in array array['negocios','usuarios','productos','clientes','presupuestos','presupuesto_items','pedidos','pedido_items','movimientos_financieros','solicitudes_pedido','solicitud_pedido_items','proveedores','cuentas_por_pagar'] loop
 execute format('drop policy if exists tali_role_insert on public.%I',t);
 execute format('drop policy if exists tali_role_update on public.%I',t);
 execute format('drop policy if exists tali_role_delete on public.%I',t);
 execute format('drop policy if exists tali_role_read on public.%I',t);
 execute format('create policy tali_role_read on public.%I as restrictive for select to authenticated using (public.tali_authenticated_private_access(%s))',t,case when t='negocios' then 'id' else 'negocio_id' end);
 execute format('create policy tali_role_insert on public.%I as restrictive for insert to authenticated with check (public.tali_access_role(%s) = any (%L::text[]))',t,case when t='negocios' then 'id' else 'negocio_id' end,case when t in ('negocios','usuarios') then '{admin}' else '{admin,operator}' end);
 execute format('create policy tali_role_update on public.%I as restrictive for update to authenticated using (public.tali_access_role(%s) = any (%L::text[])) with check (public.tali_access_role(%s) = any (%L::text[]))',t,case when t='negocios' then 'id' else 'negocio_id' end,case when t in ('negocios','usuarios') then '{admin}' else '{admin,operator}' end,case when t='negocios' then 'id' else 'negocio_id' end,case when t in ('negocios','usuarios') then '{admin}' else '{admin,operator}' end);
 execute format('create policy tali_role_delete on public.%I as restrictive for delete to authenticated using (false)',t);
 end loop;
end $$;

-- Server-only transaction: rechecks the actor under a per-business lock.
create or replace function public.tali_manage_access(business uuid, actor uuid, target uuid, display_name text, user_email text, new_role text, enabled boolean)
returns void language plpgsql security definer set search_path=public as $$
begin
 perform pg_advisory_xact_lock(hashtextextended(business::text,0));
 if business <> public.tali_configured_negocio_id() or not exists(select 1 from public.app_memberships where negocio_id=business and auth_user_id=actor and role='admin' and active) then raise exception 'Administrator required'; end if;
 if new_role not in ('admin','operator','viewer') or enabled is null then raise exception 'Invalid access'; end if;
 if target=actor and (not enabled or new_role<>'admin') then raise exception 'Cannot revoke own administrator access'; end if;
 if exists(select 1 from public.app_memberships where negocio_id=business and auth_user_id=target and active and role='admin') and (not enabled or new_role<>'admin') and (select count(*) from public.app_memberships where negocio_id=business and active and role='admin')<=1 then raise exception 'Last administrator'; end if;
 insert into public.app_memberships(negocio_id,auth_user_id,nombre,email,role,active)
 values(business,target,btrim(display_name),lower(btrim(user_email)),new_role,enabled)
 on conflict(negocio_id,auth_user_id) do update set role=excluded.role,active=excluded.active;
 insert into public.access_audit(negocio_id,actor_id,target_id,action,role,active) values(business,actor,target,'set-access',new_role,enabled);
end $$;
revoke all on function public.tali_manage_access(uuid,uuid,uuid,text,text,text,boolean) from public,anon,authenticated;
grant execute on function public.tali_manage_access(uuid,uuid,uuid,text,text,text,boolean) to service_role;
notify pgrst,'reload schema';
commit;
-- Bootstrap the first admin separately, by explicit auth.users UUID. No email/role auto-promotion.

-- Additive expansion. No commercial rows, RLS, or existing columns are changed.
begin;
alter table public.proveedores add column if not exists extra_json text not null default '';
alter table public.cuentas_por_pagar add column if not exists extra_json text not null default '';
alter table public.movimientos_financieros add column if not exists extra_json text not null default '';
-- Permit only explicit variable recurring placeholders to have no amount yet.
alter table public.cuentas_por_pagar drop constraint if exists cuentas_por_pagar_total_check;
alter table public.cuentas_por_pagar add constraint cuentas_por_pagar_total_check check (
    total > 0 or (total = 0 and extra_json <> '' and (extra_json::jsonb ->> 'Kind') = 'RecurringPeriod')
);
comment on column public.proveedores.extra_json is 'TALI finance v1: optional card or recurring-expense settings';
comment on column public.cuentas_por_pagar.extra_json is 'TALI finance v1: installment breakdown or recurring period';
comment on column public.movimientos_financieros.extra_json is 'TALI finance v1: direct-sale product snapshots';
-- Older APKs do not send extra_json. Preserve existing metadata on their upserts.
create or replace function public.tali_preserve_finance_details() returns trigger
language plpgsql set search_path = public as $$
declare saved text;
begin
    if new.extra_json = '' then
        execute format('select extra_json from public.%I where id = $1 and negocio_id = $2', tg_table_name)
            into saved using new.id, new.negocio_id;
        if saved is not null and saved <> '' then new.extra_json := saved; end if;
    end if;
    return new;
end $$;
drop trigger if exists tali_preserve_finance_details on public.proveedores;
create trigger tali_preserve_finance_details before insert or update on public.proveedores
for each row execute function public.tali_preserve_finance_details();
drop trigger if exists tali_preserve_finance_details on public.cuentas_por_pagar;
create trigger tali_preserve_finance_details before insert or update on public.cuentas_por_pagar
for each row execute function public.tali_preserve_finance_details();
drop trigger if exists tali_preserve_finance_details on public.movimientos_financieros;
create trigger tali_preserve_finance_details before insert or update on public.movimientos_financieros
for each row execute function public.tali_preserve_finance_details();
notify pgrst, 'reload schema';
commit;
-- Rollback: roll back the application to 1.18; retain these additive columns
-- so that snapshots remain available. Do not drop columns containing new records.

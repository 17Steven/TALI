-- Apply once in Supabase SQL Editor before syncing the cancellation update.
-- Additive migration: preserves all existing financial records, policies and triggers.
alter table public.movimientos_financieros
    add column if not exists estado text not null default 'Activo';
notify pgrst, 'reload schema';

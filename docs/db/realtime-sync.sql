-- Additive and idempotent; no record, grant or RLS changes.
BEGIN;
DO $$
DECLARE table_name text;
BEGIN
  IF NOT EXISTS (SELECT FROM pg_publication WHERE pubname = 'supabase_realtime') THEN
    RAISE EXCEPTION 'Supabase Realtime publication missing';
  END IF;
  FOREACH table_name IN ARRAY ARRAY['negocios','usuarios','productos','clientes','presupuestos','presupuesto_items',
    'pedidos','pedido_items','movimientos_financieros','solicitudes_pedido','solicitud_pedido_items','proveedores','cuentas_por_pagar'] LOOP
    IF NOT EXISTS (SELECT FROM pg_publication_tables WHERE pubname = 'supabase_realtime' AND schemaname = 'public' AND tablename = table_name) THEN
      EXECUTE format('ALTER PUBLICATION supabase_realtime ADD TABLE public.%I', table_name);
    END IF;
  END LOOP;
END $$;
COMMIT;
SELECT tablename FROM pg_publication_tables WHERE pubname = 'supabase_realtime' AND schemaname = 'public' ORDER BY tablename;

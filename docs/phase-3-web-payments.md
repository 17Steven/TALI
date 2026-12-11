# Fase 3: solicitudes y Wompi

Estado al 7 de diciembre de 2026: implementación local preparada; integración real pendiente. Decisiones del usuario: Wompi, distribución APK directa, web sin publicar y pruebas locales mientras no haya cuentas de sandbox.

## Flujo preparado

1. La tienda valida contacto y carrito y usa un token UUID estable mientras se reintenta la misma solicitud.
2. `tali_submit_web_order` registra cabecera y líneas en una única transacción. Verifica productos activos del negocio y toma precios del catálogo; no acepta el precio del navegador. El token más el hash del payload evita duplicar un reintento idéntico y rechaza reutilizarlo con datos distintos.
3. `wompi-checkout` consulta al servidor el importe en centavos y prepara un checkout firmado. Las claves privadas solo existen como variables del backend.
4. Wompi envía un webhook. El backend comprueba la firma con las propiedades declaradas por el evento y vuelve a consultar la transacción con la clave privada para obtener referencia, moneda, importe y estado confiables.
5. El RPC de pago confirma una sola vez el cobro y crea en la misma transacción cliente, pedido pagado, detalles e ingreso. Marca la solicitud como convertida; Android puede recibir estos registros por su sincronización existente. Esto requiere prueba real de extremo a extremo.

La fecha de compromiso inicial del pedido usa el valor provisional de 15 días, consistente con el formulario actual de Android. El negocio debe revisarla con el cliente; no es una promesa automática de entrega. El checkout cobra los productos, sin añadir un envío no configurado. Antes de producción hay que acordar disponibilidad, envío y condiciones de compra. El cliente web permanece en Demo y no cobra.

## Configuración y orden de instalación en pruebas

No ejecutar sobre el negocio real antes de probar. No enviar secretos por chat ni incluirlos en Git.

1. Aplicar `supabase-schema.sql`, seguido de `combined-payables-update.sql` si no está aplicado.
2. Aplicar `access-hardening.sql`.
3. Aplicar `atomic-web-intake.sql` (expansión compatible; mantiene temporalmente las rutas antiguas).
4. Aplicar `wompi-payments.sql`.
5. Configurar las variables de las Edge Functions en el entorno de pruebas: `SUPABASE_URL`, `SUPABASE_SERVICE_ROLE_KEY`, `TALI_PUBLIC_KEY` (la publishable/anon de la tienda), `WOMPI_PUBLIC_KEY`, `WOMPI_PRIVATE_KEY`, `WOMPI_INTEGRITY_SECRET`, `WOMPI_EVENTS_SECRET`, `CHECKOUT_ORIGIN` y `PAYMENT_REDIRECT_URL`. Esta última debe pertenecer al mismo origen y terminar con `?payment_return=1` para mostrar el aviso al regresar.
6. Desplegar `supabase/functions/wompi-checkout` y `wompi-webhook`. La configuración desactiva la validación JWT de la plataforma porque checkout usa clave pública y webhook usa firma de Wompi; cada función valida explícitamente su mecanismo correspondiente.
7. Registrar el webhook sandbox en Wompi y ejecutar las pruebas SQL con roles reales: `psql <conexión de pruebas> -v disposable=true -f qa/Database/verify-staging.sql`. El script exige la marca explícita, crea registros sintéticos y revierte esos registros al terminar. No ejecuta migraciones.
8. Probar la nueva tienda en un entorno local configurado como Production contra el sandbox. Configurar `Storefront:SupabaseUrl` y `Storefront:PublicKey` en `wwwroot/appsettings.json` con la URL y clave pública del proyecto de pruebas. No incluir claves privadas en este archivo público. El arranque rechaza configuración ausente, claves privadas y JWT que no tengan rol anon. Nunca cambia automáticamente a Demo por un fallo de red. El UUID de negocio del SQL debe corresponder al negocio sembrado en ese proyecto.
9. Después de validar el nuevo cliente, aplicar `atomic-web-intake-contract.sql` para cerrar las inserciones anónimas antiguas. No ejecutar después los scripts de políticas antiguos: podrían reabrir la ruta heredada.

El backend preparado acepta únicamente claves `pub_test_` y `prv_test_` y eventos `environment=test`. No habilita cobros reales ni constituye una entrega de producción. La transición a producción requiere validación y configuración separadas.

## Pruebas locales

- `dotnet run --project Tali.Web/Checks/Storefront.Checks.csproj -c Release --no-restore`: 47 comprobaciones aprobadas con HTTP simulado.
- `node --test qa/Payments/wompi.test.mjs`: 8 pruebas aprobadas; verifica firmas, rechazo de suplantación, importes del servidor, configuración ausente, origen ajeno y fallo de proveedor/base de datos.
- SQL de prueba preparado, no ejecutado: falta PostgreSQL/Supabase de pruebas. Ninguna prueba simulada acredita RLS, bloqueos, ejecución de funciones SQL ni recepción real del webhook.

Las funciones se implementan con APIs estándar y sin dependencias adicionales. Las envolturas Deno no se ejecutaron en el runtime de Supabase; se verificó el núcleo compartido con Node 24.

## Límites abiertos

- Recargar el navegador crea una nueva instancia del formulario: el token es estable durante los reintentos de esa instancia, no entre sesiones. Un reintento con cambios al mismo formulario se rechaza en servidor si ya existe una solicitud; se debe revisar antes de iniciar otra.
- El regreso del checkout no marca una compra como pagada ni revela datos privados. No se implementó aún una consulta de estado para el cliente al regresar; el comprobante de Wompi y el registro del backend son la referencia hasta completar esa experiencia.
- Las devoluciones/anulaciones posteriores a una aprobación requieren conciliación manual; no se borra automáticamente un ingreso por un evento tardío. No se han probado reembolsos.
- Faltan controles operativos de abuso/rate limiting para publicar un intake anónimo, pruebas con la cuenta comercial, políticas de entrega y prueba integral de Android. El piloto de producción no se puede cerrar con esta evidencia local.

Referencias verificadas: [Checkout Wompi](https://docs.wompi.co/docs/colombia/widget-checkout-web/), [eventos](https://docs.wompi.co/docs/colombia/eventos/), [consulta de transacciones desde backend](https://docs.wompi.co/docs/colombia/transacciones/), [funciones RPC de PostgREST](https://docs.postgrest.org/en/v14/references/api/functions.html).

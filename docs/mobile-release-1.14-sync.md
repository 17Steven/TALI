# TALI 1.14: sincronización compatible con el esquema Supabase

Entrega local del 10 de diciembre de 2026. Versión 1.14, código 16, paquete `com.tali.crochetstudio`.

## Cambio incorporado

La serialización común de registros omite `local_id` cuando su valor es null. Los detalles de cotizaciones, pedidos y solicitudes no tienen esa columna en PostgreSQL; enviarla como null provocaba `PGRST204` y una sincronización parcial. Los registros con un ID local siguen enviándolo. No se añadieron columnas al servidor ni se cambiaron los registros de producción.

Se mantienen la pausa inicial, la revisión local, la consulta de nube sin escrituras y la confirmación explícita de activación. Actualizar el APK no activa por sí solo una instalación pausada ni cambia su proyecto Supabase.

## APK y firma

- Archivo: `artifacts/TALI-1.14-supabase-sync.apk`.
- SHA-256: `71CC11218A8198DC9917E026EFD7E2E11B13DEB3C81A960E7199173C7C858981`.
- Certificado Release SHA-256: `3726ab264a493ae30acb73a8cf038d2426e2d573c9c0f5bb441b19d7457a50e4`.
- Firma válida y misma clave que los candidatos 1.12 y 1.13 de la línea nueva. Android aceptó la actualización 1.13/código 15 → 1.14/código 16 con `install -r` en `emulator-5582`, sin desinstalar.
- La instalación antigua 1.11 del teléfono conserva otra firma: este APK **no permite actualizarla directamente**. La transición física continúa pendiente.
- APK 1.13 y respaldo original conservados sin cambios. No se instaló nada en el teléfono.

## Comprobaciones

- 235 regresiones locales con SQLite real aprobadas de nuevo.
- 43 comprobaciones de integración contra `tali-sync-pruebas` aprobadas de nuevo: acceso Auth, RLS, detalles de las tres clases, intercambio entre dos SQLite, edición, pagos, cancelación, desconexión inducida y reintento después de perder una respuesta ya aceptada, sin duplicados.
- El transporte de integración bloquea producción antes de acceder a la red. No usa claves administrativas.
- Publicación Release terminada, versión del APK y firma verificadas. Exclusiones de consentimiento en backup y transferencia Android verificadas dentro del nuevo paquete.
- El ensayo de negocio se ejecuta en el host aislado `com.tali.synctest`, **TALI NUBE PRUEBAS**, con las fuentes corregidas, almacenamiento separado y conexión fija al nuevo Supabase. La instalación Release 1.14 del emulador se actualizó sin abrir una sesión ni activar sincronización de producción. El host de pruebas no sustituye un ensayo completo del Release en un teléfono físico.
- Tras reiniciar el emulador se comprobó la activación persistida del host y se inició sesión por su pantalla normal con la cuenta ficticia. Pasaron de nuevo 29 comprobaciones del SQLite nativo: integridad, destino de pruebas, registro creado desde Android sin duplicados, UUID de las doce tablas de datos y cuatro saldos coincidentes con Supabase. La app de pruebas quedó abierta y con sincronización activada.

Evidencia: `artifacts/mobile-1.14-release-publish.log`, `mobile-1.14-signature.log`, `mobile-1.14-regression.log`, `mobile-1.14-supabase-integration.log`, `mobile-1.14-android-backup-rules.log` y `mobile-1.14-delivery.json`. La comprobación posterior al reinicio del host de pruebas se registra en `mobile-1.14-native-comparison.log` y el manifiesto de entrega.

Durante el arranque del emulador apareció un aviso de falta de respuesta de **System UI**. Se cerró ese componente desde su diálogo y la pantalla de acceso de la app de pruebas volvió a funcionar. No se borraron datos ni se modificó código de la app para ocultarlo.

## Uso del entorno

Solo la app **TALI NUBE PRUEBAS** está autorizada para sincronizar durante esta etapa. Su destino es `ovxmbocmwcogwodttgwk.supabase.co`, negocio `TALI PRUEBAS`; usar datos ficticios. No importar allí el respaldo real.

La activación en producción requiere una decisión posterior, un respaldo vigente y completar la transición y revisión del teléfono. No se ha desplegado SQL nuevo sobre producción. Ver [entorno de pruebas](supabase-test-environment.md).

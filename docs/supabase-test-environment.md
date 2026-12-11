# Entorno aislado para probar sincronización

Decisión del 9 de diciembre de 2026: usar un proyecto Supabase nuevo para las pruebas, sin Docker y sin escribir en producción. **Creado, configurado y probado.** La app Android separada `TALI NUBE PRUEBAS` tiene la sincronización activa; el APK del negocio permanece pausado.

## Entorno creado

- Proyecto gratuito: `tali-sync-pruebas`, referencia `ovxmbocmwcogwodttgwk`.
- Panel: <https://supabase.com/dashboard/project/ovxmbocmwcogwodttgwk>.
- API: `https://ovxmbocmwcogwodttgwk.supabase.co`.
- Negocio: `TALI PRUEBAS`, UUID `e0667021-d0a5-483a-b4a5-385c26f0b527`.
- PostgreSQL independiente, sin repositorio GitHub conectado. Las 13 tablas tienen RLS activada.
- Dos cuentas ficticias confirmadas: `sync.member@tali-test.invalid` y `sync.outsider@tali-test.invalid`. Solo la primera tiene membresía. No se enviaron invitaciones.
- La contraseña de base y la contraseña de las cuentas se generaron nuevas y se guardaron fuera del repositorio. La app contiene solo la URL y clave pública de pruebas. No se copiaron respaldos del negocio.

## Preparación local

En `artifacts/supabase-test-20261209/` se prepararon tres scripts derivados de las fuentes existentes, en este orden:

1. `01-base-test-only.sql`: esquema base, negocio con UUID nuevo y nombre `TALI PRUEBAS`. Usa una transacción y rechaza una base que ya tenga la tabla `negocios`.
2. `02-access-test-only.sql`: políticas de acceso; comprueba primero el UUID del negocio de pruebas.
3. `03-payables-test-only.sql`: movimientos y cuentas por pagar; comprueba primero el mismo UUID.

`04-membership-test-only.sql` provisiona únicamente la membresía ficticia autorizada y comprueba el esquema. Los cuatro scripts se ejecutaron correctamente en el nuevo proyecto. `environment.json` registra la identidad y clave pública de pruebas; no contiene contraseñas ni datos del respaldo del negocio.

## Validación realizada

- Integración real con dos SQLite temporales: activación explícita, productos, clientes, cotizaciones y sus detalles, pedidos y sus detalles, solicitudes y sus detalles, proveedores, cuentas por pagar y pagos. Se comprobó edición de ida y vuelta, preservación de cambios pendientes sin conexión, respuesta perdida después de una escritura aceptada, reintento sin duplicados y cancelación de un pago con recuperación del saldo.
- RLS real: anon no lee clientes ni costes; puede consultar columnas públicas del catálogo. La cuenta sin membresía no puede darse acceso, escribir clientes ni ver los registros privados de pruebas.
- Transporte de integración: producción, HTTP y puertos distintos se rechazan antes de acceder a la red. Ambos SQLite temporales se dejaron pausados al terminar.
- Android: app aislada `com.tali.synctest`, visible como **TALI NUBE PRUEBAS**, instalada solo en `emulator-5582`. Enlaza los servicios y pantallas reales; tiene SQLite y SecureStorage separados, backup Android desactivado y filtro fijo al proyecto de pruebas, sin redirecciones.
- Inicio de sesión normal con la cuenta ficticia, comprobación de base inicialmente vacía, revisión local y de nube y confirmación explícita de activación: aprobados. La sincronización se dejó activa en esta app de pruebas.
- Se creó `PRUEBA_ANDROID_20261209` desde el formulario nativo de clientes. La comparación de una copia del SQLite real contra el servidor confirmó un único registro y los UUID de las doce tablas de datos, además de los cuatro saldos. No se importó un respaldo antes de comparar ni se leyó almacenamiento Auth Android.
- 235 comprobaciones locales de regresión aprobadas. Host Android compilado con cero errores y advertencias.

La primera prueba real detectó `PGRST204`: los detalles enviaban `local_id: null`, una columna ausente de las tres tablas de detalles. Se corrigió la propiedad común del cliente para omitir únicamente `local_id` cuando es null; los registros con ID local siguen enviándolo. Los tres tipos de detalles pasaron después contra el esquema real, sin agregar columnas al servidor para ocultar el fallo.

El APK Release 1.13 conservado no fue sobrescrito y no incluye esta corrección. El 10 de diciembre se compiló y firmó [la entrega 1.14](mobile-release-1.14-sync.md), que sí la incorpora; Android aceptó su actualización sobre 1.13 en el emulador. La transición del teléfono permanece pendiente. Ver [host e instrucciones](../qa/SupabaseSyncReview/README.md).

## Evidencia y límites

Directorio `artifacts/supabase-test-20261209/`: `schema-result.json`, `integration.log`, `offline-regression.log`, `android-build.log`, `native-activation.json`, `native-comparison.log` y `validation-result.json`. Las credenciales y copias SQLite permanecen en el directorio temporal privado indicado por `private-location.json`, fuera del repositorio.

No se han validado dos teléfonos físicos, escrituras concurrentes simultáneas, el flujo web/pagos ni el esquema de producción actualizado. Los fallos de conexión de la integración fueron inducidos en el transporte; las escrituras aceptadas y las políticas son reales. Los resultados no autorizan una activación en producción ni convierten la migración del teléfono en completada.

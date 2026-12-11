# TALI 1.17: sincronización automática

Entrega del 10 de diciembre de 2026, código Android 19. Candidato: `artifacts/TALI-1.17-auto-sync.apk`. Mantiene las tarjetas mensuales y la pantalla independiente Termómetro de 1.16, los roles y la administración de usuarios.

## Funcionamiento

Después de validar el acceso al negocio, el primer arranque y los siguientes inicios de sesión activan la sincronización y descargan los registros sin pasos de configuración. También se reactiva automáticamente una instalación anterior en pausa. El modo de migración deja de mostrarse en la configuración normal. La pausa interna se conserva para proteger la recuperación de respaldos; después de recuperar se vuelve a validar la sesión y se reanuda automáticamente.

Los cambios locales se guardan en SQLite y se solicita el envío al terminar la operación. Supabase Realtime avisa a las apps abiertas de cambios en las 13 tablas comerciales; la app reconcilia los registros mediante REST con el JWT y las políticas RLS existentes. Se reconecta tras interrupciones y renueva la conexión y la validación de membresía cada cuatro minutos. Si se pierde un aviso o el canal no está disponible, se realiza una reconciliación cada 15 segundos, mientras la app esté activa. Las operaciones ocupadas o las búsquedas en edición pueden aplazar esa reconciliación hasta un siguiente intento.

Al suspender la app se detienen el temporizador y el canal; al regresar se comprueba el acceso y se sincroniza. No se promete ejecución continua con Android cerrado ni igualdad instantánea sin internet. Los cambios sin conexión quedan pendientes para el siguiente intento. Los roles siguen determinando quién puede escribir; Consulta recibe los datos sin permiso de crear o cambiar registros.

En el primer intercambio se toma la configuración del negocio desde el servidor para evitar que los valores predeterminados de una nueva instalación reemplacen el nombre o la moneda de producción. Se mantiene la conciliación anterior por UUID y fecha de actualización; no se incorpora edición colaborativa de un mismo formulario ni transacciones atómicas entre todas las tablas.

## Servidor y pruebas

`docs/db/realtime-sync.sql` añade de forma idempotente las 13 tablas a la publicación `supabase_realtime`. Aplicado y verificado en pruebas y producción. No cambia registros comerciales, roles ni políticas RLS. Evidencias: `artifacts/auto-sync-test-publication.json` y `auto-sync-production-publication.json`.

El cliente usa el [protocolo Realtime de Supabase](https://supabase.com/docs/guides/realtime/protocol), JWT del usuario, filtros por negocio, heartbeat, reconexión y cancelación. Los avisos no sustituyen la comprobación de acceso de las consultas REST.

Pasaron 251 comprobaciones comerciales con SQLite real, 12 comprobaciones nuevas en Supabase de pruebas (instalación nueva, acceso denegado, configuración inicial, suscripción WebSocket, aviso de inserción remota, descarga, envío local confirmado, reactivación y cancelación), y la integración previa de dos SQLite con cortes de conexión y reintentos. No se crearon registros ficticios en producción. Evidencias: `mobile-1.17-business-tests.log`, `auto-sync-live.log`, `mobile-1.17-sandbox-tests.log` y `auto-sync-final-build.log`.

El manifiesto `artifacts/mobile-1.17-delivery.json` registra el hash, firma y alcance exacto de la comprobación Android. APK SHA-256: `68AD7ED41AC9F9E6B51D8297A97A2BDDF6E52DF75BAB40FE40E3A4A7B74C781E`. Se actualizó el host aislado sin borrar datos y se inició sesión con la cuenta ficticia: abrió Reportes, el estado del dispositivo quedó activo y Configuración mostró «Sincronización automática», «No tienes cambios pendientes de envío» y «Tu información está actualizada». Evidencias: `auto-sync-native-ui.xml` y `auto-sync-native.png`. Las pruebas funcionales con escrituras usan exclusivamente el proyecto independiente de pruebas. La validación con la cuenta real de producción en el teléfono queda a cargo del usuario; no se accedió a sus contraseñas.

Instalar como actualización sobre la línea Release nueva, sin borrar datos. La transición de firma desde el APK 1.11 mantiene las condiciones descritas en la entrega de migración.

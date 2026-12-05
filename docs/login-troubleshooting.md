# Diagnóstico del acceso a TALI

## En el teléfono afectado

1. Instala `artifacts/TALI.apk` versión **1.11, código 13** como actualización. Conserva los datos; no desinstales la aplicación.
2. Abre **Ayuda para ingresar** y pulsa **Comprobar conexión**. La app consulta únicamente la configuración pública de autenticación con la conexión guardada en ese teléfono. No envía correo, contraseña ni registros del negocio.
3. Pulsa **Copiar diagnóstico** y conserva el resultado. Incluye hora UTC, versión, etapa, categoría, estado HTTP, código de error permitido, indicador de configuración diferente y referencia. No se transmite automáticamente.
4. Repite una vez desde otra red, por ejemplo Wi-Fi y datos móviles. Conserva ambos diagnósticos. Una diferencia ayuda a identificar un problema de la red, pero no demuestra por sí sola su causa.
5. Si la comprobación funciona, intenta iniciar sesión una vez y conserva también el diagnóstico del intento fallido. Una conexión correcta no verifica la contraseña, el estado de la cuenta ni el acceso a los datos del negocio.

El formulario se desplaza para mantener accesibles los controles en pantallas pequeñas y con el teclado abierto. La solicitud tiene un límite de 45 segundos; este margen ayuda con conexiones lentas, pero no corrige por sí solo problemas de DNS, certificados o cuentas. No hay reintentos automáticos de inicio de sesión.

## Interpretar el diagnóstico

| Categoría | Qué indica | Siguiente comprobación |
| --- | --- | --- |
| `Dns` | El teléfono no resolvió el servidor | Comparar redes y revisar el DNS privado configurado en ese teléfono. |
| `Tls` | Falló la validación de la conexión segura | Revisar fecha/hora automáticas y comparar redes. Conservar la validación de certificados. |
| `Network` / `Timeout` | Falló el transporte o venció la espera | Comparar redes y revisar los registros del servicio en esa hora UTC. |
| `Configuration`, HTTP 401/403 | El servicio no aceptó la configuración | Revisar el proyecto y la clave pública de la versión instalada. No compartir la clave en el diagnóstico. |
| `ProjectMismatch=true` | La conexión guardada difiere de la incluida en esta versión | Soporte debe revisar la configuración persistida. La app no la reemplaza automáticamente. |
| `Credentials` | El servicio rechazó el correo o contraseña | Confirmar la cuenta y los datos de acceso; no asumir un problema de red. |
| `EmailUnconfirmed` / `EmailProviderDisabled` | Falta confirmar el correo o el acceso por correo está deshabilitado | Revisar la confirmación de la cuenta o el proveedor Email en el proyecto correcto. |
| `Account` / `Session` | El servicio rechazó la cuenta o falta renovar la sesión | Revisar el código de error y el estado del usuario. Iniciar sesión nuevamente cuando corresponda. |
| `RateLimited` / HTTP 429 | Hay demasiados intentos | Esperar antes de realizar otro intento. |
| `Server` / HTTP 5xx | El servicio no pudo completar la operación | Revisar Auth y API Gateway; conservar la referencia. |
| `Storage` | La autenticación no pudo guardarse localmente | Revisar el teléfono con soporte. No borrar datos ni reinstalar como primer paso. |
| `Navigation` | La sesión fue aceptada, pero no se abrió la app | Revisar la apertura de TALI con soporte; no cambiar la contraseña por este mensaje. |
| `InvalidResponse` | La respuesta no tenía el formato esperado | Revisar estado HTTP y referencia; no interpretar una respuesta de salud como una sesión válida. |

## Revisión en Supabase

1. Abre el proyecto que corresponde a la configuración de la app. En **Logs**, revisa las fuentes de autenticación y API Gateway dentro de un intervalo que incluya la hora **UTC** copiada, por ejemplo cinco minutos antes y después.
2. Busca solicitudes cuyo recorrido contenga `token`. Auth puede registrar `/token`; API Gateway puede mostrar `/auth/v1/token`. Para la comprobación de conexión busca `settings`.
3. Si `Ref` contiene un identificador devuelto por el servidor, úsalo para correlacionar los registros. Una referencia que empieza por `local-` fue generada en el teléfono y no es un identificador de solicitud de Supabase.
4. Revisa estado HTTP y código de error. No copies contraseñas, tokens, cabeceras de autorización ni cuerpos de solicitudes en informes de soporte.
5. En **Authentication → Users**, localiza la cuenta afectada y verifica su confirmación de correo y si está bloqueada. Que otra cuenta ingrese no demuestra que ambas tengan el mismo estado.
6. Si aparece `email_provider_disabled`, revisa el proveedor **Email** en la configuración de inicio de sesión de Authentication. Si aparece `email_not_confirmed`, el usuario debe completar el flujo de confirmación correspondiente.
7. Si la comprobación devuelve 401/403, revisa las claves **publishable/anon** del proyecto con el administrador. La app no debe contener claves secretas ni `service_role`.

Si no encuentras registros, revisa primero proyecto, fuente, hora UTC, filtros y retención disponibles. La ausencia de resultados puede ser compatible con un fallo anterior al servidor, pero no lo demuestra. No cambies RLS, permisos de tablas, contraseñas ni datos para intentar corregir un error de transporte.

La comprobación usa `GET /auth/v1/settings`: una respuesta válida con `external.email=true` demuestra que ese teléfono pudo consultar la configuración de autenticación usando su clave pública guardada. `GET /health` por sí solo no verifica la cuenta ni todos los requisitos de acceso. Las sesiones guardadas se conservan ante fallos transitorios de transporte.

Referencias oficiales: [configuración pública y endpoint de acceso](https://github.com/supabase/auth/blob/master/README.md), [códigos de error de Auth](https://supabase.com/docs/guides/auth/debugging/error-codes), [Logs Explorer](https://supabase.com/docs/guides/observability/logs).

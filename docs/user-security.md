# Usuarios, roles y acceso al negocio

Implementado y probado inicialmente el 10 de diciembre de 2026 en **tali-sync-pruebas**. Posteriormente, por autorización expresa, se configuró en producción a `jhonsty20000@gmail.com` como Administrador y a la otra cuenta existente como Operador, y se preparó el APK Release 1.15. Ver [despliegue y límites de la entrega](mobile-release-1.15-security.md). El APK 1.14 conservado mantiene su comportamiento anterior.

## Permisos

| Rol | Consultar datos | Operaciones comerciales y financieras | Configurar negocio | Administrar cuentas |
|---|---|---|---|---|
| Administrador (`admin`) | Sí | Sí | Sí | Sí |
| Operador (`operator`) | Sí | Sí | No | No |
| Consulta (`viewer`) | Sí | No | No | No |

Se implementó esta distribución propuesta durante el trabajo; puede ajustarse antes del paso a producción. Las pantallas conservan el diseño existente. El modo Consulta deshabilita las acciones de edición y formularios; PostgreSQL también rechaza las escrituras aunque alguien modifique el cliente.

## Identidad y autorización

`auth.users` sigue administrando las contraseñas y sesiones. La tabla nueva `app_memberships` enlaza `auth_user_id` con `negocio_id`, nombre, correo, rol y estado activo. El perfil sincronizado `usuarios` se conserva por compatibilidad, pero su campo `rol` y sus cambios locales **no conceden permisos**.

El servidor obtiene la identidad desde el JWT validado, no desde un ID enviado por el cliente. `tali_current_access` informa el rol vigente. El login y la renovación comprueban esta membresía antes de persistir una sesión y abrir el negocio. Cada solicitud de token para sincronizar vuelve a comprobarla. Un rol inexistente, desconocido o desactivado impide el acceso.

La app vuelve a comprobar el acceso al regresar del segundo plano. Si no puede validarlo, muestra el acceso de nuevo; esta comprobación requiere conexión. Durante una sesión abierta se conserva el funcionamiento local. La baja impide nuevas lecturas/escrituras en la nube incluso con un JWT vigente; **no borra ni cifra remotamente el SQLite ya descargado**.

## Administración desde Android

En **Usuarios**, el administrador puede actualizar el equipo, buscar/filtrar cuentas, crear usuarios y cambiar rol o estado. El alta solicita nombre, correo, contraseña de al menos 16 caracteres, confirmación y rol. La contraseña se envía solo por HTTPS; no se guarda en el SQLite, perfiles, auditoría ni respaldo. El administrador debe entregarla al titular por un medio privado. No se implementó un cambio obligatorio de contraseña en el primer acceso.

La opción **Usuarios** se incluye en el menú únicamente para administradores. Operador, Consulta y sesiones sin rol no la ven. Si la pantalla estaba abierta y se pierde el permiso, la siguiente actualización redirige a Reportes; la comprobación del servidor se mantiene.

`user-admin` verifica la sesión mediante Supabase Auth y comprueba el rol del actor antes de usar la API administrativa. La clave privilegiada existe únicamente en el entorno de la Edge Function, nunca en Android. El cliente rechaza claves `sb_secret_` y JWT de `service_role`, además del formato anterior.

El alta crea la identidad Auth y registra la membresía mediante `tali_manage_access`. Esa transacción vuelve a verificar al administrador, serializa los cambios por negocio y registra una auditoría sin contraseñas. Impide quitarse el propio rol administrador y retirar al último administrador activo. Una asignación rechazada intenta eliminar solamente la identidad recién creada. Repetir un alta ya completada con los mismos datos devuelve la misma cuenta, sin duplicarla.

Si se pierde la conexión entre crear Auth y guardar la membresía y el resultado no puede determinarse, puede quedar una identidad sin acceso. El servicio informa del fallo; no concede permisos ni elimina identidades preexistentes. Ese caso excepcional requiere conciliación administrativa. La creación ordinaria, los cambios de rol y las bajas se realizan desde la app.

## Despliegue y reversibilidad

1. Conservar esquema/políticas y respaldos antes de migrar otro entorno. Elegir expresamente el UUID Auth del primer administrador; no promover cuentas automáticamente por tener un correo o un rol en `usuarios`.
2. Aplicar `docs/db/user-access.sql` con la inserción del primer administrador dentro de la misma transacción, antes del commit. El script no elige administradores de producción. Si no se provisiona uno, la nueva autorización deniega acceso.
3. Desplegar `supabase/functions/user-admin/index.ts` y el módulo compartido. `verify_jwt=false` usa la validación Auth explícita del handler, compatible con las claves actuales; no convierte la función en anónima. `SUPABASE_SERVICE_ROLE_KEY` permanece solo en el servidor.
4. Publicar un cliente compatible y probar los tres roles antes de habilitar el uso del negocio. No desplegar este cliente sobre un servidor sin el RPC de membresía.
5. Ante fallos, pausar la sincronización y detener el despliegue. Conservar las membresías y auditorías; no restaurar la autorización por correo como atajo para reabrir accesos revocados. No eliminar usuarios ni datos comerciales para retroceder.

En pruebas se provisionó como administrador la cuenta ficticia `sync.member@tali-test.invalid`, vinculada a su UUID Auth. Se crearon cuentas Operador y Consulta desde el endpoint y otra cuenta desde el formulario Android. No se copiaron datos del negocio real. El APK aislado está en `artifacts/TALI-USUARIOS-PRUEBAS.apk`, paquete `com.tali.synctest`, instalado únicamente en `emulator-5582`.

## Evidencia

- 235 regresiones comerciales: `artifacts/security-business-recheck.log`.
- 95 comprobaciones de login, membresía y claves prohibidas: `artifacts/security-login-recheck.log`.
- 8 pruebas del handler administrativo: `artifacts/security-user-admin-tests.log`.
- 25 comprobaciones reales de Auth, roles, RLS, altas, repetición y revocación: `artifacts/security-live.log` y `security-live-result.json`.
- Formulario Android: cuenta creada una sola vez, login real de la cuenta creada y rol Operador confirmado en `security-native-created-result.json`. Equipo cargado desde el servidor y pantalla revisada en `security-native-result.json` y `security-team.png`.
- Compilaciones Android y del host aislado: cero errores y advertencias, registros `security-build.log` y `security-sandbox-build.log`.

Esta entrega no incluye MFA, recuperación de contraseña dentro de la app, limitación específica de frecuencia del endpoint ni cifrado adicional del SQLite. No se certifica una auditoría integral de seguridad. La migración de permisos de producción se ejecutó después de las pruebas, según la nota 1.15; la migración del teléfono sigue pendiente.

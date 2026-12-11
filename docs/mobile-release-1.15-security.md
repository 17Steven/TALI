# TALI 1.15: administrador de producción y gestión de usuarios

Fecha: 10 de diciembre de 2026. Versión 1.15, código 17, paquete `com.tali.crochetstudio`.

## Producción configurada

Por indicación expresa del usuario, `jhonsty20000@gmail.com` quedó como Administrador y la otra cuenta existente como Operador. Se verificó que las dos identidades Auth existen, están confirmadas y no están bloqueadas. Se vincularon por sus UUID, sin cambiar contraseñas ni crear cuentas nuevas de producción.

Se desplegaron `app_memberships`, `access_audit`, los RPC y las políticas de `docs/db/user-access.sql`, junto con la función `user-admin`. El alta inicial y las políticas se aplicaron dentro de una única transacción, protegida contra el negocio incorrecto y contra una repetición inesperada de la migración. La transacción comparó huellas de las trece tablas del negocio antes y después: los registros comerciales permanecieron iguales.

Una verificación posterior de solo lectura bajo el rol PostgreSQL `authenticated` comprobó los contextos UUID de Administrador y Operador, su acceso al negocio, el bloqueo de lecturas de una identidad sin membresía y la ausencia de privilegios directos para modificar membresías o invocar el RPC administrativo. No equivale a probar una contraseña del usuario ni a completar una sesión Android real.

El endpoint de producción `user-admin` fue comprobado sin sesión: respondió HTTP 401 desde el handler. La verificación JWT legada está desactivada porque el handler verifica la identidad mediante Auth y comprueba el rol del actor antes de usar la clave administrativa del servidor, igual que en pruebas. No se leyó ni incorporó esa clave al APK.

La instantánea previa de políticas y funciones, las identidades y los SQL específicos se conservaron en una carpeta temporal privada fuera del repositorio. Su ubicación está en `artifacts/production-admin-private-location.json`. Los resultados sin contraseñas están en `production-admin-preflight-result.json`, `production-admin-deployment.json`, `production-admin-permission-verification.json` y `production-admin-http-check.log`.

## APK listo

- Archivo: `artifacts/TALI-1.15-users-security.apk`.
- SHA-256: `A4C1A10FDD8FE527E3038CD2CE3D304B4325AC893AF8961E2D06B3562E668B32`.
- Certificado Release SHA-256: `3726ab264a493ae30acb73a8cf038d2426e2d573c9c0f5bb441b19d7457a50e4`.
- Misma firma que la línea nueva 1.12–1.14. Actualización 1.14→1.15 aceptada en `emulator-5582` sin desinstalar. No se instaló en el teléfono.
- Incluye membresías por UUID, validación de acceso al entrar y regresar a la app, rechazo de claves administrativas en el cliente y gestión de cuentas desde Android. La opción Usuarios solo aparece para administradores.
- Conserva la pausa inicial y el consentimiento del dispositivo. Configurar el administrador o instalar este APK no activa por sí solo la sincronización de producción.

## Comprobaciones y pendiente de salida

Publicación Release y firma verificadas. Pasaron de nuevo 235 regresiones comerciales, 95 comprobaciones de acceso y 8 pruebas del handler administrativo. El alta completa desde Android y 25 comprobaciones de seguridad real ya pasaron en el proyecto de pruebas con estas funciones y permisos.

Evidencia de esta entrega: `artifacts/mobile-1.15-release-publish.log`, `mobile-1.15-signature.log`, `mobile-1.15-business-tests.log`, `mobile-1.15-login-tests.log`, `mobile-1.15-admin-tests.log` y `mobile-1.15-delivery.json`.

Se dejó abierto el acceso normal del APK Release en el emulador para que el titular introduzca su propia contraseña. El inicio de sesión de producción y el recorrido de Usuarios en este APK quedan sujetos a esa comprobación humana; no se han creado usuarios ficticios en producción para probar el alta.

La cuenta Operador debe usar un cliente compatible: las nuevas políticas le impiden actualizar la configuración o perfiles como permitían las versiones anteriores. El APK antiguo 1.11 del teléfono tiene otra firma y no puede actualizarse directamente con este archivo. La transición física requiere respaldo vigente, recuperación validada y una activación explícita de sincronización. No desinstalar la app del negocio como parte de esta preparación. No se publicó una web ni se subió el APK a una tienda o alojamiento externo.

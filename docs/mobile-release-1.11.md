# TALI 1.11 — entrega compatible de distribución directa

## Paquete

- APK: `artifacts/TALI.apk`.
- Aplicación: `com.tali.crochetstudio`, versión visible `1.11`, código `13`.
- Compilación: Android Release. Actualiza la instalación existente sin desinstalar ni borrar datos.
- Conserva las correcciones de acceso aceptadas en 1.10, la espera limitada a 45 segundos, la biometría, las sesiones y los mensajes que distinguen red, cuenta, almacenamiento y apertura de la app.
- El acceso presenta mensajes comprensibles. **Ayuda para ingresar** conserva la comprobación de conexión y la copia voluntaria del diagnóstico, sin mostrar herramientas técnicas de forma permanente.

## Conservación de información

La actualización no limpia SQLite ni las sesiones guardadas, no cambia cuentas y no ejecuta restauraciones. Se desactivó el borrado automático por coincidencia con registros iniciales antiguos: esa coincidencia no demostraba que los demás datos siguieran intactos. Las instalaciones nuevas comienzan vacías.

El respaldo fijo de recuperación deja de incluirse en el APK y su acción temporal deja de aparecer en la interfaz. El archivo y la implementación de recuperación se conservan en el repositorio para revisión manual; no se ejecutan automáticamente. **Crear y compartir respaldo**, las operaciones habituales y la acción explícita de borrado con confirmación conservan su comportamiento.

Las reglas de respaldo Android excluyen únicamente el archivo cifrado de SecureStorage (`com.tali.crochetstudio.microsoft.maui.essentials.preferences.xml`) tanto en el formato antiguo como en nube y transferencia de Android 12 o posterior. No se agregan listas de inclusión ni exclusiones de la base de datos o de archivos del negocio. Esto evita transportar preferencias cifradas sin sus claves; no elimina las preferencias existentes al actualizar. En otro dispositivo puede ser necesario iniciar sesión nuevamente.

## Firma y límite de distribución

Se mantiene el certificado que ya utilizan las instalaciones existentes para permitir una actualización compatible. Aunque el paquete está compilado en Release, ese certificado sigue identificado como **Android Debug**; no es una nueva clave privada de producción ni una entrega validada para Google Play.

Huella SHA-256 del certificado conservado: `f35ac7fe86e5dc84a910c95f2ff0d372d5ccb7839e2bff3f72bbbd3341d1cbc0`.

La gestión de una clave de producción y una eventual migración de firma requieren una decisión y un procedimiento separados. Esta entrega no genera ni sustituye claves y no obliga a reinstalar.

## Alcance de verificación

Se comprueban el acceso con transportes aislados, la conservación de datos mediante SQLite temporal, las reglas y el contenido del APK, la versión, la firma y los hashes del paquete. El usuario informó que la versión 1.10 permitió ingresar al cliente; eso es una validación reportada y no una prueba automatizada realizada en su teléfono.

Las pruebas locales no acreditan todos los flujos físicos de Android ni una restauración real desde la copia del sistema. Los registros finales se conservan en `artifacts/production-*.log` y el manifiesto de evidencia en `artifacts/production-source-manifest.json`. No se modifican usuarios, datos ni configuración de Supabase.

Referencias: [SecureStorage en .NET MAUI](https://learn.microsoft.com/en-us/dotnet/maui/platform-integration/storage/secure-storage?view=net-maui-10.0), [reglas de Android Auto Backup](https://developer.android.com/identity/data/autobackup).

# Validación previa a la migración de firma

## Cierre del ensayo real 1.13 — 9 de diciembre de 2026

El usuario inició sesión en el APK Release real `com.tali.crochetstudio`, versión 1.13/código 15, en `emulator-5582`. La nube inició y permanece en pausa. Se recuperaron los 62 registros desde el selector Android; repetir la recuperación agregó cero registros y volvió a exigir revisión local.

El respaldo exportado desde el APK real pasó 11 comparaciones completas: todos los campos y detalles de las nueve colecciones, identidad del negocio y exclusión del consentimiento del dispositivo. Se capturó únicamente el JSON compartido mediante el selector Android hacia la app QA; no se leyó el almacenamiento privado del Release ni credenciales. Conteos, cuatro saldos locales y siete campos de configuración coinciden con el respaldo original.

La revisión real de nube, exclusivamente de lectura, terminó sin conflictos y sus cuatro saldos coinciden con el respaldo. Se eligió **Mantener en pausa**. La sincronización bidireccional no se activó ni se validó. La última pantalla confirma pausa y revisión local pendiente tras repetir la recuperación.

El respaldo original y el APK conservan sus SHA-256 verificados. El teléfono del negocio no se modificó. Antes de la transición física se requiere un respaldo vigente si hubo operaciones posteriores. Se continúa sin Docker por decisión del usuario.

Evidencia: `artifacts/migration-real-final-validation.json`, `migration-real-full-export-comparison.log`, `migration-real-local-summary-validation.json`, `migration-real-cloud-financial-comparison.json`, `migration-real-replay-result.json` y `migration-real-final-ui.json`.

## Preparación anterior (contexto histórico)


Fecha: 9 de diciembre de 2026. Veredicto: **ensayo autenticado de recuperación local en Android aprobado**. El ensayo se realizó en la app QA separada, con sincronización de negocio bloqueada; no certifica la sincronización del APK de producción. No se desinstaló ni modificó ninguna app en un teléfono del usuario.

Ensayo interactivo ejecutado: por elección del usuario se abrió un emulador visible nuevo (`tali_migration_signin`, puerto 5582) con la app separada `com.tali.migrationreview`. Enlaza las pantallas y almacenamiento reales, pero bloquea toda sincronización del negocio y limita el transporte de Auth a los endpoints de autenticación configurados, sin redirecciones. El usuario introdujo sus credenciales directamente y confirmó el acceso; se comprobó que la app llegó a su pantalla principal. No se recopilaron contraseñas ni tokens. La app de producción no está instalada en ese AVD.

Se abrió Configuración → Recuperar registros de un respaldo, se seleccionó en el selector de archivos Android `tali-respaldo-20261209-093058.json` desde Descargas y se aceptó la confirmación. La app informó **62 registros recuperados** y copia previa conservada. Se repitió exactamente el recorrido: respondió **Sin cambios**, sin duplicados.

Se leyó únicamente `files/tali.db3` de la app QA y se guardó una copia privada en el directorio temporal del usuario, fuera de Git. Sobre otra copia temporal se ejecutó `PRAGMA integrity_check` y la comparación de campos completos, relaciones, identidades, detalles y saldos contra el respaldo: **28 comprobaciones aprobadas**. No se importó el respaldo antes de comparar esa base nativa, de modo que la prueba mide lo que Android había persistido realmente. Se cerró completamente y volvió a abrir la app QA, se repitió la lectura del SQLite y las **28 comprobaciones volvieron a pasar**. No se leyó SecureStorage ni las preferencias de autenticación.

Evidencia adicional: `artifacts/migration-review-native-comparison.log`, `migration-review-native-replay.json`, `migration-review-persistence-comparison.log` y `migration-review-result.json`. Las copias del SQLite contienen datos del negocio y se mantienen fuera del repositorio.

Compilación del host de ensayo: 0 errores y 0 advertencias. El filtro de red pasó nueve casos con transporte simulado (cuatro permitidos de Auth y cinco rechazos). Esta protección es exclusiva del host QA, no un cambio del APK de producción. Referencia: [host de ensayo](../qa/MigrationReview/README.md). No se capturan contraseñas ni tokens del usuario.

## Resultado comprobado

| Área | Resultado | Alcance real |
|---|---|---|
| Firma nueva | Verificada con apksigner | Certificado TALI Release SHA-256 `3726ab264a493ae30acb73a8cf038d2426e2d573c9c0f5bb441b19d7457a50e4` |
| Contenido firmado | 1.331 entradas de contenido comparadas, ninguna diferente | El APK con clave nueva contiene el mismo programa que el candidato 1.12 previamente compilado; se excluyen los metadatos de firma |
| Fuente de recuperación | Hash coincide con el manifiesto de compilación guardado | Las pruebas ejercitan el mismo código de recuperación que se incluyó en esa compilación |
| Datos y recuperación | 28 comprobaciones aprobadas con SQLite real | Escenario sintético completo y respaldo actual del 9 de diciembre, en bases temporales separadas; el respaldo histórico también pasó en la revisión anterior |
| Regresión de negocio | 212 comprobaciones aprobadas | Incluye conservación, saldos, cuentas por pagar, fallos transaccionales y rechazo si falla la copia previa |
| Actualización de firma antigua a nueva | Rechazo esperado `INSTALL_FAILED_UPDATE_INCOMPATIBLE` | Probado con 1.11 y 1.12 reales en un emulador nuevo y vacío; Android conservó instalada la 1.11 tras el rechazo |
| Instalación nueva | Correcta; APK 1.12, código 14 | Solo se eliminó la instalación vacía de pruebas del emulador; el nuevo APK abrió la pantalla de correo y contraseña |
| Reinstalación con firma nueva | Correcta | Se reinstaló el mismo APK 1.12 con `-r`, sin desinstalarlo; no es una prueba de actualización con información real |

El emulador fue creado para esta prueba en un directorio local nuevo, Android API 36, sin reutilizar otros AVD ni cuentas. Se deshabilitaron Wi-Fi y datos antes de instalar las apps. No se inició sesión ni se sincronizó con Supabase.

## Comprobación de los datos

El usuario guardó `Respaldos/tali-respaldo-20261209-093058.json`, de 28.425 bytes. Se recuperó en una base temporal y pasó las 28 comprobaciones. Contiene 13 productos, 10 clientes, 9 pedidos, 26 movimientos, 1 usuario, 2 proveedores y 1 cuenta por pagar; no contiene cotizaciones ni solicitudes web.

SHA-256 antes y después de la prueba: `8CDB163EF5AC6C0349C6DF3F080F71C229773E8E783B1CE1D25877588C3014C3`. El original no cambió. Evidencia actual: `artifacts/current-backup-migration-validation.log` y `artifacts/current-backup-validation-result.json`. No se copiaron datos personales a la documentación ni a los registros de comprobación.

La revisión anterior utilizó `Respaldos/tali-respaldo-20260923-183935.json`, de septiembre; su evidencia histórica se conserva pero ya no es la referencia de datos para esta migración.

Se compararon los campos completos de productos, clientes, cotizaciones, pedidos, movimientos, solicitudes, usuarios, proveedores y cuentas por pagar, junto con sus detalles anidados y sus identidades. El escenario sintético agrega también historial eliminado, movimientos anulados y cuentas por pagar con pagos vinculados. Se verificaron ingreso/egreso y saldo por cobrar, recarga desde SQLite y repetición sin duplicados.

La primera comparación textual detectó diferencias en el sufijo de fechas UTC: SQLite conserva ticks y no el `Kind`/sufijo del JSON. La comprobación se corrigió para comparar valores temporales, sin ignorar diferencias de fecha u hora; no se cambió código de producto ni se descartaron campos del respaldo para hacer pasar la prueba.

## Estado de las condiciones antes de migrar

1. Respaldo actual generado, guardado fuera de la app y validado localmente. Conservar una segunda copia independiente. Si se siguen registrando operaciones en la app antigua, volver a exportar y validar un respaldo al momento de la transición.
2. Acceso confirmado por el usuario y llegada a la pantalla principal comprobada en la app QA. La sesión y las claves de biometría antiguas no están en el JSON ni se trasladan con la firma nueva: el teléfono requerirá su propio inicio de sesión.
3. Selector, confirmación, recuperación de los 62 registros, repetición sin duplicados y persistencia tras reinicio de la app QA: aprobados con el respaldo actual. No se eludió la puerta de acceso.
4. Comprobar el efecto de la sincronización automática tras ese inicio de sesión. Puede descargar registros antes de recuperar el JSON; el recuperador rechaza conflictos de identidad y pagos asociados a pedidos/cuentas que ya existan. Las pruebas locales no garantizan que no aparezcan esos conflictos con la nube real.
5. Revisar nombre, saludo, moneda y conexión: recuperar registros conserva la configuración del destino, no copia automáticamente la configuración del respaldo. La identidad de negocio del respaldo histórico sí coincide con la instalación nueva.
6. Conteos, saldos, detalles e historial del respaldo actual conservados en el SQLite nativo, incluso tras reiniciar la app QA. Definir ahora la transición en el teléfono con control de sincronización; este ensayo no habilita por sí solo el acceso de negocio del APK de producción.

No se ejecutó la transición en el teléfono. La recuperación local del respaldo actual está demostrada en Android con las fuentes de producción; sigue pendiente controlar y validar la sincronización al usar el APK Release, donde la sincronización automática no está bloqueada como en QA. Mantener la app del negocio y ambas copias del respaldo mientras se resuelve ese punto.

## Repetir las pruebas de datos

```powershell
dotnet run --project qa/DeleteCancelRegression/DeleteCancelRegression.csproj -c Release --no-restore -p:DomainOnly=false -- --pre-migration --backup "Respaldos/NOMBRE-DEL-RESPALDO-ACTUAL.json"
```

El nombre de ejemplo debe sustituirse por el archivo real, sin editar su contenido. Los registros originales se abren solo en lectura. Las escrituras se realizan en directorios temporales de prueba; no hay llamadas a Supabase en este guion.

Evidencias locales: `artifacts/pre-migration-data-checks.log`, `pre-migration-full-regression.log`, `pre-migration-apk-verification.log`, `pre-migration-payload-comparison.json`, `pre-migration-update-signature-test.log`, `pre-migration-install-new.log`, `pre-migration-same-key-reinstall.log`, `pre-migration-login-result.json` y `pre-migration-login.png`.

NU1900 impidió consultar datos de vulnerabilidades de NuGet, pero las pruebas se ejecutaron con las dependencias locales. La auditoría de dependencias no queda acreditada por esta revisión.

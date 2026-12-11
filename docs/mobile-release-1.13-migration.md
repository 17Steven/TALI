# TALI 1.13: migración con sincronización pausada

## Cierre del ensayo real 1.13 — 9 de diciembre de 2026

El usuario inició sesión en el APK Release real `com.tali.crochetstudio`, versión 1.13/código 15, en `emulator-5582`. La nube inició y permanece en pausa. Se recuperaron los 62 registros desde el selector Android; repetir la recuperación agregó cero registros y volvió a exigir revisión local.

El respaldo exportado desde el APK real pasó 11 comparaciones completas: todos los campos y detalles de las nueve colecciones, identidad del negocio y exclusión del consentimiento del dispositivo. Se capturó únicamente el JSON compartido mediante el selector Android hacia la app QA; no se leyó el almacenamiento privado del Release ni credenciales. Conteos, cuatro saldos locales y siete campos de configuración coinciden con el respaldo original.

La revisión real de nube, exclusivamente de lectura, terminó sin conflictos y sus cuatro saldos coinciden con el respaldo. Se eligió **Mantener en pausa**. La sincronización bidireccional no se activó ni se validó. La última pantalla confirma pausa y revisión local pendiente tras repetir la recuperación.

El respaldo original y el APK conservan sus SHA-256 verificados. El teléfono del negocio no se modificó. Antes de la transición física se requiere un respaldo vigente si hubo operaciones posteriores. Se continúa sin Docker por decisión del usuario.

Evidencia: `artifacts/migration-real-final-validation.json`, `migration-real-full-export-comparison.log`, `migration-real-local-summary-validation.json`, `migration-real-cloud-financial-comparison.json`, `migration-real-replay-result.json` y `migration-real-final-ui.json`.

## Preparación anterior (contexto histórico)


Fecha: 9 de diciembre de 2026. Candidato Release local, código 15, aplicación `com.tali.crochetstudio`.

## Comportamiento

- Una instalación sin consentimiento local inicia con la sincronización pausada. Iniciar sesión y volver a la app no habilita el envío ni la descarga de datos del negocio.
- El servicio bloquea tanto la sincronización normal como la recuperación remota antigua antes de solicitar tokens o hacer HTTP. Cada solicitud normal vuelve a comprobar la pausa, para bloquear operaciones que hubieran quedado en cola.
- La recuperación desde JSON vuelve a pausar el servicio e invalida cualquier revisión previa, incluso cuando el archivo ya estaba recuperado. El respaldo y los datos actuales no pueden habilitar la sincronización por sí mismos.
- El estado se guarda en `files/sync-mode.json`, separado del SQLite y de los respaldos JSON. Se excluye de Android Auto Backup y transferencia entre dispositivos. Un archivo ausente, incompleto o corrupto deja la nube en pausa.

## Recorrido de activación explícita

1. Iniciar sesión y recuperar el respaldo desde Configuración.
2. En **Modo de migración → Revisar datos locales**, comprobar conteos, ingresos, egresos, por cobrar y por pagar. Confirmar **Los datos coinciden** guarda solo la revisión local.
3. Pulsar **Revisar nube y activar**. La app consulta el negocio y doce tablas usando únicamente GET; no mezcla registros ni escribe datos de negocio. Usa el token Auth normal, sin service_role. Puede refrescar la sesión Auth cuando sea necesario.
4. La revisión comprueba acceso al negocio, nombre/saludo/moneda, identidad local/remota, versiones de registros y conflictos con cambios locales pendientes. Consulta todas las páginas y calcula saldos de nube excluyendo anulados, eliminados y cuentas canceladas. Muestra los saldos de nube junto a los locales. La operación tiene un límite global de 45 segundos.
5. Solo una revisión completa sin conflictos permite mostrar la confirmación **Activar** / **Mantener en pausa**. Cancelar conserva la pausa. Activar guarda el consentimiento y recién entonces inicia la sincronización normal, que puede enviar y recibir cambios.

Un fallo de conexión, permisos, esquema, conflicto o almacenamiento impide activar. Guardar cambios locales mientras se está pausado invalida la revisión anterior. **Pausar sincronización** espera la operación en curso, guarda la pausa y detiene la programación automática; no revierte operaciones ya confirmadas antes de la pausa.

La revisión no es una conciliación contable global ni elimina la posibilidad de cambios concurrentes posteriores en el servidor. Si aparecen conflictos, no se fuerzan identidades ni se sobreescribe la nube: se mantiene la pausa para investigar. No se probó ni activó una sincronización real durante esta preparación.

## Paquete

- APK: `artifacts/TALI-1.13-migration-paused.apk`.
- SHA-256: `D7C92A1A78A625757EA0E5BCC403792C70AC34CF9A81CECE182EE6156D22605C`.
- Certificado TALI Release: `3726ab264a493ae30acb73a8cf038d2426e2d573c9c0f5bb441b19d7457a50e4`.
- Comparte la nueva clave de 1.12; **no actualiza directamente** la instalación antigua 1.11 con otra firma. Las entregas anteriores permanecen intactas.

## Verificación

- 235 comprobaciones de negocio aprobadas con SQLite real y transportes HTTP aislados. Incluyen 23 casos del modo de migración, sus bloqueos de red, revisión financiera, paginación, corrupción de consentimiento y persistencia.
- 86 comprobaciones de acceso aprobadas.
- 28 comprobaciones del respaldo actual `tali-respaldo-20261209-093058.json` aprobadas; original intacto.
- Publicación Release terminada correctamente; firma, versión 1.13/código 15 y exclusiones Android del consentimiento comprobadas dentro del APK.
- Candidato instalado en el emulador aislado `emulator-5582`. El inicio de sesión y recorrido nativo de **este nuevo APK real** quedan pendientes de la intervención del usuario. El ensayo anterior con el host QA ya recuperó los 62 registros correctamente, pero no sustituye esta validación del nuevo modo.

Evidencia: `artifacts/migration-mode-regression.log`, `migration-mode-login-regression.log`, `migration-mode-current-backup-checks.log`, `migration-mode-release-publish.log`, `migration-mode-apk-signature.log`, `migration-mode-android-backup-rules.log` y `migration-mode-real-apk-handoff.json`.

El teléfono del negocio no se modificó. No desinstalar su app todavía. Si hay nuevas operaciones desde el respaldo del 9 de diciembre, exportar y verificar una instantánea nueva antes de una transición física.

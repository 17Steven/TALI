# Fase 1: validación de Android

Fecha: 7 de diciembre de 2026. Código de producto base: `ca82c1b`; APK de referencia: 1.11, código 13. El usuario indicó continuar por ahora solo con pruebas locales y recuperar únicamente registros faltantes conservando los actuales. Hay cambios de producto posteriores a ese commit y al APK. Esta ejecución no instala APK, no cambia datos del negocio y no accede a Supabase.

## Resultado de esta ejecución

| Comprobación | Resultado | Límite |
|---|---|---|
| Acceso y sesiones | 86 comprobaciones aprobadas | Vista de producción sin renderizado Android y transportes aislados; no acredita cuenta real, biometría ni keystore físico |
| Negocio y SQLite | 212 comprobaciones aprobadas | SQLite real en Windows con datos temporales; HTTP y autenticación simulados |
| Compilación Android | Debug correcta con el nuevo flujo; 0 errores y 0 advertencias | Resultado en `artifacts/phase1-restore-android-build.log`; no sustituye el APK de referencia |
| Dispositivos | `adb devices -l` no encontró dispositivos | Pruebas físicas aplazadas por indicación del usuario |
| Firma y versión APK | Verificadas en fase 0 | No demuestra que una actualización real conserve datos y sesiones |

Comandos ejecutados desde la raíz:

```powershell
dotnet run --project qa/LoginRegression/LoginRegression.csproj -c Release --no-restore
dotnet run --project qa/DeleteCancelRegression/DeleteCancelRegression.csproj -c Release --no-restore -p:DomainOnly=false
dotnet build Tali.Mobile/Tali.Mobile.csproj -f net10.0-android -c Debug --no-restore -v minimal
```

Registros locales: `artifacts/phase1-login.log`, `artifacts/phase1-business-sqlite.log` (194 comprobaciones antes del nuevo flujo) y `artifacts/phase1-restore-regression.log` (212 comprobaciones incluyendo recuperación). La ejecución de negocio emitió NU1900 porque no pudo consultar la información de vulnerabilidades de NuGet; las pruebas finalizaron correctamente. No se considera realizada una auditoría de dependencias.

## Cobertura y trabajo pendiente

| Flujo | Evidencia local disponible | Pendiente para aceptar el flujo completo |
|---|---|---|
| Acceso | Envío duplicado, progreso, errores, reintento, límite de 45 segundos, persistencia/refresco de sesiones y diagnóstico sin datos sensibles | Ingreso y reingreso con cuenta de pruebas, cancelación biométrica, cierre/reapertura y red interrumpida en teléfono |
| Clientes y productos | Persistencia de ediciones, listas, filtros, borrado lógico e historial enlazado | Crear, editar y consultar desde formularios; validaciones y teclado en pantalla pequeña |
| Cotizaciones y pedidos | Persistencia de relaciones, detalles y estados; protección de cotizaciones enlazadas; cancelaciones y saldos | Ejecutar cotizador, descuentos, venta detal/mayorista y conversión desde la interfaz; impedir conversión duplicada |
| Finanzas | Cancelaciones, anticipos, sobrepagos y totales; protección de referencias | Registrar movimientos y contrastar reportes desde la interfaz |
| Cuentas por pagar | Pagos parciales/totales, redondeo, operación repetida, anulación, historial, recarga SQLite y preparación offline | Completar el recorrido desde formularios Android; concurrencia real corresponde a fase 2 |
| Respaldo | Exportación, migración inicial y recuperación selectiva probadas; copia previa y reversión transaccional ante fallo | Selector de archivos, confirmación y compartir copia previa en teléfono aún sin validar |
| Actualización | Migración de SQLite antiguo y JSON; preservación de registros existentes | Instalar una actualización sobre una versión anterior con datos sintéticos y comprobar también sesiones |

Las comprobaciones estructurales que inspeccionan código de UI incluidas en el total de negocio no equivalen a interactuar con esa UI.

## Hallazgo F1-01: falta un flujo general de restauración

Estado: implementado y probado localmente; validación Android pendiente. Prioridad: alta para cerrar conservación y recuperación.

Situación original: `TaliStore.CreateBackupAsync` exportaba el estado a JSON y `MainPage.ShareBackupAsync` permitía compartirlo, sin una acción general de recuperación. La recuperación fija antigua de movimientos no reemplazaba ese flujo y ya no se exponía en la entrega 1.11.

`TaliStore.LoadAsync` puede migrar `tali-data.json` cuando todavía no existe configuración en SQLite. Esa capacidad interna se comprobó con un JSON recién exportado en un directorio temporal nuevo. No se presenta como restauración disponible para el usuario ni como prueba de actualización de APK.

Se agregaron siete comprobaciones en `qa/DeleteCancelRegression/BackupRoundTripRegression.cs`: detalles anidados, negocio y notas, referencias entre entidades, dinero, identidades, archivo migrado conservado y protección de una base existente contra un JSON posterior. Pasaron usando SQLite real.

Implementación actual: Configuración → Recuperar registros de un respaldo → seleccionar JSON → confirmar recuperación de faltantes. El servicio valida límite de 10 MB, negocio, identidades explícitas, listas, referencias e importes antes de escribir. Conserva configuración y sesiones actuales; no modifica registros existentes ni sus detalles anidados y no resucita eliminados. Repetir el archivo no duplica registros.

Se rechazan identificadores locales incompatibles, registros sin identidad y pagos faltantes enlazados a pedidos o cuentas ya existentes, pues incorporarlos podría alterar saldos actuales. La recuperación es conservadora y no promete combinar arbitrariamente respaldos de distintos dispositivos.

Antes de guardar cambios se escribe una copia JSON en el directorio privado `restore-history`, con nombre único. Si la copia falla, no se aplica la recuperación. Las tablas se guardan en la transacción SQLite existente; ante fallo de SQLite se conservan los registros persistidos y se repone el estado en memoria. Tras recuperar se ofrece compartir la copia previa. Desinstalar la app también elimina esas copias privadas si no se compartieron.

La recuperación espera a que termine la sincronización en curso; la sincronización manual usa ahora el mismo semáforo que la automática. Durante la escritura se deshabilita la página para evitar acciones simultáneas. La recuperación no llama a Supabase; los registros siguen las reglas habituales de sincronización cuando esta vuelva a ejecutarse. No se verificó su reconciliación contra un servidor real: corresponde a fase 2.

Se añadieron 18 comprobaciones de recuperación en `RestoreBackupRegression.cs`, incluyendo fallo transaccional provocado mediante un trigger SQLite y fallo al crear la copia previa. Pasaron en SQLite real. No son pruebas del selector ni del renderizado Android.

## Cierre de fase

Estado: en curso, validación local aprobada. No cerrada al 100%.

Para cerrarla faltan validar F1-01 en Android, las pruebas de interfaz del cuadro anterior, la recuperación en dispositivo y la actualización sobre instalación previa. Por indicación del usuario, las pruebas físicas quedan aplazadas. El APK 1.11 de referencia no se sobrescribió y no incluye la nueva opción.

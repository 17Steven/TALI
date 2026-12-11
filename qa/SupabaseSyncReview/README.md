# TALI NUBE PRUEBAS

Host Android de pruebas, no distribuible al negocio: paquete `com.tali.synctest`. Enlaza pantallas, SQLite, Auth, SecureStorage y sincronización reales del proyecto móvil. No comparte almacenamiento con `com.tali.crochetstudio` ni con el ensayo anterior `com.tali.migrationreview`.

Solo permite HTTPS al proyecto `ovxmbocmwcogwodttgwk.supabase.co`, puerto 443, para REST y los endpoints Auth de acceso/settings/logout. Las redirecciones están desactivadas. El filtro bloquea producción incluso si se recuperara por error una configuración distinta. El backup Android está desactivado.

La primera ejecución crea una configuración local para `TALI PRUEBAS` y el UUID `e0667021-d0a5-483a-b4a5-385c26f0b527`. No importa el respaldo real ni contiene contraseñas o claves administrativas. La configuración pública de compilación procede de `artifacts/supabase-test-20261209/environment.json`, generado durante la preparación del entorno. La sincronización empieza pausada y requiere la misma revisión y confirmación que la app real.

```powershell
dotnet build qa/SupabaseSyncReview/SupabaseSyncReview.csproj -c Debug -f net10.0-android --ignore-failed-sources -p:NuGetAudit=false
```

Instalar únicamente en el emulador aislado `emulator-5582`. Usar las cuentas ficticias del entorno, no las credenciales del negocio. La ubicación de las credenciales generadas se registra localmente en `artifacts/supabase-test-20261209/private-location.json`; el archivo real está en el directorio temporal privado, fuera del repositorio. No copiarlo al APK ni a logs.

Prueba de integración con dos SQLite temporales y el servicio real de producción:

```powershell
dotnet run --project qa/DeleteCancelRegression/DeleteCancelRegression.csproj -c Release --no-restore -p:DomainOnly=false -- --supabase-sandbox
```

Esta opción requiere el entorno ya creado. Usa datos ficticios y conserva cada ejecución en pruebas. No borra ni reinicia tablas. El transporte rechaza producción, HTTP y otros puertos antes de hacer solicitudes. Comprueba RLS, activación explícita, tres tipos de detalles, ida y vuelta, pagos, cancelación y recuperación de fallos. La pérdida de conexión se simula en el transporte; PostgreSQL y las solicitudes aceptadas son reales.

Para comparar una copia del SQLite de esta app Android con el servidor, sin importar un respaldo antes de comparar:

```powershell
dotnet run --project qa/DeleteCancelRegression/DeleteCancelRegression.csproj -c Release --no-restore -p:DomainOnly=false -- --supabase-native-db RUTA_PRIVADA_A_LA_COPIA.db3
```

Esta segunda opción solo lee la nube y trabaja sobre otra copia local. Comprueba integridad, configuración de destino, UUID de las doce tablas de datos y cuatro saldos. No certifica igualdad completa de todos los campos ni concurrencia simultánea entre dos teléfonos. No lee almacenamiento de autenticación Android.

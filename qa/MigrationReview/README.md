# Ensayo de migración con acceso real y datos locales

App de pruebas no distribuible: `com.tali.migrationreview`, nombre visible `TALI Migracion PRUEBA`. Usa por enlace las fuentes reales de App, LoginPage, MainPage, componentes, modelos y almacenamiento de Tali.Mobile. No modifica el APK firmado de producción.

La única sustitución de servicios es deliberada: `DisabledBusinessSync` bloquea sincronización normal, manual y recuperación remota de movimientos. El cliente de Auth utiliza el servicio real y SecureStorage real, con un transporte que permite únicamente HTTPS al host Supabase configurado y los endpoints de settings/token/logout. Las redirecciones HTTP están desactivadas. No se aceptan rutas REST, Edge Functions, otros hosts o puertos. No registrar cuerpos de peticiones, credenciales, tokens ni capturas mientras el usuario escribe.

El inicio de sesión es real: solo el usuario introduce su contraseña en la ventana del emulador. No se simula una autenticación exitosa ni se elude la puerta de acceso. Los registros del respaldo, cuando se recuperen, se guardan solo en el SQLite de esta app de ensayo. El backup del sistema Android está desactivado para este host.

Ejecutar solo en el AVD aislado `tali_migration_signin`, puerto 5582, creado el 9 de diciembre de 2026. Nunca instalar en el teléfono del negocio. No hay instalación de la app de producción en ese AVD nuevo, para evitar que el usuario entre por error en una app con sincronización habilitada.

Comprobación portable del filtro (transporte simulado, no envía credenciales):

```powershell
dotnet run --project qa/MigrationReview/Checks/Checks.csproj -c Release --no-restore
```

Compilación de la app de ensayo:

```powershell
dotnet build qa/MigrationReview/MigrationReview.csproj -c Debug -f net10.0-android --no-restore
```

No constituye una prueba del APK Release de producción ni de su sincronización real. Permite comprobar el acceso y el recorrido de recuperación con las mismas fuentes y APIs Android, manteniendo aisladas las operaciones del negocio.

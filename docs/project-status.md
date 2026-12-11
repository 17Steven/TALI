# Estado y fases de TALI

Base revisada: 7 de diciembre de 2026. Commit de producto de referencia: `ca82c1b` (5 de diciembre de 2026). Hay cambios locales posteriores: recuperación Android, correcciones SQL de acceso y envío atómico, y preparación Wompi sandbox. No están en el APK 1.11 conservado ni se publicaron servicios. Existe un APK 1.12 candidato con firma incompatible: no usarlo como actualización.

Este documento es el punto de entrada vigente. Las notas específicas explican sus entregas; los documentos históricos no sustituyen este estado. Implementado significa que existe código; probado localmente no significa validado en producción.

Recuperación del cliente del 11 de diciembre: respaldo `tali-respaldo-20261211-101235.json` validado con 28 comprobaciones y comparado contra producción. Se importaron, por autorización del usuario, únicamente 29 movimientos financieros y 8 detalles de pedidos faltantes, mediante transacción ensayada con rollback. Se verificó campo a campo la conservación de los 68 registros previos y del archivo fuente, sin conflictos ni pagos semánticamente duplicados contra los existentes. Nube final: 55 movimientos y 9 detalles; ingresos activos 2.735.000 COP y egresos activos 2.657.387 COP. No se modificaron cuentas Auth, membresías ni configuración del negocio. Evidencia: `artifacts/client-import-verification.json`. Falta confirmar la descarga en el Samsung del cliente; no requiere restaurar este JSON nuevamente. La validación confirma que el archivo es recuperable; no identifica por sí sola la causa exacta del rechazo en ese teléfono.

Pendiente de baja prioridad por decisión del usuario: publicación en Google Play. No se inició la publicación. Investigación activa: instalación rechazada en Samsung del cliente con mensaje genérico «No se instaló la app». El APK 1.19 tiene firma válida y coincide con la entrega; incluye arm64-v8a y x86_64, sin armeabi-v7a. Faltan modelo, Android y versión instalada para distinguir incompatibilidad de arquitectura, firma anterior, bloqueo del instalador u otra causa. Conservar app y datos del cliente.

Finanzas del 11 de diciembre: **1.19, código 21**, añade ventas directas sin stock ni pedidos, tarjetas con condiciones opcionales y cuotas calculadas, y gastos recurrentes de importe fijo o variable. Pasaron 23 comprobaciones nuevas de dominio/SQLite, 251 regresiones existentes, 95 de acceso y 15 pruebas en Supabase independiente con dos SQLite. La migración financiera se aplicó a pruebas y producción; las huellas verifican datos, políticas y RLS de producción conservados. [Entrega y límites de operación](mobile-release-1.19-finance.md). APK firmado: `artifacts/TALI-1.19-finanzas.apk`.

Login del 11 de diciembre: **1.18, código 20**, aplica el diseño aprobado con fotografía de crochet, logo original, campos con etiquetas persistentes, control para mostrar contraseña y ayuda desplegable. Conserva autenticación, biometría y sincronización automática de 1.17. Pasaron 95 comprobaciones de acceso y la compilación Android; el diseño se revisó en el emulador aislado. APK firmado: `artifacts/TALI-1.18-login.apk`. [Entrega 1.18 y evidencia](mobile-release-1.18-login.md). Las notas anteriores que siguen conservan su contexto histórico.

Sincronización automática del 10 de diciembre: **1.17, código 19** elimina el paso manual de activación en el uso normal. Valida la sesión, activa y descarga al entrar; envía cambios locales y recibe avisos Realtime con reconciliación de respaldo cada 15 segundos mientras la app está activa. Publicación de las 13 tablas habilitada en pruebas y producción, conservando datos y RLS. Pasaron 251 pruebas comerciales, 12 casos de activación/WebSocket/ida y vuelta y la integración de dos SQLite con reintentos. [Entrega 1.17](mobile-release-1.17-auto-sync.md). Los estados que siguen son históricos; el requisito anterior de activación manual queda reemplazado.

Termómetro del 10 de diciembre: **1.16, código 18**, con las tarjetas originales de ingresos y egresos del mes en Reportes y una vista independiente Termómetro, accesible desde ambas tarjetas y la barra inferior. Diseño con controles compactos, balance azul destacado, gráfico nativo y detalle por fecha. Permite día, semana, mes, año e historial; los pendientes mantienen su alcance actual. El rediseño pasó 16 casos financieros y 15 comprobaciones nativas de navegación, períodos y detalle; el mismo modelo ya tenía 251 regresiones comerciales aprobadas. APK firmado vigente: `artifacts/TALI-1.16-termometro.apk`; host de pruebas instalado y revisado visualmente en el emulador. No se cambiaron datos ni esquema de producción. Ver [entrega 1.16](mobile-release-1.16-reports.md).

Configuración de producción del 10 de diciembre: el usuario eligió `jhonsty20000@gmail.com` como Administrador y la otra cuenta existente como Operador. Migración de membresías por UUID y políticas aplicada en una transacción, con huellas comerciales antes/después coincidentes. Servicio administrativo desplegado y rechazo anónimo verificado; roles/RLS comprobados mediante contextos autenticados de PostgreSQL, sin solicitar contraseñas. APK **1.15, código 17**, compilado, firmado y actualizado en el emulador. Falta el acceso humano al nuevo Release, la transición física y la activación de sincronización; no se hicieron altas ficticias en producción. Ver [entrega 1.15](mobile-release-1.15-security.md). Los estados siguientes describen etapas anteriores.

Seguridad del 10 de diciembre: membresías por UUID Auth, roles Administrador/Operador/Consulta, validación antes del acceso, RLS de lectura/escritura y gestión de cuentas desde Android implementadas y desplegadas solo en `tali-sync-pruebas`. Alta completa desde el formulario nativo comprobada con una cuenta ficticia y login posterior. Pruebas: 235 comerciales, 95 de acceso, 8 de handler y 25 reales de permisos aprobadas. El APK Release 1.14 del negocio no contiene estos cambios todavía; hay un APK aislado de pruebas. Ver [usuarios y seguridad](user-security.md), con límites y despliegue pendiente de producción.

Entrega del 10 de diciembre: **1.14, código 16**, compilada y firmada con la clave Release nueva. Incorpora la corrección de serialización de detalles validada contra Supabase. Volvieron a pasar 235 regresiones y 43 comprobaciones de integración en el proyecto independiente de pruebas. Android aceptó la actualización 1.13→1.14 en el emulador sin desinstalar. Solo el host aislado de pruebas tiene sincronización activada; no se cambió el teléfono ni la base de producción. Ver [entrega 1.14](mobile-release-1.14-sync.md). Los estados 1.13 y anteriores que siguen son históricos.

Actualización de sincronización del 9 de diciembre: proyecto gratuito `tali-sync-pruebas` creado y separado de producción; RLS e integración de ida y vuelta aprobadas con datos ficticios y dos SQLite. La app aislada **TALI NUBE PRUEBAS** quedó activa en el emulador, con UUID y saldos cotejados con el servidor y un cliente creado desde Android sin duplicados. El APK del negocio sigue pausado. Se corrigió un campo null incompatible en los detalles; la corrección está en las fuentes y en el host de pruebas, pero requiere una nueva entrega Release firmada antes de migrar el teléfono. Ver [entorno de pruebas](supabase-test-environment.md).

Entrega Android anterior: **1.13, código 15**, con modo de migración que inicia pausado, revisión local y consulta de nube sin escrituras antes de una activación explícita. Candidato `artifacts/TALI-1.13-migration-paused.apk`, firmado con la nueva clave. Pasaron 235 comprobaciones de negocio, 86 de acceso y 28 del respaldo actual. Ensayo del APK real aprobado: 62 registros recuperados, comparación completa del respaldo exportado, repetición sin duplicados y revisión de nube sin conflictos con los cuatro saldos coincidentes. Se mantuvo la nube en pausa. La migración del teléfono y la activación de sincronización real siguen pendientes. Se continúa sin Docker por decisión del usuario. Ver [entrega 1.13](mobile-release-1.13-migration.md). Las notas de versiones anteriores de abajo conservan su contexto histórico.

Actualización del 9 de diciembre de 2026: el usuario autorizó una nueva clave Android. Se creó y verificó `artifacts/TALI-1.12-new-release-key.apk` con una firma TALI Release propia. Permite mantener futuras actualizaciones de esa nueva línea, pero no actualizar directamente el APK 1.11 con firma anterior. Detalles y ubicación privada de la clave en [nueva firma Android](android-signing-20261209.md). Sigue pendiente validar la migración de datos y las pruebas físicas.

Validación previa del 9 de diciembre: 28 comprobaciones de recuperación pasaron con SQLite real y un respaldo histórico; 212 regresiones de negocio también pasaron. En un emulador aislado se comprobó el rechazo de actualización entre firmas, la instalación limpia del nuevo APK y su apertura hasta el login. **No migrar aún el teléfono del negocio:** falta el respaldo actual que el usuario indicó que guardará, el acceso real y la recuperación desde Android. Ver [validación previa](pre-migration-validation-20261209.md).

Actualización posterior del mismo día: el respaldo actual `tali-respaldo-20261209-093058.json` ya pasó las 28 comprobaciones, conservando registros, detalles y saldos, sin duplicados ni cambios al archivo original. El pendiente de respaldo actual queda resuelto para esta instantánea. Aún falta el ensayo autenticado de acceso y recuperación en Android antes de migrar el teléfono real.

Ensayo Android completado después: el usuario inició sesión en `com.tali.migrationreview`; se recuperaron los 62 registros desde el selector nativo, se repitió sin duplicados y se comparó el SQLite realmente guardado con el respaldo actual. Pasaron 28 comprobaciones antes y después de cerrar/reabrir la app QA. La recuperación local queda validada; la transición del teléfono sigue pendiente de controlar la sincronización del APK Release, que el host QA bloquea deliberadamente.

## Reglas de trabajo

1. Registrar aquí el estado vigente, las decisiones y los pendientes al cerrar cada fase.
2. Proteger datos y sesiones: evitar borrados, reinstalaciones y cambios de cuentas; cualquier migración debe tener respaldo y procedimiento de recuperación.
3. Cerrar flujos completos: creación, consulta, modificación, errores y recuperación cuando aplique.
4. Distinguir demostración y producción; no mezclar sus datos ni sus confirmaciones.
5. Verificar en el entorno pertinente: Android en dispositivo, web en móvil y escritorio, permisos y sincronización en un entorno de pruebas.
6. Entregar cambios pequeños y reversibles, con alcance y pruebas explícitos.
7. Informar qué cambió, qué se probó, qué falta y qué riesgo queda. No presentar una compilación como prueba de operación real.
8. Resolver acceso, datos y pedidos antes de ampliar funciones o pulir aspectos secundarios.

## Inventario vigente

| Área | Evidencia de implementación | Pendiente de validación |
|---|---|---|
| Android | .NET MAUI `net10.0-android`; proyecto 1.12, código 14; entrega vigente conservada 1.11, código 13 | Firma original no encontrada, flujos físicos completos y actualización conservando información |
| Gestión | Clientes, productos, cotizaciones, pedidos, finanzas, cuentas por pagar, reportes y respaldos en código y notas de entrega | Operación integral, cálculos y recuperación con casos representativos |
| Datos | SQLite local; metadatos y servicio de sincronización | Conflictos, reintentos y consistencia entre dos dispositivos |
| Acceso | Supabase Auth, SecureStorage, biometría y diagnóstico de acceso | Sesiones y almacenamiento seguro en dispositivo real |
| Supabase | Esquemas y políticas en `docs/db`; sincronización privada y acceso público restringido diseñados | Estado desplegado, migraciones, aislamiento entre negocios y concurrencia; no comprobados en esta fase |
| Web | Blazor `net10.0`; catálogo, carrito, solicitud y vitrina interactiva | Flujo con datos reales y recepción en Android |
| Configuración web | `Tali.Web/wwwroot/appsettings.json`: `Storefront.Mode = Demo`; también existe servicio Supabase | Activación y verificación del modo real; pagos y despliegue por definir |
| Prototipo HTML | `index.html`, `app.js`, `styles.css` | Referencia histórica; no es el frente vigente de la tienda Blazor |

## Entregas identificadas

- APK conservado: `artifacts/TALI.apk`, 31 893 973 bytes, fecha de archivo 21 de octubre de 2026.
- SHA-256 del APK: `4DBF62809F15ED509C89DE59D9D2D4DF799BD2EDF73B65DEE45C6CB71FCD2C43`.
- Versión del APK comprobada con `aapt dump badging`: `com.tali.crochetstudio`, versión 1.11, código 13. Firma verificada con `apksigner verify --print-certs`: `CN=Android Debug, O=Android, C=US`; certificado SHA-256 `f35ac7fe86e5dc84a910c95f2ff0d372d5ccb7839e2bff3f72bbbd3341d1cbc0`. Coincide con [la nota de entrega](mobile-release-1.11.md). No se reemplazó el APK.
- Web vigente: código de `Tali.Web` en `ca82c1b`; no se comprobó una URL desplegada.
- Solución recomendada para Android: `TALI.slnx`. La web se compila mediante su proyecto, pues esa solución solo incluye Android.

## Organización de archivos

Se conserva la ubicación de los archivos para no romper referencias ni perder evidencias. Clasificación de lo existente:

| Ubicación | Uso y tratamiento |
|---|---|
| `Tali.Mobile/`, `Tali.Web/` | Proyectos vigentes |
| `docs/`, `qa/*Regression/`, `Tali.Web/Checks/` | Documentación y comprobaciones reutilizables |
| `artifacts/TALI.apk` | Entrega Android conservada; no sobrescribir como efecto de una comprobación |
| Otros APK y registros en `artifacts/` | Historial y evidencia local; no equivalen a nuevas entregas |
| Capturas, vídeos y scripts en `qa/` | Evidencias locales e históricas; conservar con su contexto |
| `Tali.Web.blazor-work/`, `.sites-retire/` | Carpetas locales sin seguimiento; no se consideran fuente vigente ni se incorporan automáticamente |
| `Respaldos/` | Respaldos locales excluidos de Git |

Al inicio no había modificaciones de archivos versionados, pero sí numerosos archivos sin seguimiento. No se borran, mueven, agregan a Git ni ocultan mediante exclusiones generales. La revisión y eventual archivo de esas carpetas es una tarea separada; no bloquea identificar la base vigente.

## Fases y criterios de cierre

| Fase | Alcance | Criterio de cierre | Estado |
|---|---|---|---|
| 0 | Base, documentación, inventario y compilación | Documentación coherente, entregas identificadas y resultados de compilación registrados | Completada localmente el 7 de diciembre de 2026 |
| 1 | Android: acceso, gestión, cálculos, respaldo y actualización | Flujos esenciales en teléfono; conservación y recuperación verificadas | En curso: 86 comprobaciones de acceso y 212 de negocio aprobadas; recuperación implementada y probada localmente; pruebas físicas aplazadas por el usuario |
| 2 | Supabase y sincronización | Dos dispositivos consistentes; reintentos sin duplicados; aislamiento entre negocios | Correcciones SQL y guion de staging preparados; falta ejecutarlos en Supabase de pruebas |
| 3 | Tienda y operación | Solicitud real desde web recibida y atendida en Android; modalidad de pago definida | Envío atómico y Wompi sandbox preparados; 47 checks web y 8 de pagos aprobados; integración real pendiente |
| 4 | Preparación de salida | Despliegue, configuración, firma, instalación, actualización y recuperación verificadas | Web publicada solo a carpeta local; APK 1.12 compilado, pero firma incompatible bloquea actualización |
| 5 | Piloto | Usuarios y pedidos reales; sin errores críticos abiertos en los flujos acordados | Recorrido demo en navegador aprobado; piloto real pendiente de cuentas de pruebas, firma y teléfono |

Las fases nuevas no son las antiguas fases de base de datos de `docs/db/phase-*.md`.

## Verificación de fase 0

Entorno observado: Windows x64, SDK .NET 10.0.401, runtime 10.0.12, Android workload 36.1.69 y MAUI 10.0.20. No hay `global.json`; no se ha acreditado reproducibilidad en otra máquina ni igualdad binaria de APK.

Comandos desde la raíz, usando las dependencias ya restauradas:

```powershell
dotnet build Tali.Web/Tali.Web.csproj -c Release --no-restore -v minimal
dotnet build Tali.Mobile/Tali.Mobile.csproj -f net10.0-android -c Debug --no-restore -v minimal
dotnet run --project Tali.Web/Checks/Storefront.Checks.csproj -c Release --no-restore
```

Resultados:

| Comprobación | Resultado | Registro local |
|---|---|---|
| Web Release | Correcta; 0 errores, 0 advertencias | `artifacts/phase0-web-build.log` |
| Android Debug | Correcta; 0 errores, 0 advertencias | `artifacts/phase0-android-build.log` |
| Comprobaciones de tienda | 26 aprobadas; sin solicitudes HTTP | `artifacts/phase0-storefront-checks.log` |
| Firma del APK conservado | Verificación correcta; certificado Android Debug esperado | `artifacts/phase0-apk-signature.log` |
| Formato del diff | `git diff --check` sin errores de espacios; Git avisa de conversión LF/CRLF | Salida de la revisión local |

Para ejecutar `apksigner.bat` en esta máquina se estableció `JAVA_HOME` solo en el proceso de comprobación a `C:/Program Files/Android/openjdk/jdk-21.0.8`; no estaba disponible Java en el PATH de la consola. La compilación Android encontró ese JDK mediante su configuración existente.

En otra máquina se requiere instalar .NET 10, las cargas MAUI/Android y SDK/JDK compatibles y restaurar los proyectos. La compilación local no acredita instalación, firma de producción, red, permisos desplegados, pagos ni funcionamiento en un teléfono.

## Próximo trabajo

La [validación de fase 1](phase-1-android-validation.md) registra recuperación y límites físicos pendientes. Se recorrió la preparación local de las fases restantes en orden, sin dar por cumplidos sus criterios externos: [fase 2](phase-2-sync-validation.md), [fase 3](phase-3-web-payments.md), [fase 4](phase-4-release-readiness.md) y [fase 5](phase-5-pilot.md).

Decisiones confirmadas: Wompi; APK directo; web sin publicar; preparar y verificar localmente hasta disponer de Supabase de pruebas y cuenta Wompi sandbox. La búsqueda de la clave original dentro de TALI no la encontró. Para cerrar fases faltan esa clave, teléfono, SQL con roles reales y el recorrido de pago/sincronización en sandbox. El dominio y alojamiento se decidirán antes de una publicación posterior.

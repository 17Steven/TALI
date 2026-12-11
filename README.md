# TALI

Versión vigente: **1.19 (código 21)**. Ventas directas desde el catálogo, tarjetas con cuotas e intereses proyectados y gastos recurrentes. Conserva el login aprobado y la sincronización automática con Supabase. APK: `artifacts/TALI-1.19-finanzas.apk`. [Funcionamiento y validación](docs/mobile-release-1.19-finance.md). Los párrafos de versiones anteriores describen entregas históricas.

El candidato Android más reciente es **1.16 (código 18)**: Reportes conserva las tarjetas de ingresos y egresos del mes; ambas y la barra inferior abren la vista independiente Termómetro, con períodos diario, semanal, mensual, anual e histórico, gráficos y detalle por fecha. Conserva los roles y la gestión de usuarios; el administrador de producción ya está configurado. Consulta [la entrega 1.16](docs/mobile-release-1.16-reports.md). La migración del teléfono y la activación de sincronización de producción siguen pendientes.

El estado vigente, las reglas de trabajo, las fases y las comprobaciones de la base están en [Estado del proyecto](docs/project-status.md). Ese documento distingue implementación, pruebas locales y validación de producción.

La preparación local nueva incluye recuperación de respaldos y Wompi sandbox. El proyecto Android es 1.12 (14), pero su candidato tiene una firma distinta y **no sirve para actualizar la instalación existente**. La entrega anterior `artifacts/TALI.apk` permanece intacta. Consulta [preparación de entrega](docs/phase-4-release-readiness.md) y [pagos de prueba](docs/phase-3-web-payments.md).

El 9 de diciembre se creó una [nueva clave de firma](docs/android-signing-20261209.md) y el APK `artifacts/TALI-1.12-new-release-key.apk`. Esta nueva línea tampoco actualiza directamente la instalación antigua; requiere validar la migración de datos.

La entrega Android actual es **1.11 (código 13)**, con SQLite local y acceso y sincronización privada mediante Supabase. Consulta la [nota de entrega](docs/mobile-release-1.11.md) y la [configuración de Supabase](docs/db/README.md).

La [tienda Blazor](Tali.Web/) inicia en modo demo, sin cobros ni pedidos reales. Para ejecutarla en local: `dotnet run --project Tali.Web/Tali.Web.csproj`.

Las notas de Android 1.4 y la aplicación HTML de abajo se conservan como referencia histórica.

## Versión Android .NET MAUI

La app Android MAUI está en:

```text
E:\Jhonny\TALI\Tali.Mobile\Tali.Mobile.csproj
```

Y la solución está en:

```text
E:\Jhonny\TALI\TALI.slnx
```

Lee las instrucciones de configuración en:

```text
E:\Jhonny\TALI\Tali.Mobile\README-MAUI.md
```

APK Android lista para instalar:

```text
E:\Jhonny\TALI\artifacts\TALI.apk
```

La versión 1.4 incorpora formularios modales artesanales para clientes, productos,
cotizaciones, pedidos, ingresos, egresos y configuración: fondo atenuado, tarjeta
redondeada, cabecera con icono, campos agua marina y acciones fijas. Toda la
información se guardaba exclusivamente en SQLite dentro del celular en aquella versión. La versión actual incorpora acceso y sincronización privada mediante Supabase; consulta la documentación vigente enlazada al inicio.

---

## Versión local previa HTML

Aplicación construida desde `TALI_Propuesta_Arquitectura.md` para gestionar:

- Productos
- Clientes
- Presupuestos
- Conversión de presupuestos aceptados a pedidos
- Pedidos y estados de producción
- Finanzas con ingresos/egresos
- Dashboard y reportes exportables por impresión/PDF
- Backup e importación JSON

## Cómo abrirla

Abre este archivo en el navegador:

```text
E:\Jhonny\TALI\index.html
```

O haz doble clic en:

```text
E:\Jhonny\TALI\abrir-tali.bat
```

No requiere instalación, servidor ni internet. Los datos se guardan localmente en el navegador mediante `localStorage`.

## Archivos principales

- `index.html` — estructura de la aplicación.
- `styles.css` — diseño pastel-minimalista TALI.
- `app.js` — lógica completa, persistencia, CRUD, reportes y gráficos.
- `abrir-tali.bat` — acceso rápido para abrir la app en el navegador.
- `TALI_Propuesta_Arquitectura.md` — documento base original.

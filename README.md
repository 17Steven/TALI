# TALI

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
información continúa guardándose exclusivamente en SQLite dentro del celular.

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

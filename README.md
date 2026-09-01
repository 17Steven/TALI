# TALI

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

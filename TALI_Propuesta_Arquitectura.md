# TALI — Propuesta de Arquitectura y Diseño de App
### Gestión integral de presupuestos, pedidos, finanzas y reportes para mochilas de dama a crochet

---

## 0. Resumen ejecutivo

TALI necesita dejar de vivir repartida entre Excel y cuaderno. La app propuesta unifica **4 módulos centrales** (Productos, Presupuestos, Pedidos, Finanzas) alrededor de un **motor de Reportes** que es, por pedido explícito tuyo, el corazón del producto: cada módulo existe principalmente para alimentar de datos limpios al dashboard de estadísticas.

Principio de diseño: **capturar una vez, reportar siempre**. Si un dato no sirve para un reporte futuro, no debería pedirse en el formulario.

---

## 1. Stack tecnológico recomendado

Como programas en C# con .NET Framework (WinForms, formularios anexados vía DLL), la opción que más aprovecha tu experiencia es:

| Opción | Ventaja para ti | Consideración |
|---|---|---|
| **.NET MAUI (C#)** ⭐ recomendado | Mismo lenguaje, mismo ecosistema NuGet, arquitectura MVVM similar a separar formularios en módulos/DLL; SQLite local + posible sync futuro con Azure/Firebase | Requiere aprender XAML si no lo conoces; comunidad más chica que Kotlin |
| Kotlin + Jetpack Compose (nativo) | Máximo rendimiento y soporte oficial de Google | Curva de aprendizaje de un lenguaje nuevo |
| Flutter (Dart) | Diseño pixel-perfect muy controlable, ideal para la estética pastel-minimalista | Otro lenguaje nuevo, sin reutilizar tu experiencia en C# |

**Recomendación:** .NET MAUI. Tu costumbre de modularizar formularios como "piezas anexadas" en WinForms se traduce casi directo a **Pages + ViewModels por módulo** en MAUI, y podrías incluso reutilizar librerías .NET que ya conozcas.

Base de datos local: **SQLite** (vía `sqlite-net-pcl`), con posibilidad de sincronizar a la nube más adelante (Supabase o Firebase) cuando sumes colaboradores.

---

## 2. Estructura funcional (módulos y conexión)

```
                        ┌─────────────────────┐
                        │   MÓDULO PRODUCTOS   │
                        │ (mochilas, insumos,  │
                        │  presentaciones)     │
                        └──────────┬───────────┘
                                   │ define precios base / costos
                                   ▼
        ┌───────────────────┐          ┌───────────────────┐
        │ MÓDULO PRESUPUESTOS│ ───────▶│  MÓDULO PEDIDOS    │
        │ (cotización cliente)│ se acepta│ (producción/entrega)│
        └──────────┬─────────┘          └──────────┬─────────┘
                   │                                │
                   │ genera movimiento               │ genera movimiento
                   ▼                                ▼
                        ┌─────────────────────┐
                        │   MÓDULO FINANZAS    │
                        │ (ingresos, egresos,  │
                        │  costos, saldo)       │
                        └──────────┬───────────┘
                                   │ alimenta con datos limpios
                                   ▼
                        ┌─────────────────────┐
                        │  MÓDULO REPORTES ★   │
                        │ (dashboards, KPIs,    │
                        │  tendencias)          │
                        └─────────────────────┘
```

**Regla de oro:** un Presupuesto **no** mueve finanzas (es solo una intención). Un Pedido **sí** mueve finanzas, cuando cambia a estado "Confirmado" (anticipo) y "Entregado" (pago final).

### 2.1 Módulo Productos
- Catálogo de modelos de mochila (nombre, foto, categoría: mini/mediana/grande, colores disponibles).
- Costo de producción estimado (hilo, tiempo de mano de obra, insumos como cierres/forros).
- Precio de venta sugerido → margen calculado automáticamente.

### 2.2 Módulo Presupuestos
- Cotización rápida armada desde el catálogo (elige producto + personalización + cantidad).
- Estados: Borrador → Enviado → Aceptado / Rechazado / Vencido.
- Un presupuesto "Aceptado" se convierte en Pedido con un botón (sin recapturar datos).

### 2.3 Módulo Pedidos
- Ficha de pedido: cliente, producto(s), fecha compromiso, estado de producción.
- Estados sugeridos: `Confirmado → En producción → Terminado → Entregado → Cerrado` (+ `Cancelado`).
- Registro de anticipo y saldo pendiente.

### 2.4 Módulo Finanzas
- Ingresos (ligados a pedidos) y egresos (compra de insumos, gastos operativos, envíos).
- Categorías de gasto personalizables.
- Saldo/caja actual, cuentas por cobrar (pedidos con saldo pendiente).

### 2.5 Módulo Reportes (núcleo del producto)
- Ver sección 5 completa más abajo.

---

## 3. Flujos de usuario críticos (día a día)

### Flujo A — Crear un presupuesto (objetivo: <60 segundos)
1. Botón flotante "+" en Inicio → "Nuevo presupuesto".
2. Selecciona cliente (o crea uno rápido con solo nombre + WhatsApp).
3. Selecciona producto del catálogo (con foto) → cantidad → personalización opcional (texto libre).
4. La app calcula automáticamente precio total y margen (visible solo para ti, no en el PDF del cliente).
5. Botón "Compartir por WhatsApp" genera un PDF/imagen bonita con marca TALI.

### Flujo B — Registrar/avanzar un pedido
1. Desde un presupuesto aceptado → botón "Convertir en pedido" (un tap, sin recapturar).
2. O crear pedido directo si el cliente ya decidió sin presupuesto previo.
3. Actualizar estado con un selector tipo "chip" (Confirmado/En producción/Terminado/Entregado).
4. Al marcar "Confirmado", la app pregunta si hubo anticipo → lo registra en Finanzas automáticamente.

### Flujo C — Ver estado financiero (objetivo: 1 vistazo)
1. Tab "Finanzas" o tarjeta en Dashboard → saldo actual, por cobrar, gastos del mes.
2. Botón rápido "+ Gasto" para anotar una compra de insumos al momento.

---

## 4. Diseño visual — estética TALI (pastel-minimalista)

### 4.1 Paleta sugerida
- **Fondo base:** blanco cálido `#FDFBF8`
- **Primario (marca):** rosa empolvado `#E8B4BC`
- **Secundario:** verde salvia `#B9CFC0`
- **Acento (alertas/CTAs):** terracota suave `#D98B72`
- **Texto principal:** gris carbón cálido `#3A3532` (no negro puro, mantiene la calidez)
- **Texto secundario:** `#8C837E`
- **Éxito:** verde salvia oscuro `#7FA88F` · **Alerta:** ámbar `#E8C07D` · **Error:** terracota `#D98B72`

Tipografía: una sans-serif redondeada y legible para textos largos (ej. Poppins o Nunito para títulos, Inter para cuerpo/números — los números de finanzas deben leerse sin ambigüedad).

### 4.2 Pantalla de Inicio
- Saludo cálido ("Hola, Tali ✂️") + fecha.
- 3 tarjetas resumen en fila/scroll horizontal: **Saldo actual**, **Pedidos activos**, **Por cobrar**.
- Lista corta "Próximas entregas" (2-3 pedidos con fecha más cercana), con barra de color según urgencia.
- Botón flotante central "+" con menú rápido: Nuevo presupuesto / Nuevo pedido / Nuevo gasto.

### 4.3 Dashboard de estadísticas (pantalla protagonista)
- Selector de período arriba (Semana / Mes / Trimestre / Año / Personalizado) — pastillas pastel.
- **Gráfico de línea:** ingresos vs. gastos en el período.
- **Gráfico de dona:** productos más vendidos por modelo.
- **Barra de progreso:** margen de ganancia promedio del período.
- **Mini-tarjetas KPI:** ticket promedio, pedidos completados, tasa de conversión presupuesto→pedido.
- Todo con mucho espacio en blanco, máximo 2 colores de la paleta por gráfico para no saturar.

### 4.4 Formularios (presupuesto/pedido)
- Un solo scroll vertical, campos agrupados en tarjetas redondeadas (radio 16px), sin líneas duras.
- Inputs numéricos grandes y fáciles de tocar (pensado para uso con una mano, muchas veces mientras se teje).
- Confirmaciones con microanimación suave (check verde salvia), nunca modales agresivos.

### 4.5 Reportes exportables
- Vista de "Reporte del mes" lista para compartir: resumen en tarjetas + botón "Exportar PDF" con logo TALI.

---

## 5. Base de datos — estructura básica

```sql
-- PRODUCTOS
Producto (
  id INTEGER PK,
  nombre TEXT,
  categoria TEXT,           -- mini / mediana / grande / especial
  costo_produccion REAL,
  precio_sugerido REAL,
  foto_url TEXT,
  activo BOOLEAN
)

-- CLIENTES
Cliente (
  id INTEGER PK,
  nombre TEXT,
  telefono TEXT,
  notas TEXT,
  fecha_alta DATETIME
)

-- PRESUPUESTOS
Presupuesto (
  id INTEGER PK,
  cliente_id INTEGER FK,
  fecha DATETIME,
  estado TEXT,               -- Borrador/Enviado/Aceptado/Rechazado/Vencido
  total REAL,
  margen_estimado REAL,
  notas TEXT
)

PresupuestoItem (
  id INTEGER PK,
  presupuesto_id INTEGER FK,
  producto_id INTEGER FK,
  cantidad INTEGER,
  personalizacion TEXT,
  precio_unitario REAL
)

-- PEDIDOS
Pedido (
  id INTEGER PK,
  presupuesto_id INTEGER FK NULL,   -- si vino de un presupuesto
  cliente_id INTEGER FK,
  fecha_creacion DATETIME,
  fecha_compromiso DATETIME,
  estado TEXT,                -- Confirmado/EnProduccion/Terminado/Entregado/Cerrado/Cancelado
  total REAL,
  anticipo REAL,
  saldo_pendiente REAL
)

PedidoItem (
  id INTEGER PK,
  pedido_id INTEGER FK,
  producto_id INTEGER FK,
  cantidad INTEGER,
  precio_unitario REAL,
  costo_unitario REAL         -- copia histórica, no depende del catálogo actual
)

-- FINANZAS
MovimientoFinanciero (
  id INTEGER PK,
  tipo TEXT,                  -- Ingreso / Egreso
  categoria TEXT,              -- Venta, Anticipo, Insumos, Envío, Otro...
  monto REAL,
  fecha DATETIME,
  pedido_id INTEGER FK NULL,   -- si está ligado a un pedido
  descripcion TEXT
)

-- CONFIGURACIÓN / ESCALABILIDAD
Usuario (
  id INTEGER PK,
  nombre TEXT,
  rol TEXT,                    -- Dueña / Colaboradora / Solo lectura
  email TEXT
)
```

**Nota clave:** `PedidoItem.costo_unitario` guarda el costo histórico al momento de la venta, para que si luego cambias el costo del producto en el catálogo, tus reportes de márgenes pasados no se distorsionen.

---

## 6. Reportes y estadísticas (el corazón de TALI)

### 6.1 Financieros
- Ingresos vs. egresos por período (línea o barras comparativas).
- Margen de ganancia real (no solo estimado) por pedido y promedio del período.
- Flujo de caja proyectado (según fechas de compromiso y saldos pendientes).
- Cuentas por cobrar: lista de pedidos con saldo pendiente, ordenados por antigüedad.

### 6.2 Comerciales
- Productos más vendidos (unidades y facturación) — top 5.
- Tasa de conversión presupuesto → pedido (% aceptación) — mide qué tan efectivas son tus cotizaciones.
- Ticket promedio por pedido, y su evolución mensual.
- Clientes recurrentes (quién te compró más de una vez).

### 6.3 Operativos
- Pedidos por estado (embudo visual: cuántos en producción, cuántos por entregar).
- Tiempo promedio de producción (de "Confirmado" a "Entregado").
- Pedidos atrasados vs. fecha compromiso (alerta visual en rojo/ámbar).

### 6.4 Formato
- Todos los gráficos con la paleta pastel, máximo 2-3 colores por gráfico.
- Cada reporte con un botón "Exportar" (PDF/imagen) para compartir con tu contadora o simplemente archivar.

---

## 7. Plan de escalabilidad

| Etapa | Qué agregar | Impacto en arquitectura |
|---|---|---|
| **Hoy (MVP)** | Los 4 módulos + Reportes, base local SQLite, un solo usuario | Ninguno — es la base |
| **Colaboradoras** | Tabla `Usuario` con roles, sincronización a la nube (Supabase/Firebase) | Migrar de SQLite local a backend con auth; el modelo de datos ya lo soporta (tabla `Usuario` prevista desde ya) |
| **Más tipos de producto** | La tabla `Producto` ya tiene `categoria` genérica → solo se agregan filas, no se toca el esquema | Cero rediseño |
| **Pagos en línea** | Agregar tabla `Pago` ligada a `MovimientoFinanciero`, integración con Mercado Pago / Wompi | Módulo aislado, no rompe Finanzas actual |
| **Multi-negocio / franquicia** | Agregar `NegocioId` como campo transversal en todas las tablas | Cambio de esquema previsible si se decide desde ahora dejar el campo listo (aunque no se use aún) |

**Recomendación práctica:** desde el MVP, incluye ya en el esquema los campos `Usuario.rol` y dejá `NegocioId` reservado (aunque hoy solo tengas un negocio). Así el día que crezcas, no tocás la base de datos, solo activás funcionalidad.

---

## 8. Próximos pasos sugeridos

1. Validar esta estructura de módulos y ajustar nombres de estados según tu flujo real de producción.
2. Definir el catálogo inicial de productos (modelos, costos, precios) para poblar la base desde el día uno.
3. Prototipar las 4 pantallas clave (Inicio, Dashboard, Nuevo presupuesto, Reportes) antes de programar lógica.
4. Empezar por Productos + Presupuestos + Pedidos (flujo de venta), y dejar Finanzas/Reportes con datos de prueba mientras se valida el flujo comercial.

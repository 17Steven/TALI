# TALI 1.19 · Ventas directas, tarjetas y gastos recurrentes

Versión 1.19, código 21. Instalación como actualización de la línea Release reciente, sin desinstalar ni borrar datos. APK: `artifacts/TALI-1.19-finanzas.apk`. Firma, SHA-256 y evidencias en `artifacts/mobile-1.19-delivery.json`.

## Ventas directas

Finanzas → Registrar movimiento → Venta de producto. Seleccionar producto del catálogo, cantidad entera y precio unitario precargado, editable solo para esa venta. Permite agregar otros productos, cliente opcional, medio de pago opcional y fecha del cobro. La confirmación crea un solo ingreso con instantánea de nombres, cantidades y precios, sin pedido ni movimientos de stock. El importe debe corresponder al dinero recibido; esta modalidad no crea ventas a crédito ni cuentas por cobrar. Cancelar el movimiento erróneo deja de contabilizar el ingreso y conserva su historial.

## Tarjetas

Cuentas por pagar → Tarjetas de crédito. Solo el nombre es obligatorio. Banco, cupo, día de corte, día de pago y tasa mensual son opcionales. No se guardan números de tarjeta ni códigos de seguridad.

Registrar compra genera obligaciones por cuota, con capital e interés desglosados. Se usa amortización de cuota fija con tasa mensual sobre saldo; 0% distribuye únicamente capital. La última cuota ajusta centavos. El primer vencimiento se propone según corte/pago y es editable; una compra en el día de corte se propone para el siguiente ciclo. Si no hay días configurados, se propone un mes desde hoy. Revisar siempre las condiciones y fechas del extracto.

Los cargos adicionales se registran por separado, en una obligación, sin volver a sumar intereses ya incluidos en la proyección. El pago real se registra desde cada cuota en Cuentas por pagar; crea el egreso una sola vez. Los abonos cubren primero intereses/cargos de esa cuota y después capital. El cupo calculado es cupo configurado menos capital pendiente registrado en TALI; no representa consulta al banco ni incluye operaciones ajenas a la app. Sin cupo configurado no se muestra disponibilidad.

Las cuotas calculadas no permiten editar sus importes porque deben conservar el desglose. Para corregirlas, cancelar las obligaciones equivocadas y registrar la corrección; conservar los pagos reales. No hay conexión bancaria, intereses de mora ni recálculo contractual por pagos anticipados. Los cálculos son proyecciones.

## Gastos recurrentes

Cuentas por pagar → Gastos recurrentes. Nombre, primer vencimiento y frecuencia mensual (cada 1 a 12 meses), importe fijo opcional y categoría. Importe vacío significa variable. Genera los períodos desde la fecha inicial hasta un mes por adelantado. No registra ningún pago automáticamente. Los variables aparecen como «Completar importe» y deben editarse antes de pagar.

Al editar el importe o categoría se actualizan las obligaciones futuras sin historial de pagos; se conservan las actuales, vencidas y pagadas. Pausar detiene la generación, conservando lo ya emitido. Una fecha inicial o frecuencia con historial no se cambia: pausar y crear otra programación. Los períodos cancelados o eliminados no se regeneran.

La generación se ejecuta al guardar la programación y durante el ciclo automático de la app abierta con sesión de escritura válida, incluidos cambios pendientes sin conexión. Si la app estaba cerrada, se recuperan los períodos al abrirla. No es una tarea de servidor que corra con todos los dispositivos apagados. Las identidades deterministas por programación y mes evitan duplicados entre dispositivos.

## Datos y compatibilidad

La ampliación SQLite agrega `ExtraJson` a proveedores, cuentas y movimientos; Supabase agrega `extra_json` a sus tres tablas. Las relaciones de proveedores, cuentas y pagos siguen siendo las existentes; las tarjetas y programaciones son proveedores especializados y cada cuota/período es una cuenta por pagar. Los respaldos incluyen estos detalles y validan importes y relaciones. Los roles existentes se conservan.

`docs/db/finance-upgrade.sql` se aplicó primero en pruebas y después en producción. Permite total cero únicamente para períodos recurrentes explícitos y preserva metadatos en upserts de APK anteriores. No cambia RLS ni políticas. Las huellas antes/después verificaron conservación de los 2 proveedores, 1 cuenta y 26 movimientos existentes de producción, además de políticas y RLS: `artifacts/finance-production-preserved.json`.

Actualizar todos los dispositivos para ver correctamente los detalles nuevos. Los APK anteriores carecen de sus pantallas y pueden presentar un período de importe variable como pagado, aunque todavía requiera completar el importe. El rollback consiste en usar 1.18 conservando las columnas nuevas y sus registros; no eliminar columnas ni datos.

## Validación

23 comprobaciones nuevas con SQLite real, 251 regresiones existentes y 95 comprobaciones de acceso. En el entorno independiente de Supabase pasaron 15 pruebas con dos SQLite: detalle de ventas, cuotas, capital, importes variables, prevención de duplicados, abonos de vuelta y conservación ante upsert con formato anterior. Solo se crearon registros ficticios en pruebas. La revisión nativa y el empaquetado se documentan en el manifiesto de entrega. No se modificó el teléfono del usuario.

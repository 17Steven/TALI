# TALI 1.16: termómetro del negocio por período

Entrega local del 10 de diciembre de 2026. Versión 1.16, código 18. Conserva la seguridad y el administrador de producción configurados con la entrega 1.15.

APK vigente del rediseño: `artifacts/TALI-1.16-termometro.apk`. SHA-256: `702E04A341ADE841EFFC4FAD33550148AEB3FEDFE1DB3F014F9B326452972FFA`. Misma clave Release que 1.15, firma comprobada. Conserva versión 1.16/código 18 porque es una revisión del candidato local aún no distribuido. Los archivos `TALI-1.16-financial-reports.apk` y `TALI-1.16-financial-reports-final.apk` se conservan como candidatos anteriores; no incluyen la separación de pantallas solicitada. El APK aislado vigente para pruebas es `artifacts/TALI-TERMOMETRO-PRUEBAS.apk`.

## Reportes y Termómetro

Reportes conserva las tarjetas originales **Ingresos** y **Egresos**, con los totales del mes actual y el mes/año visible. Ambas tarjetas abren la vista independiente **Termómetro**, reiniciando sus filtros al mes actual. Esta vista también tiene una opción propia en la barra inferior, junto a Reportes. Consultar otro período no altera las tarjetas mensuales del inicio.

Termómetro usa los colores, tipografía, bordes redondeados e iconos de TALI: filtros compactos Día/Semana/Mes/Año/Historial, navegación con flechas, fecha de referencia e Ir al actual, balance destacado sobre azul y gráfico en una sección blanca separada. El detalle numérico se despliega a petición. Las semanas van de lunes a domingo, incluso al cruzar de mes o año. Los intervalos incluyen toda la fecha final, usando internamente un límite exclusivo del día siguiente.

Se muestran ingresos, egresos, balance del período, cantidad de movimientos y proporción de ingresos restante. Un balance negativo se conserva y se señala; no se convierte en cero. El porcentaje no se calcula si no hay ingresos.

El gráfico nativo compara ingresos y egresos sin dependencias externas: días en las vistas semanal y mensual, meses en la anual y años en el historial. La vista diaria muestra dos barras. Las series temporales se distinguen por color y por trazo continuo/discontinuo. El detalle por fecha proporciona los valores numéricos, incluidos intervalos sin movimientos; también hay una descripción accesible del gráfico.

Solo se suman movimientos Ingreso/Egreso activos, según su campo Fecha. Los anulados y eliminados quedan fuera. Las horas no se inventan: los datos del negocio se registran por fecha. La vista sin movimientos muestra un estado vacío y permite navegar a otro período.

**Balance del período** es ingresos menos egresos, no un saldo bancario ni un saldo inicial de caja. Por cobrar y Por pagar se muestran aparte como pendientes actuales, sin aplicarles un filtro de fecha que cambiaría el significado de las obligaciones. Los indicadores de pedidos, márgenes y próximas entregas conservan su alcance anterior.

Los selectores son consultas locales; no modifican registros, SQLite, roles, respaldos ni Supabase. Los filtros se mantienen mientras la app está abierta. Se permiten también a Operador y Consulta.

## Verificación

16 comprobaciones específicas cubren fechas límite, semana entre años, domingo, febrero bisiesto, períodos vacíos, conservación de decimales y balances negativos, exclusión de anulados/eliminados, suma de cada gráfico y ausencia de mutaciones. El conjunto comercial completo pasó 251 comprobaciones con SQLite real.

Evidencia inicial: `artifacts/financial-report-tests.log`, `financial-report-regression.log`, `financial-report-android-final-build.log`, `mobile-1.16-release-publish.log` y `mobile-1.16-delivery.json`. Para el rediseño vigente consultar `artifacts/thermometer-delivery.json`, `thermometer-release-publish.log` y `thermometer-release-signature.log`; el manifiesto anterior describe el candidato anterior.

En Android se recorrieron las cinco opciones del selector y se comprobaron sus intervalos; también se verificó un mes vacío, el retorno al actual y el detalle numérico expandido/contraído. Evidencia: `financial-report-native-periods.json`, `financial-report-native-detail.json`, `financial-report-month.png` y `financial-report-chart.png`. Los dos últimos muestran la primera revisión visual, antes del ajuste de los campos.

La revisión inicial se interrumpió por un fallo del sistema Android del emulador, conservado en `financial-report-emulator-restart.png`. Posteriormente se recuperó el emulador y se completó la revisión del diseño solicitado: tarjetas mensuales en Reportes y Termómetro independiente. Las capturas vigentes son `thermometer-dashboard.png`, `thermometer-detail.png` y `thermometer-chart.png`; se inspeccionaron la pantalla principal, los controles, la tarjeta de balance y el gráfico completo.

El recorrido `qa/verify-thermometer-navigation.py` comprobó los accesos desde Ingresos, Egresos y la barra inferior; las cinco selecciones temporales; un mes vacío; el retorno al período actual; expansión/contracción del detalle y conservación de las tarjetas mensuales al volver. Resultado: `artifacts/thermometer-navigation-result.json`. Se repitieron las 16 pruebas de cálculo sin errores (`thermometer-redesign-tests.log`) y la compilación Android de pruebas terminó sin advertencias ni errores (`thermometer-redesign-build.log`). Los 251 casos comerciales citados arriba corresponden a la validación previa del mismo modelo financiero, que este rediseño no modifica.

La prueba visual utiliza únicamente `com.tali.synctest` en el emulador y datos ficticios. No se cambia el esquema de producción ni se activa su sincronización. La instalación en el teléfono conserva las condiciones de respaldo y transición de firma descritas en [la entrega 1.15](mobile-release-1.15-security.md).

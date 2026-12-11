# Fase 5: piloto

Estado al 7 de diciembre de 2026: ensayo local de tienda; piloto real pendiente. El usuario indicó preparar y verificar localmente porque aún no dispone de Supabase de pruebas ni cuenta Wompi sandbox.

## Evidencia local

Se abrió la tienda local con ego-browser y se ejecutó catálogo → añadir Bolso Brisa y Mini bolso Aurora → carrito de dos piezas por $220.000 → checkout demo → confirmación explícita de que no hubo cobro ni pedido real → carrito vacío. Resultado guardado en `qa/phase5-local/results.json` y captura `desktop-confirmation.png`.

Se verificó un viewport de 390 × 844 sin desbordamiento horizontal. No es una prueba de Android MAUI ni un pago de Wompi. Scripts y capturas están en `qa/phase5-local/`.

Pruebas automáticas locales: 86 de acceso, 212 de negocio con SQLite real, 47 de tienda y 8 de Wompi con transportes simulados. La compilación Release Android y la publicación estática web se completaron. La incompatibilidad de firma del APK candidato sigue abierta.

## Orden para el piloto real

1. Recuperar la clave original y generar una actualización compatible. Respaldar y comprobar instalación sobre una versión anterior con datos sintéticos.
2. Preparar el negocio y cuentas de pruebas; ejecutar las migraciones y el guion SQL de staging. Validar RLS con usuarios provisionados y no provisionados.
3. Registrar el webhook sandbox. Ejecutar un pago aprobado, uno rechazado, uno pendiente, reintento del cliente y repetición del evento. Verificar un solo pedido y un solo ingreso para el aprobado.
4. Comprobar que Android recibe cliente, pedido, líneas, ingreso y solicitud convertida. Repetir con cortes de red y un segundo dispositivo.
5. Revisar disponibilidad, envío, fecha provisional de entrega y procedimiento de conciliación/devolución con el negocio.
6. Completar la experiencia de consulta al regresar del pago, los controles de abuso y las pruebas físicas pendientes de fase 1.
7. Solo después de aprobar sandbox, preparar producción con sus propias claves, repetir la comprobación de configuración y acordar un pedido piloto real. La web se mantiene sin publicar hasta una instrucción posterior del usuario.

El piloto se cierra únicamente cuando el negocio confirma el recorrido real y no quedan fallos críticos. Los resultados simulados no sustituyen esa confirmación.

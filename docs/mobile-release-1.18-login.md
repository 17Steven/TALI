# TALI 1.18: login aprobado

Versión 1.18, código 20. Implementa la propuesta visual aprobada por el usuario: fotografía de algodón y crochet azul/marfil, logo original de TALI, bienvenida, campos con etiquetas persistentes, botón principal azul, biometría y ayuda desplegable. La referencia aprobada se conserva en `artifacts/login-approved-concept.png`.

El encabezado usa `Tali.Mobile/Resources/Images/tali_login_yarn.png`, generado con la herramienta integrada de imágenes: fotografía de ovillos azul suave y marfil, tejido y aguja de madera, espacio libre superior izquierdo para superponer el logo original y borde inferior marfil. No contiene texto ni controles; el formulario y el logo son elementos nativos.

Se elimina la antigua tarjeta exterior y los adornos inferiores. La pantalla se puede desplazar cuando aparece el teclado o aumenta el tamaño del texto. El campo de correo lleva al de contraseña con Siguiente; la contraseña permite enviar con el teclado y mostrar/ocultar mediante un botón accesible de 48 dp. Los estados de carga, error y diagnóstico permanecen; los detalles técnicos están dentro de Ayuda. La biometría aparece cuando existe una sesión guardada, como antes.

Las operaciones de autenticación y almacenamiento seguro se conservan. La entrega incluye la sincronización automática y Realtime de 1.17. La validación de acceso pasó 95 comprobaciones en `artifacts/login-1.18-final-tests.log`. La evidencia Android y el hash del APK se registran en `artifacts/mobile-1.18-delivery.json`.

Verificación del 11 de diciembre de 2026: se actualizó `com.tali.synctest` en el emulador aislado sin borrar datos. Se revisó el diseño nativo (`artifacts/login-1.18-native.png`), la validación de contraseña vacía, el control mostrar/ocultar y la ayuda desplegable. El acceso con la cuenta ficticia, enviado desde el teclado, abrió Reportes. No se probó el sensor biométrico ni el acceso de producción en un teléfono físico en esta entrega.

APK SHA-256: `E9D6E58C12AA31F8E7A546308C1CE77912476D40935154B890A8C78FDFF62E7E`. Firma verificada, con el mismo certificado Release de 1.17. El paquete contiene la versión 1.18, código 20, y la nueva imagen del encabezado.

APK: `artifacts/TALI-1.18-login.apk`. Se instala como actualización de la línea Release reciente, conservando datos. No se desinstaló la app del teléfono ni se modificaron registros de producción.

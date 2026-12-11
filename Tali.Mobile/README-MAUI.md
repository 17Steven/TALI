# TALI Mobile · Android con .NET MAUI

Versión vigente: **1.19 (código 21)**, con ventas directas de productos del catálogo (sin stock), tarjetas con cuotas y gastos recurrentes. [Entrega y validaciones](../docs/mobile-release-1.19-finance.md). Las notas anteriores que siguen conservan su contexto histórico.

Desarrollo vigente: 1.18 (código 20), con el nuevo login aprobado, fotografía de crochet, logo original y formulario nativo accesible. Conserva la sincronización automática al validar la sesión, Supabase Realtime, tarjetas mensuales, Termómetro, roles y administración de usuarios. [Entrega y validaciones](../docs/mobile-release-1.18-login.md). Ya no se requiere activación manual de sincronización en las instalaciones nuevas ni en las anteriores pausadas. Las entregas anteriores de abajo son referencias históricas; no se sobrescribieron.

TALI es una aplicación Android nativa para controlar productos, clientes, cotizaciones, pedidos y finanzas. La entrega documentada es 1.11 (código 13): usa SQLite local, acceso con Supabase Auth y sincronización privada. El almacenamiento local no implica que el primer acceso funcione sin conexión.

Consulta el [estado del proyecto](../docs/project-status.md), la [nota de entrega](../docs/mobile-release-1.11.md) y la [configuración de Supabase](../docs/db/README.md).

## Abrir en Visual Studio

Solución recomendada:

```text
E:\Jhonny\TALI\TALI.slnx
```

Proyecto:

```text
E:\Jhonny\TALI\Tali.Mobile\Tali.Mobile.csproj
```

## Qué incluye

- .NET MAUI para Android, `net10.0-android`.
- Paleta azul agua marina.
- Barra inferior: Reportes, Pedidos, Cotizador, Finanzas e Insumos.
- Menú flotante para crear pedido, cotización, movimiento financiero o cliente.
- Base SQLite local `tali.db3` dentro del almacenamiento privado de la app.
- Inicio de sesión con cuenta de Supabase Auth, sesiones en SecureStorage y sincronización privada con Supabase. El uso y coste del servicio dependen de su configuración y plan.
- Migración automática desde el antiguo archivo `tali-data.json`.
- Respaldo JSON compartible desde Configuración.
- Recuperación de registros faltantes desde JSON en Configuración (cambio de desarrollo posterior al APK 1.11; pendiente de validación en teléfono).
- Inicio limpio sin datos de demostración, CRUD y métricas del negocio.

## APK listo para instalar

```text
E:\Jhonny\TALI\artifacts\TALI.apk
```

Este APK Release está pensado para instalación y pruebas directas. Está firmado con la clave de desarrollo estable de esta máquina, no para publicar todavía en Google Play.

### Instalar directamente en el celular

1. Copia el APK al teléfono por USB, Drive, correo o WhatsApp.
2. Ábrelo desde el administrador de archivos.
3. Si Android lo solicita, habilita **Instalar apps desconocidas** solo para la aplicación desde la que abriste el APK.
4. Pulsa **Instalar**.

Los datos permanecen en el teléfono aunque cierres o actualices la app con un APK firmado con la misma clave. **Desinstalar TALI borra la base local**, por eso conviene crear un respaldo desde Configuración.

### Instalar con ADB

```powershell
& "C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe" install --no-incremental -r "E:\Jhonny\TALI\artifacts\TALI.apk"
```

## Compilar y publicar

```powershell
cd E:\Jhonny\TALI
dotnet build .\Tali.Mobile\Tali.Mobile.csproj -f net10.0-android -c Debug
.\publish-android-release.ps1
```

El script de publicación genera un candidato en `artifacts/TALI-candidate.apk`, no sobrescribe destinos existentes y compara su certificado con `artifacts/TALI.apk`. Necesita un `JAVA_HOME` válido para verificar la firma. La entrega 1.11 sigue siendo el APK de referencia; el proyecto actual es 1.12 (14). Consulta [la preparación de entrega](../docs/phase-4-release-readiness.md): el candidato local tiene una firma distinta y no puede actualizar la instalación existente.

## Verificación histórica

Las comprobaciones siguientes corresponden a una entrega anterior; no acreditan la versión actual. La evidencia y las limitaciones vigentes están en [Estado del proyecto](../docs/project-status.md) y en la [nota de entrega 1.11](../docs/mobile-release-1.11.md).

- Build Debug: 0 errores y 0 advertencias.
- APK Release instalado directamente en Pixel 7, Android API 36.
- Instalación limpia verificada con productos, clientes, cotizaciones, pedidos y movimientos vacíos.
- Navegación inferior y menú flotante probados visualmente.
- SQLite verificado con nueve tablas y persistencia después de reiniciar la app.
- Informe visual: `E:\Jhonny\TALI\design-qa.md`.

## Licencias

La iconografía utiliza Font Awesome Free y su licencia está en:

```text
E:\Jhonny\TALI\Tali.Mobile\Resources\Fonts\FONT-AWESOME-LICENSE.txt
```

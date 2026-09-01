# TALI Mobile · Android con .NET MAUI

TALI es una aplicación Android nativa para controlar productos, clientes, cotizaciones, pedidos y finanzas sin depender de un servidor.

## Abrir en Visual Studio

Solución recomendada:

```text
E:\Jhonny\TALI\TALI.sln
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
- Cero API, servidor, cuenta o pago mensual.
- Migración automática desde el antiguo archivo `tali-data.json`.
- Respaldo JSON compartible desde Configuración.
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

El script de publicación genera y copia el APK instalable a `E:\Jhonny\TALI\artifacts`.

## Verificación realizada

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

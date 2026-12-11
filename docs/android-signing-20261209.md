# Nueva firma Android de TALI

La [validación previa a la migración](pre-migration-validation-20261209.md) registra las pruebas posteriores de datos y emulador. La migración del teléfono sigue pendiente: no basta con crear y verificar la clave.

Creada el 9 de diciembre de 2026 por instrucción del usuario. Inicia una nueva línea de firma; no recupera ni sustituye criptográficamente la clave anterior.

## Archivos privados locales

- Clave PKCS12: `.signing/tali-release.keystore`.
- Alias: `tali-release`.
- Credenciales generadas aleatoriamente: `.signing/credentials.json`.
- Certificado público exportado: `.signing/tali-release-certificate.pem`.

La carpeta está excluida de Git y su acceso se limita al usuario actual de Windows y SYSTEM. No se imprimieron contraseñas ni material privado en los registros. Guardar una copia de toda `.signing` en un almacenamiento privado externo al proyecto; perder la clave o sus credenciales impediría firmar futuras actualizaciones de esta nueva línea.

Algoritmo: RSA 3072, SHA256withRSA, validez de 10.000 días. Identidad: `CN=TALI Release, OU=Android, O=TALI, C=CO`.

Huella SHA-256 del certificado: `3726ab264a493ae30acb73a8cf038d2426e2d573c9c0f5bb441b19d7457a50e4`.

## APK firmado

Archivo: `artifacts/TALI-1.12-new-release-key.apk`, aplicación `com.tali.crochetstudio`, versión 1.12, código 14.

SHA-256 del archivo: `5AD212166928FE78EF71753763D411D800198092EAA32D9AF1647568E381C282`.

Se firmó el APK Release sin firma ya compilado y se verificó con `apksigner verify --verbose --print-certs`; versión e identificador comprobados con `aapt dump badging`. No se recompiló código ni se instaló en dispositivos. Registro: `artifacts/new-release-signature-verification.log`.

La entrega anterior `artifacts/TALI.apk` permanece intacta. Android rechazará actualizarla directamente con esta nueva firma. Antes de migrar una instalación con datos, hay que validar un procedimiento de respaldo y recuperación; no desinstalar el negocio como parte automática de este cambio. La recuperación selectiva nueva no está incluida en el APK 1.11 anterior y no sustituye esa validación de migración.

## Próximas publicaciones

El publicador admite `UseReleaseKey` para usar la nueva clave y `ReferenceArtifactName` para comprobar continuidad contra una entrega de esta misma línea:

```powershell
$env:JAVA_HOME = 'C:/Program Files/Android/openjdk/jdk-21.0.8'
.\publish-android-release.ps1 -UseReleaseKey -NoRestore -ArtifactName TALI-next-candidate.apk -ReferenceArtifactName TALI-1.12-new-release-key.apk
```

No reemplaza archivos de destino existentes. Para una transición deliberada de firma existe `AllowDifferentSigner`, que no elimina las restricciones de actualización de Android. Las contraseñas se pasan al firmador por variables de entorno temporales, no como argumentos visibles.

La política local impide ejecutar scripts PowerShell como archivo: la firma inicial se realizó invocando directamente las herramientas, sin cambiar esa política. El publicador fue comprobado mediante el parser de PowerShell; la rama de firma se ejercitó con las mismas herramientas y parámetros, no mediante una ejecución completa del script.

param(
    [ValidatePattern('^[a-zA-Z0-9._-]+\.apk$')]
    [string]$ArtifactName = "TALI-candidate.apk",
    [ValidatePattern('^[a-zA-Z0-9._-]+\.apk$')]
    [string]$ReferenceArtifactName = "TALI.apk",
    [switch]$NoRestore,
    [switch]$AllowDifferentSigner,
    [switch]$UseReleaseKey,
    [string]$ApkSignerPath = "C:\Program Files (x86)\Android\android-sdk\build-tools\36.0.0\apksigner.bat"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$project = Join-Path $PSScriptRoot "Tali.Mobile\Tali.Mobile.csproj"
$publishDirectory = Join-Path $PSScriptRoot "Tali.Mobile\bin\Release\net10.0-android\publish"
$sourceApk = Join-Path $publishDirectory "com.tali.crochetstudio-Signed.apk"
$artifactDirectory = Join-Path $PSScriptRoot "artifacts"
$artifactApk = Join-Path $artifactDirectory $ArtifactName
if (Test-Path -LiteralPath $artifactApk) {
    throw "El destino ya existe. Usa un nombre nuevo para conservar la entrega anterior."
}

Write-Host "Publicando TALI Android Release..." -ForegroundColor Cyan
$publishArguments = @("publish", $project, "-f", "net10.0-android", "-c", "Release", "-p:AndroidPackageFormats=apk", "-p:EmbedAssembliesIntoApk=true")
if ($NoRestore) { $publishArguments += "--no-restore" }
dotnet @publishArguments
if ($LASTEXITCODE -ne 0) {
    throw "La publicación Android falló."
}

if (-not (Test-Path -LiteralPath $sourceApk)) {
    throw "No se encontró el APK firmado en $sourceApk"
}

if ($UseReleaseKey) {
    $signingDirectory = Join-Path $PSScriptRoot '.signing'
    $signingConfig = Get-Content -LiteralPath (Join-Path $signingDirectory 'credentials.json') -Raw | ConvertFrom-Json
    $unsignedApk = Join-Path $publishDirectory 'com.tali.crochetstudio.apk'
    $sourceApk = Join-Path $publishDirectory 'com.tali.crochetstudio-ReleaseKey.apk'
    $oldSigningPassword = $env:TALI_RELEASE_SIGNING_PASSWORD
    try {
        $env:TALI_RELEASE_SIGNING_PASSWORD = $signingConfig.StorePassword
        & $ApkSignerPath sign --ks (Join-Path $signingDirectory 'tali-release.keystore') --ks-key-alias tali-release --ks-pass env:TALI_RELEASE_SIGNING_PASSWORD --key-pass env:TALI_RELEASE_SIGNING_PASSWORD --out $sourceApk $unsignedApk
        if ($LASTEXITCODE -ne 0) { throw 'No se pudo firmar el APK con la clave release.' }
        & $ApkSignerPath verify $sourceApk
        if ($LASTEXITCODE -ne 0) { throw 'La firma release generada no es válida.' }
    }
    finally {
        $env:TALI_RELEASE_SIGNING_PASSWORD = $oldSigningPassword
    }
}

$currentApk = Join-Path $artifactDirectory $ReferenceArtifactName
if (-not $AllowDifferentSigner -and -not (Test-Path -LiteralPath $currentApk)) {
    throw 'No existe el APK de referencia para comparar la firma. Revisa ReferenceArtifactName.'
}
if ((Test-Path -LiteralPath $currentApk) -and -not $AllowDifferentSigner) {
    if (-not (Test-Path -LiteralPath $ApkSignerPath)) { throw "Indica ApkSignerPath para verificar la firma antes de entregar." }
    $previousSignature = & $ApkSignerPath verify --print-certs $currentApk
    if ($LASTEXITCODE -ne 0) { throw "No se pudo verificar la firma anterior. Revisa JAVA_HOME." }
    $candidateSignature = & $ApkSignerPath verify --print-certs $sourceApk
    if ($LASTEXITCODE -ne 0) { throw "No se pudo verificar la firma candidata." }
    $previousFingerprint = ($previousSignature | Select-String 'certificate SHA-256 digest:').ToString().Split(':')[-1].Trim()
    $candidateFingerprint = ($candidateSignature | Select-String 'certificate SHA-256 digest:').ToString().Split(':')[-1].Trim()
    if ([string]::IsNullOrWhiteSpace($previousFingerprint) -or $previousFingerprint -ne $candidateFingerprint) {
        throw "Firma incompatible con TALI.apk: no permite una actualización directa. AllowDifferentSigner requiere una transición de firma autorizada y no elimina esa incompatibilidad."
    }
}

New-Item -ItemType Directory -Force -Path $artifactDirectory | Out-Null
Copy-Item -LiteralPath $sourceApk -Destination $artifactApk -Force
$hash = Get-FileHash -LiteralPath $artifactApk -Algorithm SHA256

Write-Host "APK listo:" -ForegroundColor Green
Write-Host $artifactApk
Write-Host "SHA256: $($hash.Hash)" -ForegroundColor DarkGray

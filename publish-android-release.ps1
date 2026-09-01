Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$project = Join-Path $PSScriptRoot "Tali.Mobile\Tali.Mobile.csproj"
$publishDirectory = Join-Path $PSScriptRoot "Tali.Mobile\bin\Release\net10.0-android\publish"
$sourceApk = Join-Path $publishDirectory "com.tali.crochetstudio-Signed.apk"
$artifactDirectory = Join-Path $PSScriptRoot "artifacts"
$artifactApk = Join-Path $artifactDirectory "TALI.apk"

Write-Host "Publicando TALI Android Release..." -ForegroundColor Cyan
dotnet publish $project -f net10.0-android -c Release -p:AndroidPackageFormats=apk -p:EmbedAssembliesIntoApk=true
if ($LASTEXITCODE -ne 0) {
    throw "La publicación Android falló."
}

if (-not (Test-Path -LiteralPath $sourceApk)) {
    throw "No se encontró el APK firmado en $sourceApk"
}

New-Item -ItemType Directory -Force -Path $artifactDirectory | Out-Null
Copy-Item -LiteralPath $sourceApk -Destination $artifactApk -Force
$hash = Get-FileHash -LiteralPath $artifactApk -Algorithm SHA256

Write-Host "APK listo:" -ForegroundColor Green
Write-Host $artifactApk
Write-Host "SHA256: $($hash.Hash)" -ForegroundColor DarkGray

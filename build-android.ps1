Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$project = Join-Path $PSScriptRoot "Tali.Mobile\Tali.Mobile.csproj"

Write-Host "Restaurando workloads/proyecto..." -ForegroundColor Cyan
dotnet workload restore $project

Write-Host "Compilando TALI Android Debug..." -ForegroundColor Cyan
dotnet build $project -f net10.0-android -c Debug

Write-Host "Build finalizado." -ForegroundColor Green

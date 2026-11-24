# Compila, prueba, valida QA y publica la aplicación.
$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
Set-Location $raiz

Write-Host '==> Compilando...'
dotnet build GestionPymes.slnx -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw 'La compilación falló.' }

Write-Host '==> Pruebas unitarias...'
dotnet test GestionPymes.slnx -c Release --no-build --nologo
if ($LASTEXITCODE -ne 0) { throw 'Las pruebas fallaron.' }

Write-Host '==> Smoke y QA E2E de UI...'
dotnet run --project tests/GestionPymes.UI.Smoke -c Release --no-build --nologo
if ($LASTEXITCODE -ne 0) { throw 'El QA de UI falló.' }

$publicacion = Join-Path $raiz 'publicacion\win-x64'
if (Test-Path $publicacion) { Remove-Item $publicacion -Recurse -Force }
Write-Host '==> Publicando...'
dotnet publish 'src\GestionPymes.UI\GestionPymes.UI.csproj' -c Release -r win-x64 --self-contained false -o $publicacion
if ($LASTEXITCODE -ne 0) { throw 'La publicación falló.' }

Write-Host ('Listo: ' + (Join-Path $publicacion 'GestionPymes.UI.exe')) -ForegroundColor Green

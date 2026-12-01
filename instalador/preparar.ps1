param(
    [string]$PgDist = $env:GESTIONPYMES_PG_DIST,
    [string]$Version = '0.4.0'
)

# Genera el instalador de Gestión PYME para Windows x64.
# Requiere: SDK .NET, Inno Setup 6 y una distribución portátil de PostgreSQL 16
# (carpeta que contenga bin, lib y share). Ejemplo:
#   $env:GESTIONPYMES_PG_DIST = 'C:\ruta\pgsql'
#   powershell -File instalador\preparar.ps1
$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
Set-Location $raiz

if ([string]::IsNullOrWhiteSpace($PgDist)) {
    throw 'Indique la carpeta de PostgreSQL portátil en -PgDist o GESTIONPYMES_PG_DIST.'
}
if (-not (Test-Path (Join-Path $PgDist 'bin\initdb.exe'))) {
    throw "La carpeta '$PgDist' no parece una distribución de PostgreSQL."
}

$build = Join-Path $PSScriptRoot '_build'
$app = Join-Path $build 'app'
$dist = Join-Path $PSScriptRoot 'dist'
$iscc = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'
if (-not (Test-Path $iscc)) { $iscc = Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe' }
if (-not (Test-Path $iscc)) { throw 'No se encontró Inno Setup 6 (ISCC.exe).' }

if (Test-Path $build) { Remove-Item $build -Recurse -Force }
New-Item -ItemType Directory -Path $app -Force | Out-Null
New-Item -ItemType Directory -Path $dist -Force | Out-Null

Write-Host '==> Publicando la UI (autocontenida)...'
dotnet publish 'src\GestionPymes.UI\GestionPymes.UI.csproj' -c Release -r win-x64 `
    --self-contained true -o $app --nologo
if ($LASTEXITCODE -ne 0) { throw 'Falló la publicación de la UI.' }

Write-Host '==> Publicando el lanzador (autocontenido)...'
dotnet publish 'src\GestionPymes.Launcher\GestionPymes.Launcher.csproj' -c Release -r win-x64 `
    --self-contained true -o $app --nologo
if ($LASTEXITCODE -ne 0) { throw 'Falló la publicación del lanzador.' }

Write-Host '==> Copiando PostgreSQL portátil...'
$pgDest = Join-Path $app 'pgsql'
New-Item -ItemType Directory -Path $pgDest -Force | Out-Null
foreach ($carpeta in @('bin', 'lib', 'share')) {
    Copy-Item -Path (Join-Path $PgDist $carpeta) -Destination $pgDest -Recurse -Force
}
foreach ($archivo in @('server_license.txt', 'COPYRIGHT')) {
    $origen = Join-Path $PgDist $archivo
    if (Test-Path $origen) { Copy-Item $origen $pgDest -Force }
}

Write-Host '==> Copiando documentación...'
$docsDest = Join-Path $app 'docs'
New-Item -ItemType Directory -Path $docsDest -Force | Out-Null
foreach ($doc in @('INSTALACION.md', 'INSTALADOR.md')) {
    $origen = Join-Path $raiz ('docs\' + $doc)
    if (Test-Path $origen) { Copy-Item $origen $docsDest -Force }
}

Get-ChildItem $app -Recurse -Filter '*.pdb' -File | Remove-Item -Force

Write-Host '==> Compilando el instalador con Inno Setup...'
& $iscc "/DAppVersion=$Version" (Join-Path $PSScriptRoot 'GestionPymes.iss')
if ($LASTEXITCODE -ne 0) { throw 'Falló la compilación del instalador.' }

$salida = Get-ChildItem $dist -Filter '*.exe' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
Write-Host ('Listo: ' + $salida.FullName) -ForegroundColor Green
Write-Host ('Tamaño: {0:N1} MB' -f ($salida.Length / 1MB))

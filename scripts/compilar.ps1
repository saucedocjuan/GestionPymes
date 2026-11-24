# Compila, prueba, valida QA y publica la aplicación.
$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
Set-Location $raiz

# P-19: publicar en temporal y cambiar por movimiento atómico. Si falla,
# el último artefacto bueno sigue en $Destino (o se restaura del respaldo).
function Publicar-Atomico {
    param(
        [string]$Proyecto,
        [string]$Destino,
        [bool]$Autocontenido
    )

    $temporal = Join-Path $raiz ('publicacion\_pub-' + [guid]::NewGuid().ToString('N'))
    $respaldo = $Destino + '.anterior'
    try {
        if (Test-Path $temporal) { Remove-Item $temporal -Recurse -Force }
        $argumentos = @($Proyecto, '-c', 'Release', '-r', 'win-x64',
            '--self-contained', $(if ($Autocontenido) { 'true' } else { 'false' }),
            '-o', $temporal)
        dotnet publish @argumentos
        if ($LASTEXITCODE -ne 0) { throw 'La publicación falló: ' + $Proyecto }

        if (Test-Path $respaldo) { Remove-Item $respaldo -Recurse -Force }
        if (Test-Path $Destino) { Move-Item $Destino $respaldo -Force }
        Move-Item $temporal $Destino -Force
        if (Test-Path $respaldo) { Remove-Item $respaldo -Recurse -Force }
    }
    catch {
        if (-not (Test-Path $Destino) -and (Test-Path $respaldo)) {
            Move-Item $respaldo $Destino -Force
        }
        if (Test-Path $temporal) { Remove-Item $temporal -Recurse -Force }
        throw
    }
}

Write-Host '==> Compilando...'
dotnet build GestionPymes.slnx -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw 'La compilación falló.' }

Write-Host '==> Pruebas unitarias...'
dotnet test GestionPymes.slnx -c Release --no-build --nologo
if ($LASTEXITCODE -ne 0) { throw 'Las pruebas fallaron.' }

Write-Host '==> Smoke y QA E2E de UI...'
dotnet run --project tests/GestionPymes.UI.Smoke -c Release --no-build --nologo
if ($LASTEXITCODE -ne 0) { throw 'El QA de UI falló.' }

Write-Host '==> Publicando UI...'
Publicar-Atomico 'src\GestionPymes.UI\GestionPymes.UI.csproj' (Join-Path $raiz 'publicacion\win-x64') $false
$publicacion = Join-Path $raiz 'publicacion\win-x64'
Write-Host ('Listo: ' + (Join-Path $publicacion 'GestionPymes.UI.exe')) -ForegroundColor Green

Write-Host '==> Publicando API (self-contained)...'
Publicar-Atomico 'src\GestionPymes.Api\GestionPymes.Api.csproj' (Join-Path $raiz 'publicacion\api-win-x64') $true
$api = Join-Path $raiz 'publicacion\api-win-x64'

# El smoke de API se ejecuta como paso propio en CI y, de forma manual, con:
#   powershell -File scripts\smoke-api.ps1
# No se llama desde aquí: en Windows PowerShell 5.1 el artículo anidado puede
# bloquearse en la primera petición HTTP cuando este script ya abrió procesos.
Write-Host ('Listo: ' + (Join-Path $api 'GestionPymes.Api.exe')) -ForegroundColor Green

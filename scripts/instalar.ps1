# Instalador portable de Gestión PYME.
# No requiere Inno Setup ni 7z: genera una carpeta con EXE, acceso directo y scripts.
param(
    [string]$Destino = "$env:LOCALAPPDATA\Programs\GestionPymes",
    [string]$Publicacion = (Join-Path $PSScriptRoot '..\publicacion\win-x64')
)

$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
Set-Location $raiz

if (-not (Test-Path (Join-Path $Publicacion 'GestionPymes.UI.exe'))) {
    Write-Host '==> Publicando...'
    dotnet publish 'src\GestionPymes.UI\GestionPymes.UI.csproj' -c Release -r win-x64 --self-contained false -o (Join-Path $raiz 'publicacion\win-x64')
    if ($LASTEXITCODE -ne 0) { throw 'La publicación falló.' }
    $Publicacion = Join-Path $raiz 'publicacion\win-x64'
}

Write-Host "==> Instalando en $Destino"
New-Item -ItemType Directory -Path $Destino -Force | Out-Null
Copy-Item -Path (Join-Path $Publicacion '*') -Destination $Destino -Recurse -Force
Copy-Item -Path (Join-Path $raiz 'docs\INSTALACION.md') -Destination (Join-Path $Destino 'INSTALACION.md') -Force

$ejecutable = Join-Path $Destino 'GestionPymes.UI.exe'
$acceso = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Gestión PYME.lnk'
$shell = New-Object -ComObject WScript.Shell
$atajo = $shell.CreateShortcut($acceso)
$atajo.TargetPath = $ejecutable
$atajo.WorkingDirectory = $Destino
$atajo.IconLocation = $ejecutable
$atajo.Description = 'Gestión PYME - facturación, stock y cuentas'
$atajo.Save()

Write-Host ('Listo. Ejecutable: ' + $ejecutable) -ForegroundColor Green
Write-Host ('Acceso directo: ' + $acceso) -ForegroundColor Green

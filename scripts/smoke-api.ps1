# Smoke de la API publicada: autenticación, respuesta sin BD y fail-fast.
# No necesita PostgreSQL: verifica el artefacto y el middleware. El check con
# BD real (pull/push 200) sigue siendo manual con GESTIONPYMES_DB.
param(
    [string] $ApiDir = (Join-Path (Split-Path -Parent $PSScriptRoot) 'publicacion\api-win-x64')
)

$ErrorActionPreference = 'Stop'
$exe = Join-Path $ApiDir 'GestionPymes.Api.exe'
if (-not (Test-Path $exe)) { throw "No se encontró $exe. Publique la API primero." }

$puerto = 5081
$url = "http://127.0.0.1:$puerto/api/sync/pull"

# HttpClient sin proxy: Invoke-WebRequest en Windows PowerShell 5.1 puede
# bloquearse detectando el proxy cuando se llama desde otro script.
Add-Type -AssemblyName System.Net.Http
$handler = [System.Net.Http.HttpClientHandler]::new()
$handler.UseProxy = $false
$http = [System.Net.Http.HttpClient]::new($handler)
$http.Timeout = [TimeSpan]::FromSeconds(5)

# La espera de arranque usa TCP, no HTTP: sondear con peticiones consumiría
# la cuota del limitador de tasa antes de las aserciones.
function ApiEscucha() {
    $cliente = $null
    try {
        $cliente = [System.Net.Sockets.TcpClient]::new()
        $iar = $cliente.BeginConnect('127.0.0.1', $puerto, $null, $null)
        if ($iar.AsyncWaitHandle.WaitOne(300)) { $cliente.EndConnect($iar); return $true }
        return $false
    } catch { return $false } finally { if ($null -ne $cliente) { $cliente.Dispose() } }
}

function Codigo([hashtable] $cabeceras = @{}) {
    $req = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::Get, $url)
    try {
        foreach ($clave in $cabeceras.Keys) {
            $req.Headers.TryAddWithoutValidation($clave, [string] $cabeceras[$clave]) | Out-Null
        }
        # ConfigureAwait(false): Windows PowerShell 5.1 tiene un SynchronizationContext
        # propio; esperar la tarea sin esto puede colgar en la primera petición
        # cuando el script se invoca desde otro powershell (P-19).
        $resp = $http.SendAsync($req).ConfigureAwait($false).GetAwaiter().GetResult()
        try { return [int] $resp.StatusCode } finally { $resp.Dispose() }
    } catch {
        return 0
    } finally {
        $req.Dispose()
    }
}

Remove-Item Env:GESTIONPYMES_DB -ErrorAction SilentlyContinue
$env:GESTIONPYMES_API_KEY = 'smoke-key-gestionpymes'
$env:ASPNETCORE_URLS = "http://127.0.0.1:$puerto"

$proceso = Start-Process -FilePath $exe -WorkingDirectory $ApiDir -PassThru `
    -RedirectStandardOutput (Join-Path $env:TEMP 'gp-api-smoke.out') `
    -RedirectStandardError (Join-Path $env:TEMP 'gp-api-smoke.err')
try {
    $listo = $false
    for ($i = 0; $i -lt 40; $i++) {
        Start-Sleep -Milliseconds 500
        if (ApiEscucha) { $listo = $true; break }
    }
    if (-not $listo) { throw 'La API no respondió en 20 segundos.' }
    Write-Host 'PASS  API arrancó y escucha'

    $sinClave = Codigo
    if ($sinClave -ne 401) { throw "Sin X-Api-Key se esperaba 401, se obtuvo $sinClave." }
    Write-Host "PASS  API sin X-Api-Key -> 401"

    $conClave = Codigo @{ 'X-Api-Key' = 'smoke-key-gestionpymes' }
    if ($conClave -ne 503) { throw "Sin GESTIONPYMES_DB se esperaba 503, se obtuvo $conClave." }
    Write-Host "PASS  API con clave y sin BD -> 503"

    # SEC-03: 30 peticiones por IP y ventana; las dos comprobaciones anteriores
    # ya consumieron 2, así que con 28 nuevas se agota la cuota y la siguiente
    # petición debe devolver 429.
    for ($i = 0; $i -lt 28; $i++) {
        $c = Codigo @{ 'X-Api-Key' = 'clave-invalida' }
        if ($c -ne 401) { throw "Intento $($i + 1): se esperaba 401, se obtuvo $c." }
    }
    $limitado = Codigo @{ 'X-Api-Key' = 'clave-invalida' }
    if ($limitado -ne 429) { throw "Tras 30 intentos se esperaba 429, se obtuvo $limitado." }
    Write-Host 'PASS  API limita intentos por IP -> 429'
} finally {
    if (-not $proceso.HasExited) { Stop-Process -Id $proceso.Id -Force }
    $proceso.WaitForExit(5000) | Out-Null
    $http.Dispose()
}

Write-Host '==> Verificando fail-fast con BD inválida...'
$env:GESTIONPYMES_DB = 'Host=127.0.0.1;Port=1;Database=inexistente;Username=invalido'
# WaitForExit(timeout) espera sólo a este proceso. Start-Process -Wait también
# espera a los hijos que heredan los handles redirigidos (p. ej. WER tras el
# crash) y puede colgarse en Windows aunque la API ya haya terminado.
# Sin redirección se puede leer ExitCode; con RedirectStandard* queda en $null
# en Windows PowerShell 5.1. Aquí el error se ve directamente en la consola.
$fallido = Start-Process -FilePath $exe -WorkingDirectory $ApiDir -PassThru
try {
    if (-not $fallido.WaitForExit(20000)) {
        Stop-Process -Id $fallido.Id -Force
        throw 'La API no terminó en 20 segundos con una BD inválida.'
    }
    $fallido.WaitForExit()
    $codigo = $fallido.ExitCode
    if ($null -eq $codigo) { throw 'No se pudo leer el código de salida de la API.' }
    if ($codigo -eq 0) { throw 'La API arrancó aunque fallaron las migraciones (fail-open).' }
    Write-Host "PASS  API con BD inválida -> falla al arrancar (código $codigo)"
} finally {
    if (-not $fallido.HasExited) { Stop-Process -Id $fallido.Id -Force }
}

Write-Host 'RESULTADO API: OK'

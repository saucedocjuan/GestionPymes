# Instalación y operación

## Requisitos

- Windows 10/11 x64.
- Para **compilar desde el repo**: SDK .NET 10.0.x (`global.json` fija 10.0.404)
  y Runtime .NET 8.0.x. Para **ejecutar la UI publicada**: Runtime .NET 8.0.x.
  La API se publica *self-contained* y no necesita runtime instalado.
- PostgreSQL 14 o superior accesible desde la PC.
- Herramientas de cliente (`pg_dump`, `pg_restore`) en el `PATH` o en
  `C:\Program Files\PostgreSQL\<versión>\bin`. Si están en otro lugar, defina
  la variable de entorno `GESTIONPYMES_PG_BIN` con esa carpeta.

## Instalar

```powershell
.\scripts\instalar.ps1
```

Copia la publicación a `%LOCALAPPDATA%\Programs\GestionPymes` y crea un acceso
directo en el escritorio.

Para una PC que no tenga .NET ni PostgreSQL, usar el instalador autocontenido:
ver [`INSTALADOR.md`](INSTALADOR.md).

## Configurar la base

1. Inicie sesión con `admin` / `Admin1234!`. El sistema exige cambiar la clave.
2. En *Configuración* → *Configurar base de datos...* ingrese la cadena:

   ```
   Host=localhost;Port=5432;Database=gestionpymes;Username=gestion;Password=***
   ```

   Se cifra con DPAPI para el usuario de Windows y se guarda fuera de la carpeta
   de la aplicación. También puede definirse `GESTIONPYMES_DB` como variable de
   entorno (tiene prioridad).
3. La aplicación aplica las migraciones versionadas (`001`–`006`). **No se
   reinicia sola**: cuando termine, cierre y abra la aplicación.

Si la conexión falla, la app **no** cae silenciosamente a datos locales: se
detiene para evitar divergencias entre equipos.

## Respaldos

*Configuración* → *Respaldos y restauración...* crea dumps binarios de
`pg_dump` en `%AppData%\GestionPymes\respaldos`. La restauración pide
confirmación explícita y reemplaza todos los datos. Cierre la aplicación antes
de restaurar desde otro equipo.

## Facturación electrónica (Argentina)

En *Configuración* se definen punto de venta, CUIT facturador y la ruta al
certificado `.pfx`. Por defecto el sistema queda en **modo simulado**: genera
un CAE con prefijo `SIM` y el QR con el formato de AFIP, pero **no es un
comprobante válido**. Para emitir comprobantes reales:

1. Obtener un certificado X.509 (CryptoKey) con WSFE habilitado para el CUIT.
2. Desactivar *Modo simulado* y activar *Facturación electrónica*.
3. Definir la variable de entorno `GESTIONPYMES_AFIP_PIN` con el PIN del
   certificado (no se guarda en la base ni en el config).
4. Reiniciar y emitir desde *Fact. electrónica*. Si falta el certificado o AFIP
   rechaza la solicitud, se muestra el error del organismo y no se inventa un CAE.

El módulo de *Contabilidad* valida el balance en Application y en PostgreSQL y
exporta los libros IVA Compras/Ventas a **CSV o XLSX** para el contador. No
reemplaza la presentación de DDJJ.

## Sucursales (API central)

La API `GestionPymes.Api` expone `/api/sync/pull` y `/api/sync/push` en el
puerto 5080. Requiere:

```powershell
$env:GESTIONPYMES_DB='Host=...;Database=gestionpymes;Username=...;Password=...'
$env:GESTIONPYMES_API_KEY='clave-larga-y-aleatoria'
.\scripts\compilar.ps1   # publica también publicacion\api-win-x64
& .\publicacion\api-win-x64\GestionPymes.Api.exe
```

Cada sucursal carga URL, clave y su código en *Sucursales*. La sincronización
es idempotente por **clave natural** (documento/código normalizado) y el Id
local no se impone en la central. **No es incremental**: el parámetro `desde`
no filtra y cada bajada trae el catálogo completo. **No resuelve conflictos** si
dos equipos editan la misma fila al mismo tiempo.

## Backup programado y actualizaciones

*Configuración* → *Backup programado...* permite activar copias automáticas
cada 1–720 horas, con verificación mediante `pg_restore --list` y retención.
El temporizador vive en la app: **sólo dispara mientras esté abierta** y con
permiso de respaldo. Para copias con la app cerrada programe `pg_dump` desde el
Programador de Windows.
El menú *Sistema* → *Buscar actualizaciones* consulta GitHub Releases y descarga
el artefacto a `%AppData%\GestionPymes\actualizaciones`; el reemplazo del EXE en
uso requiere reiniciar la aplicación.

## Verificación

```powershell
.\scripts\compilar.ps1
```

Compila, corre 42 pruebas unitarias, el smoke + QA E2E de UI y publica la UI y
la API (self-contained) con reemplazo atómico del artefacto. El smoke de API
corre como paso propio en CI y puede ejecutarse manualmente con
`powershell -File scripts\smoke-api.ps1`.

Para validar contra PostgreSQL real:

```powershell
$env:GESTIONPYMES_DB='Host=...;Database=gestionpymes;Username=...;Password=...'
$env:GESTIONPYMES_PG_BIN='C:\Program Files\PostgreSQL\16\bin'
dotnet run --project tests/GestionPymes.DB.Check -c Release
```

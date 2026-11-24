# Instalación y operación

## Requisitos

- Windows 10/11 x64.
- .NET 8 Runtime (la app es *framework-dependent*).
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

## Configurar la base

1. Inicie sesión con `admin` / `Admin1234!`. El sistema exige cambiar la clave.
2. En *Configuración* → *Configurar base de datos...* ingrese la cadena:

   ```
   Host=localhost;Port=5432;Database=gestionpymes;Username=gestion;Password=***
   ```

   Se cifra con DPAPI para el usuario de Windows y se guarda fuera de la carpeta
   de la aplicación. También puede definirse `GESTIONPYMES_DB` como variable de
   entorno (tiene prioridad).
3. La aplicación aplica las migraciones versionadas y reinicia.

Si la conexión falla, la app **no** cae silenciosamente a datos locales: se
detiene para evitar divergencias entre equipos.

## Respaldos

*Configuración* → *Respaldos y restauración...* crea dumps binarios de
`pg_dump` en `%AppData%\GestionPymes\respaldos`. La restauración pide
confirmación explícita y reemplaza todos los datos. Cierre la aplicación antes
de restaurar desde otro equipo.

## Verificación

```powershell
.\scripts\compilar.ps1
```

Compila, corre 18 pruebas unitarias, el smoke + QA E2E de UI y publica.

Para validar contra PostgreSQL real:

```powershell
$env:GESTIONPYMES_DB='Host=...;Database=gestionpymes;Username=...;Password=...'
$env:GESTIONPYMES_PG_BIN='C:\Program Files\PostgreSQL\16\bin'
dotnet run --project tests/GestionPymes.DB.Check -c Release
```

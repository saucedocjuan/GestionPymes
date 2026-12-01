# Instalador para otra PC

Genera un único `GestionPymes-Setup-<versión>.exe` que se puede copiar a otra
PC con Windows 10/11 x64. **No requiere** instalar .NET, PostgreSQL ni ninguna
otra dependencia: la aplicación va autocontenida y PostgreSQL 16 viaja como
servidor portátil dentro del instalador.

## Qué instala

- La aplicación de escritorio (`GestionPymes.UI.exe`) y su lanzador.
- PostgreSQL 16 portátil en `{app}\pgsql`.
- Un clúster local en `%LOCALAPPDATA%\GestionPymes\pgdata`, escuchando **sólo**
  en `127.0.0.1` y en un puerto libre a partir de `5433`.
- La base `gestionpymes` con las migraciones aplicadas en el primer arranque.
- La cadena de conexión cifrada con DPAPI en
  `%APPDATA%\GestionPymes\conexion.config`.
- Accesos directos en el escritorio y en el menú Inicio.

La instalación es **por usuario** (no pide administrador). El clúster queda en
el perfil del usuario que instala.

## Compilar el instalador

Requisitos en la máquina de compilación:

- SDK .NET 10.0.x (el que fija `global.json`).
- [Inno Setup 6](https://jrsoftware.org/isinfo.php) instalado.
- Una distribución portátil de PostgreSQL 16 (carpeta con `bin`, `lib` y
  `share`). Por ejemplo, el ZIP oficial de EnterpriseDB.

```powershell
$env:GESTIONPYMES_PG_DIST = 'C:\ruta\a\pgsql'
powershell -File instalador\preparar.ps1
```

El resultado queda en `instalador\dist\GestionPymes-Setup-<versión>.exe`.
El script publica la UI y el lanzador en modo autocontenido (`win-x64`), copia
sólo `bin`, `lib` y `share` de PostgreSQL y compila el `.iss` con Inno Setup.

## Instalar en la otra PC

1. Copiar el `.exe` y ejecutarlo (doble clic).
2. Aceptar el destino propuesto o elegir otro.
3. Al finalizar, tildar **Abrir Gestión PYME**.

El primer arranque aplica las migraciones y crea el usuario inicial
`admin` / `Admin1234!`, que obliga a cambiarlo. Si se reinstala sobre la misma
carpeta, se reutiliza el clúster y los datos existentes.

## Dónde quedan los datos

| Dato | Ubicación |
| --- | --- |
| Aplicación y binarios | `%LOCALAPPDATA%\Programs\GestionPymes` |
| Base de datos y logs | `%LOCALAPPDATA%\GestionPymes\pgdata` |
| Cadena cifrada | `%APPDATA%\GestionPymes\conexion.config` |
| Respaldos | `%APPDATA%\GestionPymes\respaldos` |

El desinstalador **no borra** `pgdata` para no perder información. Si se quiere
empezar de cero, desinstalar y eliminar esa carpeta manualmente.

## Uso y limitaciones

- El lanzador levanta PostgreSQL si no está corriendo y después abre la UI.
  El servidor queda activo mientras el usuario permanezca en Windows.
- Los respaldos usan el `pg_dump` incluido: el lanzador define
  `GESTIONPYMES_PG_BIN` para que *Configuración → Respaldos* lo encuentre.
- Es una instalación **local de un solo equipo**. Para varias PCs con datos
  compartidos hay que apuntar la aplicación a un PostgreSQL central y no usar
  el clúster incluido.
- El `.exe` no está firmado digitalmente. Windows puede mostrar el aviso de
  SmartScreen; se elige *Más información → Ejecutar de todas formas*.
- El puerto se elige al instalar entre `5433` y `5453`. Si otro programa lo
  ocupa, el instalador busca el siguiente libre.
- Para actualizar: ejecutar el instalador nuevo sobre la misma carpeta. El
  instalador detiene el servidor antes de reemplazar binarios y conserva los
  datos.
- La preparación y la detención de la base las hace el propio lanzador en C#
  (`GestionPymes.Launcher.exe --preparar` / `--detener`), sin scripts de
  PowerShell. Esto evita los bloqueos de antivirus que marcan
  `-ExecutionPolicy Bypass`.

## Verificación

La prueba de instalación, arranque, verificación de la base y desinstalación en
una carpeta aislada está registrada en
`docs/evidencia/instalador-verificacion.txt`.

## Versión portable (sin instalador)

Si Windows Defender bloquea el `.exe` del instalador, se puede usar el paquete
portable `GestionPymes-Portable-<versión>.zip`:

1. Descomprimir el ZIP en una carpeta con permiso de escritura, por ejemplo
   `C:\GestionPymes`.
2. Ejecutar `Iniciar GestionPymes.cmd` (o `GestionPymes.Launcher.exe`).

En la primera ejecución el lanzador prepara solo el clúster y la base, igual que
el instalador, y escribe `pgsql-local.json` junto a los binarios. Los datos
quedan en `%LOCALAPPDATA%\GestionPymes\pgdata` y la cadena cifrada en
`%APPDATA%\GestionPymes\conexion.config`, así que la carpeta descomprimida se
puede mover o reemplazar sin perder información.

Para actualizar, reemplazar el contenido de la carpeta por el ZIP nuevo. Para
detener la base: `GestionPymes.Launcher.exe --detener`.

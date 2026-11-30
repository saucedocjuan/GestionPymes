# Backup automático fuera de la interfaz

La aplicación **ya no ejecuta respaldos desde un `Timer` de WinForms**. Si el equipo está
apagado o el programa cerrado, el respaldo se sigue ejecutando. El job es
`GestionPymes.Programador` y se llama desde el Programador de Windows, `cron` u otro
orquestador.

## Requisitos

- PostgreSQL accesible y las herramientas oficiales `pg_dump` y `pg_restore` en el `PATH`
  (o junto a los binarios del job).
- Variable de entorno `GESTIONPYMES_DB` con la cadena de conexión. **No la escriba en
  un scriptversionado ni en este repositorio.**
- El job usa una cuenta interna de sistema (`ProgramadorDeBackups`) con permisos de
  creación de respaldos; no necesita ni almacena una contraseña de usuario.

## Ejecución

```powershell
# Publicar una vez
dotnet publish src/GestionPymes.Programador/GestionPymes.Programador.csproj -c Release -o C:\GestionPymes\Job

# Programar cada hora (ejemplo; ajuste según su política)
$env:GESTIONPYMES_DB = '...'   # en el entorno del usuario del servicio, nunca en el repo
C:\GestionPymes\Job\GestionPymes.Programador.exe
```

El job respeta la configuración guardada en *Sistema → Respaldos*:

- si `Activo` es falso, no hace nada;
- si no pasó `FrecuenciaHoras` desde `UltimoBackup`, termina con código 0 y mensaje
  "No corresponde ejecutar un respaldo en este momento";
- si corresponde, crea el `.dump`, lo verifica con `pg_restore --list`, aplica la
  retención y actualiza `UltimoBackup`/`UltimoResultado`;
- `--forzar` ejecuta aunque no haya vencido el plazo (útil para una prueba).

Códigos de salida: `0` correcto/omitido, `1` error, `2` falta `GESTIONPYMES_DB`.
Los errores no exponen la cadena de conexión.

## Verificación

En la barra de estado de la ventana principal se muestra el último respaldo y su
resultado; el menú *Sistema → Respaldar ahora* sigue permitiendo ejecutar uno manual.
`tests/GestionPymes.DB.Check` comprueba la configuración y la integridad de los dumps.

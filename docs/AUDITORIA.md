# Auditoría del sistema — Gestión PYME v3

**Fecha:** 2026-11-24
**Repositorio:** https://github.com/saucedocjuan/GestionPymes
**Commit auditado:** `8ba8dbc901279407c73deb30a4621b2b14329ce2` (`master`, sincronizado con `origin/master`)
**Método:** revisión estática del código, ejecución de pruebas, verificación contra PostgreSQL real,
verificación de la API y revisión del CI remoto. No se modificó código durante la auditoría.

---

## 1. Alcance

Se auditó la aplicación completa tal como está publicada: dominio, servicios de aplicación,
infraestructura (PostgreSQL, migraciones, seguridad, AFIP, backups), UI WinForms, API de
sincronización, pruebas, documentación y pipeline de CI.

**No entra en alcance:** certificación AFIP real (no hay certificado X.509 ni CUIT habilitado),
prueba de carga multiusuario sostenida, firma de código, ni análisis de una instalación en
producción del cliente.

---

## 2. Estado verificable

| Verificación | Comando | Resultado |
|---|---|---|
| Build de la solución | `dotnet build GestionPymes.slnx -c Release --nologo` | 0 errores, 0 advertencias |
| Pruebas unitarias | `dotnet test ... -c Release` | **27/27** |
| Smoke + QA E2E de UI | `dotnet run --project tests/GestionPymes.UI.Smoke -c Release` | `RESULTADO: OK`: 28 líneas PASS = **20 controles instanciados + 8 aserciones funcionales** (ver AUD-13) |
| Base de datos real | `tests/GestionPymes.DB.Check` contra PostgreSQL 55432 | **18/18**, `RESULTADO BD: OK` |
| API de sincronización | `GET/POST /api/sync/*` | 503 si falta `GESTIONPYMES_API_KEY`, 401 si la clave es inválida, 200 con clave válida |
| CI remoto | GitHub Actions run `45486957288` | **success** (8/8 pasos, rama `master`, SHA `8ba8dbc`) |
| Árbol de trabajo | `git status -sb` | limpio al iniciar (`master...origin/master` sin divergencia); se añade este informe |

El CI ejecutó correctamente: checkout, setup-dotnet, compilación, pruebas, smoke/E2E,
publicación y upload del artefacto.

---

## 3. Inventario del sistema

- **8 proyectos**: Domain, Application, Infrastructure, UI, Api, Tests, UI.Smoke, DB.Check.
- **86 archivos C#**, ~8.944 líneas; **2 migraciones SQL**, 335 líneas.
- UI: **19 entradas de menú de primer nivel**, 20 controles instanciados por el smoke y 22 clases
  de pantalla/control; incluidos los 6 controles v3 y el formulario de backup (ver AUD-15).
- **2 migraciones** embebidas y versionadas con checksum: `001_inicial.sql`, `002_v3.sql`.
- **2 endpoints** de sincronización: `GET /api/sync/pull`, `POST /api/sync/push`.
- Persistencia: PostgreSQL con `FOR UPDATE` y `pg_advisory_xact_lock`; modo JSON local sólo
  para arranque sin base configurada, con frenado explícito si PostgreSQL configurado falla.

---

## 4. Hallazgos

### 4.1 Seguridad (verificada por lectura de código)

| ID | Severidad | Evidencia | Impacto y recomendación |
|---|---|---|---|
| SEC-01 | **Alta** | `MigradorEsquema.cs:84-98`, invocado desde `UI/Program.cs:45` y `Api/Program.cs:32` | La re-siembra del administrador comprueba **sólo** que exista el usuario `admin`. Si se renombra o elimina, el próximo arranque vuelve a insertar `admin / Admin1234!` con rol Administrador. Recuperación de privilegios con credencial pública. **Corregir:** sembrar una sola vez con marcador persistente o comprobar que exista cualquier administrador activo; alertar si no queda ninguno. |
| SEC-02 | Media | `AuthService.cs:21-45` | No hay bloqueo, retroceso ni auditoría de intentos fallidos de login (sólo se audita el éxito en `:36-42`). PBKDF2 encarece cada intento pero no limita su número. **Corregir:** lockout/backoff por usuario, auditoría de fallos y política de clave más estricta. |
| SEC-03 | Media | `Api/Program.cs:59-65` | `X-Api-Key` se compara con `StringComparison.Ordinal`, no en tiempo constante, y no hay rate limiting. Canal lateral temporal teórico; explotabilidad baja en la práctica (no se midió timing). **Corregir:** comparar hashes con `CryptographicOperations.FixedTimeEquals` y añadir limitación de tasa. |
| SEC-04 | Media | `Api/Program.cs:70-168` | Una única clave da acceso a todas las sucursales. El parámetro `sucursal` se devuelve en la respuesta pero **no filtra** datos; `/push` permite upsert por `Id` arbitrario. **Corregir:** credenciales por sucursal, filtro server-side, ámbitos lectura/escritura y auditoría de escrituras. |
| SEC-05 | Media | `ClienteService.cs:12,23`, `ProductoService.cs:12,23`, `FacturaService.cs:14,25`, `UsuarioService.cs:15`, `FacturacionElectronicaService.cs:64`, `ReportesService.cs:26` | Métodos de lectura sin `Autorizar(Modulo, Accion.Leer)`, contra lo afirmado en `docs/ARQUITECTURA_V3.md:94`. Además `UsuarioService.Listar()` devuelve entidades completas con `PasswordHash` y `Salt`. La UI proyecta sólo campos seguros, pero cualquier otro consumidor interno obtiene el material de hash. **Corregir:** verificar `Leer` en todos los métodos públicos y devolver DTO sin secretos. |
| SEC-06 | Media | `CompraService.cs:27-30,65-67,80-97`; `FacturaService.cs:27-30,78-86` | Escrituras transversales (movimientos de cuenta y de stock) sin comprobar los módulos `Cuentas` / `Inventario`. Puede ser intención de negocio, pero no está documentada ni centralizada. **Corregir:** documentar la excepción o verificar ambos módulos antes de escribir. |
| SEC-07 | Media (defensa en profundidad) | `FormRespaldos.cs:15-26,80-85,109-124`; `ConfiguracionControl.cs:108-125` | Creación/restauración de dumps y configuración de BD invocan infraestructura directamente, sin `BackupService`, sin `Autorizar` y sin auditoría. **No explotable hoy**: el menú filtra esas opciones por permisos y son exclusivas de Administrador. **Corregir:** enrutar por servicios autorizados. |
| SEC-08 | Baja | `Api/Program.cs:177-180`, `RespaldadorPostgres.cs:92-94`, `BackupService.cs:85-91` | La API devuelve `ex.Message` crudo en 500 y los mensajes de `pg_dump`/`pg_restore` se persisten en `ultimo_resultado`. Puede filtrar esquema, host, usuario, BD y rutas. **No incluye contraseñas**: `PGPASSWORD` se pasa sólo como variable de entorno del proceso hijo. **Corregir:** error genérico con ID de correlación y sanear mensajes. |
| SEC-09 | Baja | `AuthService.cs:21-45` vs `FormLogin.cs:88-98` | El cambio obligatorio de clave se aplica en la UI, no en Application: `Iniciar` devuelve sesión válida aunque `DebeCambiarPassword == true`. Sin ruta de evasión en la app actual. **Corregir:** bloquear operaciones sensibles en Application mientras el flag esté activo. |
| SEC-10 | Baja | `AfipWsfeFacturador.cs:62-65` | Certificado cargado con `X509KeyStorageFlags.Exportable`. Endurecimiento: omitir el flag si `SignedXml` no lo requiere. Positivo: el PIN se lee de `GESTIONPYMES_AFIP_PIN` y no se persiste. |

**Controles que sí resultaron correctos:** PBKDF2-SHA256 de 600.000 iteraciones con sal aleatoria y
`FixedTimeEquals` (`PasswordHasher.cs:12-61`); migración de hashes legacy de 100.000; **sin
inyección SQL** (todos los valores van por parámetros y los identificadores interpolados son
constantes del constructor); DPAPI `CurrentUser` para la cadena de conexión; `PGPASSWORD` fuera de
la línea de comandos; sin CORS permisivo; sin logging de la clave de API.

### 4.2 Persistencia, migraciones y operaciones (verificada)

| ID | Severidad | Evidencia | Impacto y recomendación |
|---|---|---|---|
| P-01 | **Alta** | `FacturaService.cs:32-66`, `CompraService.cs:32-48`, `CuentaService.cs:128-174`, `ContabilidadService.cs:54-110`, `PostgresUnitOfWork.cs:490-495` | `BloquearNumeracion` toma `pg_advisory_xact_lock` dentro de la transacción de larga vida del UoW, pero varios `return Result.Fallo(...)` posteriores **no llaman `DescartarCambios()`**. El lock queda retenido hasta el próximo commit/rollback o cierre de la app, bloqueando a otros usuarios. En modo memoria el lock es no-op, por lo que ambos backends divergen. **Corregir:** mover el lock después de todas las validaciones o envolver el método en `try/finally` que descarte en cualquier salida fallida. |
| P-02 | **Alta** | `Api/Program.cs:30-39` | Si fallan las migraciones al arrancar, la API **sólo loguea el error y sigue sirviendo**, contra el fail-fast documentado de la UI (`UI/Program.cs:43-54`). `/api/sync` responderá 500 contra un esquema viejo o inexistente. **Corregir:** fail-fast o marcar `unhealthy` y devolver 503 hasta que las migraciones estén OK. |
| P-03 | **Alta/Media** | `Api/bin/.../runtimeconfig.json` (patch local), `.gitignore:2`, `ci.yml:32-38`, `project.assets.json` | El artefacto de API funciona sólo porque se parcheó `bin/`: `version=8.0.15` y `rollForward=Disable`. `bin/` está ignorado, no hay propiedad que lo reproduzca y el CI **no publica la API**. Un build limpio vuelve a pedir `8.0.17` (resuelto por el SDK 10.0.404) y una máquina con 8.0.15 lo rechaza: el host sólo rueda hacia adelante. `Disable` además impide parches de seguridad posteriores. **Corregir:** fijar `RuntimeFrameworkVersion=8.0.0` y `RollForward=LatestPatch` en `Directory.Build.props`, publicar self-contained, o instalar el runtime exacto; agregar publish + smoke de API en CI. |
| P-04 | Media | `RespaldadorPostgres.cs:84-93` | `StandardError.ReadToEnd()` se ejecuta antes que `StandardOutput.ReadToEnd()`. Si el hijo llena el buffer de stdout (típico en `pg_restore --list` con dump grande) mientras el padre espera stderr, hay **deadlock**. El timeout se aplica sólo a `WaitForExit`, no a los `ReadToEnd`. **Corregir:** leer ambos streams en paralelo con `ReadToEndAsync()` y luego `WaitForExit(timeout)`. |
| P-05 | Media | `RespaldadorPostgres.cs:104-121`, `ServiciosApp.cs:61-63`, `UI/Program.cs:64` | `EncontrarBinarios()` comprueba `Program Files` pero no la subcarpeta `PostgreSQL`: si falta, `Directory.GetDirectories` lanza `DirectoryNotFoundException`. El respaldador se construye al armar `ServiciosApp`, fuera del `try` de startup: la app con BD configurada puede morir antes del login. Tampoco busca en `PATH`, aunque `INSTALACION.md` dice que sirve. **Corregir:** `Directory.Exists` en cada nivel, buscar `PATH` y construir de forma lazy. |
| P-06 | Media | `BackupService.cs:63-100`, `RespaldadorPostgres.cs:42-46` | `Verificar()` sólo comprueba el exit code de `pg_restore --list`: valida el índice/TOC, **no el contenido de datos**; un dump truncado al final puede pasar. Si `Crear` falla, el archivo parcial no se borra y cuenta para retención. La retención borra por patrón `gestionpymes-*.dump` sin manifiesto: en una carpeta compartida puede borrar respaldos ajenos. **Corregir:** restaurar periódicamente a BD desechable, borrar temporales en `catch` e identificar los dumps propios. |
| P-07 | Media | `UnidadDeTrabajoMemoria.cs:120-122,176`, `UI/Program.cs:56-59` | Si `%APPDATA%\GestionPymes\datos.json` está corrupto, `JsonSerializer.Deserialize` lanza y el constructor no lo captura: el modo local queda inutilizable sin mensaje ni recuperación. **Corregir:** validar, conservar `.bak` y caer a snapshot nuevo con advertencia. |
| P-08 | Media | `ActualizadorService.cs:44-95` | `TaskCanceledException` (timeout de 30 s) y `JsonException` en `Descargar` no están en el filtro de `catch` (`:92`): *Buscar actualizaciones* puede terminar en excepción no manejada. **Corregir:** ampliar el filtro y devolver `Result.Fallo`. |
| P-09 | Media | `Directory.Build.props:3-5`, `README.md:1` | `Version/AssemblyVersion/FileVersion` es `0.1.0.0`, pero el README dice v0.3.0. El actualizador ofrecerá actualizar siempre que aparezca un release `v3.x`. **Corregir:** alinear la versión del ensamblado con el release publicado. |
| P-10 | Media | `MigradorEsquema.cs:28`, sin `.gitattributes` | El checksum es SHA256 de los bytes UTF-8 del `.sql`. Sin `.gitattributes`, un checkout con CRLF en lugar de LF cambia el hash y la app lanza “La migración cambió después de aplicarse” aunque el SQL sea idéntico. **Corregir:** forzar `*.sql text eol=lf` o normalizar saltos de línea antes de hashear. |
| P-11 | Media | `PostgresUnitOfWork.cs:497-518`, `Api/Program.cs:159-167` | `DescartarCambios()` no es idempotente: si `GuardarCambios()` falla en el commit, el `catch` de la API vuelve a hacer `Rollback()` sobre una transacción ya completada/rota, lo que puede lanzar `InvalidOperationException` y enmascarar el error original. `Dispose` sólo captura `NpgsqlException`. **Corregir:** controlar el estado de la transacción y capturar excepciones generales con logging. |
| P-12 | Baja/Media | `001_inicial.sql:10-174` | El SQL crudo no es idempotente (`CREATE TABLE` sin `IF NOT EXISTS`); si existe un esquema previo sin fila en `schema_migrations`, falla. Mitigado porque siempre se aplica vía `MigradorEsquema`. **Corregir:** `IF NOT EXISTS` o precheck explícito. |
| P-13 | Baja/Media | `002_v3.sql:13-15,190-196` | `movimientos_stock.deposito_id INTEGER NOT NULL DEFAULT 1` no tiene FK a `depositos(id)`; `lote_id` tampoco. El `DEFAULT 1` asume que el seed `PRINCIPAL` quedó con `id=1`, pero el seed busca por código. **Corregir:** agregar FKs y resolver el depósito por código. |
| P-14 | Baja | `001_inicial.sql:20,30,45,146` | Unicidad sobre valores sin recortar (`documento`, `upper(codigo)`, `lower(nombre_usuario)`); los CHECKs usan `btrim` pero los índices no, así que `"ABC"` y `" ABC "` se consideran distintos. **Corregir:** `upper(btrim(...))` / `lower(btrim(...))` en los índices. |
| P-15 | Baja | `001_inicial.sql:4-8` vs `MigradorEsquema.cs:19-22` | `schema_migrations` se crea sin calificar en SQL y como `public.` en C#. Con un `search_path` no estándar pueden coexistir dos tablas de control. **Corregir:** calificar siempre `public.`. |
| P-16 | Baja | `MigradorEsquema.cs:67-98` | El seed de admin corre fuera de transacción en todo arranque; dos instancias simultáneas pueden entrar en el `SELECT 1` y una abortar por índice único. **Corregir:** `INSERT ... ON CONFLICT DO NOTHING` dentro de transacción. |
| P-17 | Baja | `tests/GestionPymes.DB.Check/Program.cs:64-79` | El test corrompe un checksum a propósito y lo restaura **fuera de `finally`**: si falla en medio, deja la BD de prueba con checksum inválido. **Corregir:** `finally` o savepoint. |
| P-18 | Baja | `tests/GestionPymes.DB.Check/Program.cs:93-112` | El check inserta cliente/producto/factura con GUID y no los limpia; contamina ejecuciones repetidas. |
| P-19 | Baja | `scripts/compilar.ps1:18-22` | Borra `publicacion/win-x64` **antes** de publicar: si la publicación falla, se pierde el último artefacto bueno. **Corregir:** publicar en temporal y swap atómico. |
| P-20 | Baja | `README.md:54`, `docs/INSTALACION.md:91`, `Directory.Build.props:3` | Documentación inconsistente: 27 vs 18 tests unitarios y v0.3.0 vs assembly 0.1.0. **Corregir:** unificar. |

**Decisiones de diseño que aumentan el riesgo operativo** (no son errores de implementación):

- No hay importación de `datos.json` a PostgreSQL: al configurar la BD se arranca con esquema nuevo y sólo seeds (`L-07`). Debe advertirse al usuario.
- El backend memoria es monoprocés: `BloquearNumeracion` y `DescartarCambios` son no-op y `GuardarCambios` reescribe el archivo sin lock entre procesos (`L-04`).
- `GestionPymes.DB.Check` no lo ejecuta `dotnet test` (es `Exe`, no `IsTestProject`) ni el CI (`L-05`).

**Cobertura real de `DB.Check`:** cubre migraciones, checksum, 14 tablas, columnas v3, seeds,
alta de cliente/producto, stock, factura con IVA, descuento de stock, rollback, auditoría,
numeración y `pg_dump`/`pg_restore`. **No cubre** el contenido de las 12 tablas v3 restantes,
FKs/checks/índices, desbordamiento de `NUMERIC(14,2)`, paridad memoria vs PostgreSQL,
concurrencia real, `RespaldadorPostgres.Verificar`, `BackupService`, `ActualizadorService` ni los
endpoints de la API.

### 4.3 Arquitectura y reglas de negocio (verificada)

| ID | Severidad | Evidencia | Impacto y recomendación |
|---|---|---|---|
| ARQ-01 | **Alta** | `ContabilidadService.cs:50-56`, `PostgresUnitOfWork.cs:490-495`, `002_v3.sql:62-70` | El conjunto `existentes` se lee **antes** de `BloquearNumeracion("asientos")`. Dos transacciones pueden leer el mismo estado vacío; la segunda conserva su snapshot inicial y vuelve a insertar el mismo `(origen, origen_id)`. La tabla tiene `numero UNIQUE` pero **no hay índice único sobre `(origen, origen_id)`**, así que no se detecta. Resultado: asientos duplicados y doble imputación contable. El test sólo cubre llamadas secuenciales. **Corregir:** leer dentro de la sección bloqueada, añadir `CREATE UNIQUE INDEX ux_asientos_origen ON asientos (origen, origen_id)` y prueba concurrente. |
| ARQ-02 | Media-Alta | `docs/ARQUITECTURA_V3.md:153`, `SincronizacionService.cs:130`, `Api/Program.cs:75-82,182-208` | `Bajar()` construye la URL **sólo con `sucursal=` y nunca envía `desde`**, aunque el contrato lo define. El servidor lo parsea, pero `FiltrarPorFecha<T>` busca `Fecha`/`Creado`/`UltimaSincronizacion`; como `Cliente`, `Proveedor` y `Producto` no las tienen, devuelve todo. `sucursal` tampoco filtra (sólo se ecoa en `:107`). Cada bajada descarga y hace upsert de **todos** los registros de **todas** las sucursales. La limitación documentada de conflictos no cubre esta ausencia de filtro. **Corregir:** añadir fecha de modificación o tabla de cambios, enviar el último timestamp, filtrar en servidor y ámbito por sucursal. |
| ARQ-03 | Media | `ARQUITECTURA_V3.md:94`; múltiples servicios | Métodos de lectura sin `Autorizar(Modulo, Accion.Leer)` en `FacturacionElectronicaService`, `ReportesService`, `InventarioService`, `CuentaService`, `BackupService`, `ActualizadorService`, CRUDs y `UsuarioService`. Duplica SEC-05; `ReportesService.ExigirAcceso()` existe pero `DashboardControl` llama directo a `ResumenPeriodo()`. El test `CapacidadesV3Tests.cs:74-84` no prueba realmente la denegación porque la lista estaba vacía. **Corregir:** verificar `Leer` en todos los métodos públicos y reescribir el test con datos y cambio de rol. |
| ARQ-04 | Media | `ARQUITECTURA_V3.md:136,141`; `BackupService.cs:50,54`; `ActualizadorService.cs:36` | Firmas que no coinciden con el contrato: `Ejecutar(string cadenaConexion)` vs `Ejecutar()`/`Ejecutar(IRespaldador)`; `Task<string?> Descargar(repositorio, destino)` vs `Task<Result> Descargar(repositorio, directorio)`. Un consumidor programado contra el contrato no compila. Además la restauración en `FormRespaldos` queda fuera de `BackupService`. **Corregir:** añadir las sobrecargas contratadas y enrutar la UI por ellas. |
| ARQ-05 | Media | `TesoreriaService.cs:34-61`, `ContabilidadService.cs:98-105` | `RegistrarArqueo` calcula la diferencia y guarda el `ArqueoCaja`, pero **no crea un `MovimientoCaja` de tipo `Arqueo` ni ajusta `Caja.Saldo`**. Después de detectar un faltante/sobrante, el saldo del sistema sigue mal. La rama contable `TipoMovimientoCaja.Arqueo` es inalcanzable desde la app. El test sólo verifica la diferencia almacenada. **Corregir:** registrar el movimiento de ajuste en la misma transacción y ampliar el test a saldo y asientos. |
| ARQ-06 | Baja | `Contabilidad.cs:13`, `ContabilidadService.cs:168-193`, `002_v3.sql:62-79` | `Asiento.Balanceado` existe como propiedad de dominio pero **nunca se valida antes de persistir** y el esquema SQL no tiene CHECK que exija `SUM(débito)=SUM(crédito)`. No se observó desbalance en las rutas actuales (los importes ya se redondean a 2 decimales en origen), pero la regla queda como convención. **Corregir:** validar en `CrearAsiento` y añadir restricción en BD con su prueba. |
| ARQ-07 | Baja | `FacturacionElectronicaService.cs:61,102-105`, `Cliente.cs` | `CuitCliente` se deriva de `cliente.Documento` (que puede ser DNI u otro documento, no CUIT) y `EmitirNota` pasa `totalIva: 0m` fijo sin derivarlo de la factura origen. En modo simulado no se manifiesta; con WSFE real puede causar rechazo o declaración incorrecta. **Corregir:** validar/normalizar CUIT y derivar el IVA de la operación original. |

**Separación de capas verificada:** `GestionPymes.Application.csproj` sólo referencia a Domain; no hay
`using` de WinForms ni Npgsql en Application (sólo BCL: `System.Globalization`, `System.Text.Json`,
`System.IO.Compression`). Infrastructure referencia Domain + Application; UI y API referencian las
tres. `ServicioBase`, `Result` y la matriz de permisos están acordes al contrato.

**Falsos positivos descartados:** la emisión electrónica duplicada está impedida por
`ObtenerBloqueado` en `FacturacionElectronicaService.cs:31,56` (el segundo llamado ve
`Electronico != NoRequerido`); la sobre-imputación concurrente está serializada por el lock advisory
en `CuentaService.cs:128`; el desbalance por redondeo no ocurre porque `Total`/`TotalIva` ya están a
2 decimales en el origen.

**Limitaciones adicionales detectadas:** `Transferir` no modifica `Producto.Stock`, sólo genera
movimientos por depósito (`InventarioService.cs:46-49`); FEFO y descuento automático de lotes al
facturar no están implementados.

### 4.4 UI, API, reportes y documentación (verificada)

| ID | Severidad | Evidencia | Impacto y recomendación |
|---|---|---|---|
| AUD-01 | **Alta** (duplica ARQ-02) | `README.md:33`, `INSTALACION.md:73-75`, `Api/Program.cs:182-186`, `SincronizacionService.cs:130` | El propio helper de la API admite que `desde` **no filtra** esas entidades. La documentación afirma “sincronización por fecha”, pero no existe watermark. **Corregir:** implementar fecha de modificación o corregir la documentación a “sincronización completa + idempotencia por Id”. |
| AUD-02 | **Alta** | `Api/Program.cs:236-248,260-271,282-298`, `RepositorioSql.cs:61-68`, `001_inicial.sql:11` | La “idempotencia por Id” se rompe en inserciones: el DTO trae `Id`, pero `RepositorioSql.Agregar()` inserta sólo las columnas configuradas (sin `id`) y luego **sobrescribe `entidad.Id` con el `RETURNING id`**. El guard `if (dto.Id > 0 && !vistos.Add(dto.Id))` no deduplica `Id = 0`. Un Id local nuevo se remapea a otro en la central; sucursales con Ids iguales pueden pisarse; un lote con duplicados puede fallar por índice único. **Corregir:** clave de sync global (`sucursal + Id` o clave natural), mapa local↔central, deduplicar `Id <= 0` y test de integración con reintentos. |
| AUD-03 | Media | `Api/Program.cs:70,84-86,104-111` | `sucursal` se acepta pero sólo se ecoa en la respuesta; ninguna consulta lo usa. `tipo` admite sólo `clientes|proveedores|productos`, más restrictivo que el contrato. Falsa sensación de aislamiento. **Corregir:** campo de origen y filtro real, o documentar que el catálogo es global. |
| AUD-04 | Media (duplica SEC-08) | `Api/Program.cs:134-137,177-180` | `JSON inválido: " + ex.Message` y `detail: ex.Message` en 500. **Corregir:** log en servidor y mensaje genérico. |
| AUD-05 | **Alta** | `FacturaService.cs:60-65`, `ReportesService.cs:86`, `ContabilidadService.cs:136` | El descuento **se resta dos veces**: `FacturaService` ya calcula `item.Subtotal = Cantidad*Precio - Descuento` y `factura.Subtotal = Sum(item.Subtotal)`, pero los KPIs usan `Sum(f.Subtotal - f.Descuento)` y el libro IVA ventas usa `f.Subtotal - f.Descuento`. “Ventas netas”, “Margen”, “Ticket” y el neto del libro IVA quedan subestimados. El test de KPIs sólo verifica `> 0` y crea una factura sin descuento. **Corregir:** usar `f.Subtotal` (ya neto) y añadir test con descuento y montos exactos. |
| AUD-06 | Media | `ReportesService.cs:101,187-212`, `ReportesAvanzadosControl.cs:99` | El KPI de morosidad ignora `desde/hasta` y llama a `MorosidadActual()` con `Reloj.Hoy`. Además `VenceDespues()` excluye **todo** el saldo de una entidad si cualquiera de sus movimientos vence en el futuro, ocultando deuda vencida. **Corregir:** calcular `as of hasta` y evaluar por comprobante/aplicación. |
| AUD-07 | Media | `ReportesAvanzadosControl.cs:35-41,121-150`, `ReportesService.cs:138-185` | Los reportes guardados son **sólo escritura**: la UI no tiene abrir/aplicar/exportar y `FiltrosJson` guarda sólo `desde` y `hasta`, sin el tipo de consulta. No se puede recuperar un reporte ni saber si era KPIs o ventas por producto. **Corregir:** guardar `tipoReporte` y agregar abrir/eliminar/exportar, o documentar que es sólo un registro de filtros. |
| AUD-08 | Media | `ARQUITECTURA_V3.md:167`, `ContabilidadControl.cs:87-89`, `INSTALACION.md:59-60` | El contrato afirma exportación XLSX de libros IVA, pero `ContabilidadControl` sólo exporta CSV. `INSTALACION.md` sí dice CSV. **Corregir:** ajustar el contrato o reutilizar `XlsxSimple`. |
| AUD-09 | Media | `InventarioControl.cs:23-28,58-83`, `TesoreriaControl.cs:30-38,95-115`, `CuentasControl.cs:25-30,67-94`, `FacturasControl.cs:134-136` | Capacidades v3 implementadas en servicios y tests pero **no accesibles desde la UI**: `Transferir`, `IngresarLote`, `Lotes`, `StockPorDeposito`, `Arqueos`, lectura de bancos/tarjetas, `Vencimientos`, `Morosidad`, `RegistrarCobro/Pago` y `Electronica.Listar()`. “Marcar pagada” sigue usando el movimiento legacy sin `AplicacionCuenta`/`MedioPago`. **Corregir:** conectar los servicios a los controles o marcarlos como “sin UI” en la documentación. |
| AUD-10 | Media (solapa SEC-05/ARQ-03) | `ServicioBase.cs:22`, `ConfiguracionService.cs:12-19`, `FormPrincipal.cs:128`, `ContabilidadControl.cs:102` | Además de las lecturas sin `Autorizar`, `ConfiguracionService.Obtener()` **escribe** (`Agregar` + `GuardarCambios`) si no hay configuración, sin permiso de edición; se llama desde el constructor de `FormPrincipal`. Varios controles leen `_app.UoW` directamente. **Corregir:** `Obtener()` puro, seed en migración u operación autorizada, y eliminar acceso directo a repositorios desde la UI. |
| AUD-11 | Media | `FormPrincipal.cs:18,134-142`, `BackupService.cs:42-57` | El backup programado es un `Windows.Forms.Timer` de 60 s dentro de `FormPrincipal`: **sólo corre con la app abierta**. Un backup diario no se ejecuta si la app está cerrada en ese horario. Para roles sin permiso, el timer intenta cada minuto y ensucia la barra de estado. **Corregir:** documento explícito o servicio/tarea externa; chequear permiso antes de arrancar el timer. |
| AUD-12 | Media (duplica P-09) | `README.md:1`, `Directory.Build.props:3-5`, `ActualizadorService.cs:16` | README v0.3.0 vs ensamblado 0.1.0.0: cualquier release `>0.1.0` parecerá nuevo y se descargará repetidamente. **Corregir:** alinear versiones. |
| AUD-13 | Media | `README.md:55`, `UI.Smoke/Program.cs:36-70,95-160` | “28/28 con interacción real” son **20 llamadas a `Probar()` que sólo construyen controles** (`CreateControl`) y **8 `Verificar()` funcionales**. El smoke usa JSON temporal, no PostgreSQL, y no prueba API, permisos por rol ni temporizadores. **Corregir:** reportar “20 controles instanciados + 8 aserciones” y añadir tests de API/sync. |
| AUD-14 | Media (solapa P-20) | `global.json:1-5`, `INSTALACION.md:3-6,85-91`, `ci.yml:15-21` | `global.json` exige SDK `10.0.404` para `.slnx`, pero `INSTALACION.md` sólo lista .NET 8 Runtime. Además dice “18 pruebas unitarias” cuando hay **27**. **Corregir:** documentar “SDK 10.0.x + Runtime 8.0.x” para compilar y “Runtime 8.0.x” para ejecutar; actualizar 18→27. |
| AUD-15 | Baja | `INSTALACION.md:33`, `README.md:12,58` | Imprecisiones: la app **no reinicia** tras migraciones (pide reinicio manual); la API responde **503** si falta `GESTIONPYMES_API_KEY` y 401 sólo si está configurada pero la cabecera falta; “19 pantallas/controles” coincide con entradas de menú, no con clases UI. **Corregir:** ajustar el lenguaje. |
| AUD-16 | Baja | `SucursalesControl.cs:84-105`, `SincronizacionService.cs:109,133,136` | Subir/Bajar son handlers sincrónicos sobre `HttpClient` con `.GetAwaiter().GetResult()` y timeout por defecto ~100 s: la UI se congela sin progreso ni cancelación. **Corregir:** `async`, timeout explícito y cancelación. |

**Verificación positiva adicional:** middleware de API key y puerto 5080; serialización camelCase
consistente entre API y cliente; matriz de permisos centralizada con `Autorizar()` en la mayoría de
las mutaciones y gate `Accion.Leer` en el menú; exportación CSV real de libros IVA y CSV/XLSX del
reporte general; `PdfSimple`/`XlsxSimple` usados y validados en el smoke; KPIs calculados desde
repositorios reales (el problema es el descuento duplicado y la morosidad, no datos inventados).

**Duplicidades cruzadas señaladas:** AUD-01 = ARQ-02; AUD-04 = SEC-08; AUD-12 = P-09;
AUD-10 solapa SEC-05/ARQ-03; AUD-14 solapa P-20. Se listan para no perder el contexto de cada
revisión, pero no deben contarse como defectos independientes.

---

## 5. Riesgos y límites declarados

Estos límites no son defectos ocultos: están documentados en `docs/ARQUITECTURA_V3.md` y en el
README. Se listan aquí para que el informe sea honesto sobre lo que el sistema **no** garantiza:

- El CAE simulado es ficticio y no válido ante AFIP. El proveedor real WSFEv1 está implementado
  pero **no probado** contra el organismo: no hay certificado X.509 ni CUIT habilitado.
- La sincronización multi-sucursal no resuelve conflictos de edición simultánea de la misma fila.
- Los lotes no se descuentan automáticamente al facturar.
- El auto-update prepara archivos pero no reemplaza el EXE en ejecución; además, el repo no
  tiene releases publicadas, así que no hay versión disponible que descargar hoy.
- No hay firma de código, MSI, ni prueba de carga multiusuario sostenida.
- Los libros IVA son exportables para el contador, no constituyen una DDJJ oficial.
- La clave inicial `admin / Admin1234!` es conocida y está en el código de seed; se mitiga con
  cambio obligatorio de contraseña en el primer login. **No estaba documentado** que el seed se
  repite si el usuario `admin` se renombra o elimina (SEC-01).

Tres brechas detectadas **no** estaban documentadas como limitaciones y por eso se cuentan como
hallazgos: la sincronización “por fecha” no existe (ARQ-02/AUD-01), el backup programado depende de
que la app esté abierta (AUD-11) y varias capacidades v3 no están expuestas en la UI (AUD-09).

---

## 6. Conclusión

La aplicación **existe, compila, pasa las pruebas ejecutadas y el CI remoto está en verde**. La
separación por capas, el hashing de contraseñas, el uso de parámetros SQL, el fail-fast de la UI y
los bloqueos transaccionales base están bien resueltos. Sin embargo, la auditoría contradice tres
afirmaciones centrales de la v3:

1. **La sincronización “por fecha” no está implementada** y la idempotencia por `Id` falla en
   inserciones (ARQ-02/AUD-01/AUD-02). Hoy cada bajada descarga el catálogo completo y un Id local
   nuevo se remapea en la central.
2. **La idempotencia contable es vulnerable a concurrencia** (ARQ-01): el conjunto de asientos
   existentes se lee antes del lock y no hay índice único por `(origen, origen_id)`.
3. **Los KPIs y el libro IVA Ventas subestiman el neto** por restar el descuento dos veces
   (AUD-05), con impacto contable visible para el contador.

A eso se suman riesgos operativos reales: `pg_advisory_xact_lock` retenido tras validaciones
fallidas (P-01), API que sigue sirviendo si fallan las migraciones (P-02), re-siembra del
administrador con credencial pública (SEC-01), timeout/deadlock en `pg_dump`/`pg_restore` (P-04) y
un artefacto de API que sólo funciona por un parche local ignorado por Git (P-03).

**Recomendación:** no desplegar en producción multiusuario ni presentar la v3 como “equivalente a
Tango” hasta completar el nivel P0. El modo local/monousuario con PostgreSQL configurable es
utilizable, pero debe corregirse lo anterior antes de exponerlo a varias sucursales o a un
contador que confíe en los libros IVA. AFIP real sigue sin probarse por falta de certificado.

### Plan de remediación priorizado

**P0 — bloqueantes (corregir antes de cualquier despliegue multiusuario):**

1. P-01 y ARQ-01: mover los locks después de validar y añadir índice único de asientos; pruebas de
   concurrencia.
2. P-02: fail-fast o 503 en la API si las migraciones fallan.
3. AUD-02 con ARQ-02/AUD-01/AUD-03: clave de sincronización global, deduplicación de `Id <= 0`,
   fecha de modificación y filtro real por sucursal; o documentar honestamente “sync completa”.
4. AUD-05: usar `Subtotal` ya neto en KPIs y libro IVA, con test de montos exactos con descuento.
5. SEC-01: seed único y seguro del administrador.
6. P-03: fijar runtime en el proyecto/`Directory.Build.props`, publicar la API en CI y verificar
   el `runtimeconfig` del artefacto.

**P1 — correcciones funcionales y de defensa en profundidad:**

- Seguridad: SEC-02 (lockout de login), SEC-03 (comparación en tiempo constante + rate limit),
  SEC-05/ARQ-03/AUD-10 (`Autorizar` en lecturas y DTO sin secretos), SEC-07 (respaldos por servicio
  autorizado), SEC-08/AUD-04 (errores genéricos).
- Operaciones: P-04 (streams en paralelo), P-05 (búsqueda de binarios y startup), P-06 (verificación
  real de backups y limpieza de parciales), P-07 (JSON corrupto), P-08 (excepciones del
  actualizador), P-10 (checksum CRLF), P-11 (rollback idempotente), P-16 (seed transaccional),
  AUD-11 (backup fuera del timer de UI).
- Negocio/UI: ARQ-04 (firmas del contrato), ARQ-05 (ajuste de caja en arqueos), ARQ-06
  (balance validado), ARQ-07 (CUIT/IVA de notas), AUD-06 (morosidad por período), AUD-07 (abrir
  reportes guardados), AUD-09 (conectar servicios a la UI).
- Consistencia: P-09/AUD-12 (versión), P-20/AUD-08/AUD-13/AUD-14/AUD-15 (documentación y
  redacción de la cobertura real de pruebas).

**P2 — endurecimiento y cobertura:**

- P-12 a P-15, P-17 a P-19, AUD-16 (UI no bloqueante).
- Ampliar `DB.Check` a las tablas v3, FKs/checks, desbordamiento numérico, concurrencia,
  `Verificar`, `BackupService`, `ActualizadorService` y API; ejecutarlo en CI.
- Requisitos previos del instalador y verificación del runtime en destino.

Tras cada nivel, repetir `scripts/compilar.ps1`, el check de BD real y las llamadas a la API, y
añadir regresiones para los defectos corregidos.

---

## 7. Remediación aplicada en 0.3.1 (2026-11-24)

Las secciones 1–6 son el informe original del commit `8ba8dbc`. Esta sección
registra lo que se corrigió después, sin reescribir los hallazgos.

| Hallazgo | Acción | Evidencia |
|---|---|---|
| P-01, P-11 | Los locks se toman tras validar; salida fallida con `DescartarCambios()`; rollback idempotente y tolerante a transacciones ya cerradas. | `FacturaService.cs`, `CompraService.cs`, `CuentaService.cs`, `ContabilidadService.cs`, `PostgresUnitOfWork.cs:504-524` |
| ARQ-01 | `existentes` se lee dentro del lock; nueva migración `003_integridad.sql` con `ux_asientos_origen`. | `DB.Check`: "Índice único de asientos por origen" y "Asiento duplicado rechazado por índice único" |
| P-02 | La API lanza la excepción de migración al arrancar. | Smoke: "API con BD inválida -> falla al arrancar" |
| AUD-02 | Upsert por clave natural compartido en `SincronizacionUpserts`; el Id remoto no se inserta; filas sin identidad se omiten. | 3 tests nuevos + push repetido (2 → 2 filas, no 4) |
| AUD-05 | KPIs y libro IVA usan `Subtotal` ya neto. | Test con `Descuento = 20`: neto 180, no 160 |
| SEC-01 | Seed busca por rol, dentro de transacción con `ON CONFLICT DO NOTHING`. | `DB.Check`: "Seed no reinserta admin renombrado" |
| P-03 | API publicada self-contained; runtime 8.0.0 con `LatestPatch`; smoke de API en CI. | `publicacion/api-win-x64`, `scripts/smoke-api.ps1`, `ci.yml` |
| P-09, P-20 | Ensamblado 0.3.1.0; README e INSTALACION con recuentos reales. | `Directory.Build.props`, `CHANGELOG.md` |
| P-10 | `.gitattributes` con `*.sql text eol=lf`. | Archivo en raíz |
| AUD-04 | Errores 500/400 genéricos, detalle sólo en logs. | `Api/Program.cs` |

**Reverificación real (2026-11-24):** build 0/0; tests **30/30**; smoke de UI
**28 PASS** (20 controles + 8 aserciones); `DB.Check` **22/22** contra PostgreSQL
16 en cluster temporal, incluido `pg_dump`/`pg_restore`; API self-contained
**401 / 503 / 200**, push repetido idempotente y fail-fast con BD inválida. El CI
remoto anterior (`45486957288`) queda como evidencia del estado auditado; el
nuevo CI con publish y smoke de API debe confirmarse en el push de esta versión.

**Sigue abierto en 0.3.1:** todo el nivel P1 y P2 del plan. La sincronización
por fecha no se implementó: se corrigió la idempotencia pero se documentó
honestamente como sincronización completa. Ver la sección 8 para el cierre de
P1/P2 en 0.4.0.

---

## 8. Remediación aplicada en 0.4.0 (2026-11-24)

| Hallazgo | Acción | Evidencia |
|---|---|---|
| SEC-02, SEC-03 | Lockout 5/15 min, política de clave y API key con hash + `FixedTimeEquals`; rate limit aplicado con `RequireRateLimiting` en `/api/sync`. | `AuthService`, `UsuarioService`, `Api/Program.cs`, `SeguridadP1Tests`, `smoke-api.ps1` |
| SEC-05, ARQ-03, AUD-10 | DTO sin secretos y `Autorizar` en lecturas y servicios; sin acceso directo a repositorios desde la UI. | `UsuarioDto`, servicios, `SeguridadP1Tests`, UI smoke |
| SEC-07 | Restauración por `BackupService` con gate, ruta validada y auditoría. | `BackupService`, `FormRespaldos`, `OperabilidadP1Tests` |
| SEC-09 | `Autorizar` bloquea el resto del sistema con clave temporal. | `ServicioBase`, `DB.Check`: "Cambio de clave temporal desbloquea servicios" |
| SEC-10 | Certificado AFIP con `EphemeralKeySet`, sin clave exportable. | `AfipWsfeFacturador.cs` |
| P-04 a P-08 | Backups en paralelo, `.partial`, `PGDMP`/`pg_restore --list`, JSON con `Version`/`ErrorCarga`, actualizador tolerante. | `RespaldadorPostgres`, `OperabilidadP1Tests` |
| ARQ-05 | Arqueo crea movimiento con signo y ajusta saldo en la misma transacción. | `TesoreriaService`, `NegocioP1Tests` |
| ARQ-06 | Validación en `CrearAsiento` + trigger diferido en `005_balance.sql`. | `DB.Check`: balance aceptado/rechazado |
| ARQ-07 | CUIT validado/normalizado; IVA de notas prorrateado desde la factura. | `FacturacionElectronicaService`, `NegocioP1Tests` |
| AUD-06 | Morosidad por comprobante y `hasta`; KPIs con fecha de corte. | `CuentaService`, `ReportesService`, `NegocioP1Tests` |
| AUD-07, AUD-09 | Reportes guardados operables; capacidades v3 conectadas a la UI. | `ReportesAvanzadosControl`, `CuentasControl`, `InventarioControl`, `TesoreriaControl`, UI smoke |
| AUD-08 | Libros IVA exportables a XLSX y CSV. | `ContabilidadControl` |
| AUD-11, AUD-15 | Límite del backup programado y recuentos/versiones documentados. | `README.md`, `INSTALACION.md` |
| AUD-16 | Handlers async con progreso, cancelación y timeout de 30 s. | `SucursalesControl`, `SincronizacionService`, `NegocioP1Tests` |
| P-12 a P-15 | Precheck de esquema previo, FKs, índices normalizados y `search_path=public`. | `MigradorEsquema`, `006_endurecimiento.sql`, `DB.Check` |
| P-17 a P-19 | Checksum restaurado en `finally`, limpieza de datos QA y publicación atómica. | `DB.Check`, `scripts/compilar.ps1` |

**Reverificación real (2026-11-24):** build 0/0; tests **42/42**; UI smoke
**28 líneas PASS**; `DB.Check` **34/34** contra PostgreSQL 16 dos ejecuciones
seguidas; `scripts/compilar.ps1` con `EXIT=0`. API self-contained con smoke en
CI. Los detalles de ese smoke quedan registrados en el release `v0.4.0`.

**Límites que siguen siendo honestos:** AFIP real **no está probado** (no hay
certificado X.509 ni CUIT habilitado; el CAE simulado no es válido); la sync
no es incremental ni resuelve conflictos; el backup programado sólo corre con
la app abierta; no hay instalador MSI, firma de código ni prueba de carga
multiusuario. No se presenta esta versión como equivalente a Tango ni como
producción multiusuario certificada.

---

## Apéndice — reproducción

```powershell
.\scripts\compilar.ps1
$env:GESTIONPYMES_DB='Host=127.0.0.1;Port=55434;Database=postgres;Username=postgres' # ajustar al cluster QA
$env:GESTIONPYMES_PG_BIN='E:\temp\opencode\pg\pgsql\bin'
dotnet run --project tests/GestionPymes.DB.Check -c Release --no-build --nologo
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\smoke-api.ps1
```

---

## 9. Dataset operativo de repuestos y reverificación (2026-11-29)

Se cargó un dataset de empresa de repuestos en la base aislada
`gestionpymes_repuestos` del cluster `127.0.0.1:55432`. **No** se usó
`5432/gestionpymes_dev` (instancia ajena). La carga se hizo enteramente desde
la capa Application (`ServiciosApp`: clientes, productos, lotes, transferencias,
facturas, cobros, compras, pagos, caja, asientos y facturación electrónica), sin
inserciones directas por SQL ni migraciones destructivas. Las credenciales de
demo y la clave de API quedan fuera del repositorio, en `E:\temp\opencode\pg`.

**Cantidades verificadas en PostgreSQL:**

| Entidad | Filas |
|---|---:|
| Clientes (talleres, concesionarias, flotas) | 140 |
| Proveedores de repuestos | 64 |
| Productos con SKU `RP-####` | 420 |
| Facturas / ítems | 260 / 675 |
| Compras / ítems | 165 / 326 |
| Movimientos de stock | 1.691 |
| Movimientos de cuenta / aplicaciones | 664 / 239 |
| Lotes con vencimiento | 180 |
| Asientos contables / partidas | 503 / 1.431 |
| Comprobantes electrónicos simulados | 45 |
| Usuarios (admin, ventas, almacén, consulta, supervisor) | 9 |
| Cajas / movimientos / arqueos | 3 / 78 / 3 |
| Reportes guardados | 8 |
| Auditoría | 2.176 (crece con cada operación verificada) |
| **Total de filas comprobadas al cierre** | **9.080** |

**Consistencia real:** 0 asientos desbalanceados, 0 facturas con totales
incorrectos, 0 productos con stock negativo, 0 productos activos por debajo del
mínimo, 45 comprobantes electrónicos emitidos en modo simulado. La empresa
configurada quedó como «Repuestos del Sur S.A.».

**API con datos reales:** API self-contained en `http://127.0.0.1:5081`,
`/api/sync/pull` devolvió 140 clientes, 64 proveedores y 420 productos; dos
`/api/sync/push` idempotentes con una entidad existente no duplicaron filas;
sin `X-Api-Key` se obtuvo 401 y con `tipo=invalido` 400. Evidencia en
`docs/evidencia/gestionpymes-dataset-api.txt` del repositorio de GestionLogistica.

**UI con datos reales:** `conexion.config` cifrado con DPAPI del usuario
(entropy `GestionPymes.v0.2`) apunta a la base nueva; la UI publicada inició
sesión con `admin` y la credencial de demo (guardada fuera del repo), abrió
`Gestión PYME` y ejecutó «Calcular KPIs» en Reportes avanzados. Evidencia en
`docs/evidencia/gestionpymes-dataset-ui.txt` y las capturas
`gestionpymes-dataset-login.png` / `gestionpymes-dataset-ui.png`.

**Límite honesto:** los comprobantes electrónicos son simulados; el dataset es
de prueba y no sustituye una carga de producción ni una prueba de concurrencia
multiusuario.

## 10. Mejora de las vistas DataGridView

Se centralizó el estilo de las 21 grillas de 15 controles/forms en el helper
`src/GestionPymes.UI/EstiloGrilla.cs`, sin alterar la lógica de negocio ni los
nombres de columna que usan la selección por `Id` y las exportaciones.

- Cabecera azul `#1E406E` con texto en negrita, filas alternas gris claro,
  tipografía Segoe UI y selección de fila completa.
- Doble buffer para evitar parpadeo con listas grandes. Se respetan los anchos
  originales de columna: no se fuerza `AutoSizeColumnsMode.Fill`.
- Fechas `dd/MM/yyyy` e importes `N2` alineados a la derecha (solo formato
  visual; los valores y los nombres de columna no se modifican).
- Estados Pagada/Aprobada/Pendiente/Anulada y booleanos coloreados; stock por
  debajo del mínimo e importes negativos en rojo.
- Tooltips en textos largos y en el aviso de stock mínimo.

Tras una revisión se retiraron el renombrado de encabezados, la conversión de
booleanos a Sí/No y el redimensionado forzado, porque podían interpretarse como
datos cambiados o recortados. El estilo final es exclusivamente visual.

**Verificación:** build Release con 0 advertencias y 0 errores, 42/42 pruebas
de dominio y smoke UI con comprobaciones explícitas de estilo en las 21 grillas
más los flujos E2E existentes. Vista en vivo contra `gestionpymes_repuestos`:
420 productos, 140 clientes, 260 facturas, 165 compras y 9 usuarios con el
estilo aplicado. Evidencia en `docs/evidencia/gestionpymes-grillas.txt` del
repositorio de GestionLogistica (la captura de pantalla inicial se descartó por
haber registrado una ventana ajena a la aplicación).

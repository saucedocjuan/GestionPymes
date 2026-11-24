# Changelog

Todas las versiones notables se documentan aquí. El formato sigue
[Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/) y el proyecto usa
versionado semántico.

## [0.4.0] — 2026-11-24

Cierre de los hallazgos P1/P2 de `docs/AUDITORIA.md` y exposición real en la UI
de las capacidades v3. Versión de ensamblado `0.4.0.0`.

### Seguridad

- **SEC-02 / SEC-03:** lockout de 5 intentos / 15 min, política de clave de 8
  caracteres con mayúscula, minúscula y dígito, hash de API key comparado con
  `FixedTimeEquals` y límite de 30 req/min por IP en `/api/sync`, aplicado con
  `RequireRateLimiting` en `pull` y `push`.
- **SEC-05 / ARQ-03 / AUD-10:** `UsuarioDto` sin secretos; permisos verificados
  en los servicios de Application, también en lecturas; la UI no toca
  repositorios directamente.
- **SEC-07:** respaldo y restauración enrutados por `BackupService`, con
  validación de `.dump` dentro del destino, auditoría y gate de permisos.
- **SEC-09:** una clave temporal bloquea todas las operaciones excepto el cambio
  de contraseña, también si se evita el formulario.
- **SEC-10:** el certificado AFIP se carga con clave efímera, no exportable.

### Negocio y operabilidad

- **ARQ-05:** el arqueo ajusta `Caja.Saldo` y genera un `MovimientoCaja` de tipo
  `Arqueo` con signo en la misma transacción; la contabilidad lo trata como
  egreso/ingreso.
- **ARQ-06:** `CrearAsiento` valida el balance y la migración `005_balance.sql`
  lo exige en PostgreSQL con un trigger diferido.
- **ARQ-07:** CUIT de cliente normalizado y validado; IVA de notas derivado de la
  factura origen.
- **AUD-06:** morosidad calculada por comprobante/aplicación a una fecha de
  corte; los KPIs ya no ocultan deuda vencida con saldos futuros.
- **AUD-07 / AUD-09:** reportes guardados con `tipoReporte`, abrir/eliminar/exportar
  CSV; transferencias, lotes, stock por depósito, arqueos, bancos, tarjetas,
  vencimientos, cobros/pagos imputados y listado electrónico accesibles desde UI.
- **AUD-16:** Subir/Bajar son asíncronos, con progreso, cancelación y timeout de
  30 s.
- **P-04 a P-08:** streams paralelos, búsqueda de binarios, `.partial` con
  limpieza, verificación `PGDMP` + `pg_restore --list`, snapshot JSON tolerante
  y filtros ampliados del actualizador.

### Consistencia

- **P-12 / P-13 / P-14 / P-15:** precheck explícito para esquemas previos, FKs de
  depósito/lote, índices de identidad normalizada y `search_path` fijado en el
  migrador. Las migraciones históricas no se reescriben.
- **P-17 / P-18 / P-19:** restauración del checksum en `finally`, limpieza de
  datos de prueba y publicación con swap atómico.
- **AUD-08:** libros IVA exportables también a XLSX; contrato alineado.
- **AUD-11 / AUD-15:** se documenta que el backup programado requiere app abierta
  y se corrigen recuentos y redacción de versiones.
- El smoke de API usa `ConfigureAwait(false)` para no colgarse bajo
  Windows PowerShell 5.1 cuando se invoca desde otro `powershell`.

### Verificación

- Build: 0 errores / 0 advertencias.
- Tests unitarios: 42/42 (12 regresiones nuevas sobre 0.3.1).
- Smoke + QA E2E de UI: 28 líneas PASS (20 controles + 8 aserciones).
- Check PostgreSQL real: 34/34, ejecutado dos veces seguidas sin residuos.
- API self-contained y `scripts\compilar.ps1` con salida 0; smoke de API
  `RESULTADO API: OK` (401 / 503 / 429 / fail-fast), en local y en CI.

## [0.3.1] — 2026-11-24

Correcciones del nivel P0 de `docs/AUDITORIA.md`. Sin cambios de interfaz.

### Corregido

- **P-01 / P-11:** los locks de numeración se toman después de validar y se
  descarta la transacción en toda salida fallida; `DescartarCambios` ahora es
  idempotente y no enmascara el error original.
- **ARQ-01:** los asientos existentes se leen dentro del lock y la migración
  `003_integridad.sql` añade `ux_asientos_origen (origen, origen_id)`. Una base
  con duplicados previos **no migra**: hay que depurarla antes.
- **P-02:** la API falla al arrancar si las migraciones fallan, en vez de
  servir contra un esquema inválido.
- **AUD-02:** la sincronización usa clave natural (documento/código
  normalizado) en ambos lados; el `Id` remoto ya no se impone al insertar y se
  omiten filas sin identidad. Lógica compartida en `SincronizacionUpserts`.
- **AUD-05:** `Ventas netas`, margen, ticket y libro IVA Ventas ya no restan dos
  veces el descuento.
- **SEC-01:** el seed del administrador busca por rol, va en transacción con
  `ON CONFLICT DO NOTHING` y no reaparece si el usuario fue renombrado.
- **P-03:** la API se publica *self-contained* en CI y en `scripts/compilar.ps1`;
  se agregó `scripts/smoke-api.ps1` (paso propio de CI) que verifica 401, 503 y
  fail-fast. El script local publica pero no anida el smoke para evitar un
  bloqueo de Windows PowerShell 5.1 al llamarlo desde otro script.
- **P-09 / P-20:** versión del ensamblado alineada a `0.3.1` y documentación
  actualizada.
- **P-10:** `.gitattributes` fija `eol=lf` para las migraciones, estabilizando
  el checksum entre sistemas.
- **AUD-04:** la API ya no devuelve `ex.Message` en respuestas de error.

### Verificación

- Build: 0 errores / 0 advertencias.
- Tests unitarios: 30/30 (3 regresiones nuevas).
- Smoke + QA E2E de UI: 28 líneas PASS (20 controles + 8 aserciones).
- Check PostgreSQL real: 22/22, incluye índice único, seed renombrado y
  `pg_dump`/`pg_restore`.
- API self-contained: 401 sin clave, 200 en pull/push, push repetido idempotente
  y fallo de arranque con BD inválida.

## [0.3.0] — 2026-11-23

Versión inicial publicada con las 8 capacidades v3. Informe completo de
hallazgos en `docs/AUDITORIA.md`.

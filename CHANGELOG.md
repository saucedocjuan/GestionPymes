# Changelog

Todas las versiones notables se documentan aquí. El formato sigue
[Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/) y el proyecto usa
versionado semántico.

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

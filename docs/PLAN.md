# Plan de reconstrucción — estado real

## Entregado (v2)

1. Proyecto nuevo `GestionPymes.slnx`: Domain, Application, Infrastructure, UI,
   Tests, Smoke y DB.Check. Sin código de la app anterior ni de SQLite.
2. Dominio, servicios, permisos verificados en Application, resultados y reglas de negocio.
3. UI WinForms con 11 módulos, login, cambio obligatorio de clave y logout.
4. Auditoría de clientes, proveedores, productos, inventario, facturación, compras,
   cuentas, configuración, usuarios e ingreso al sistema.
5. Persistencia JSON local para arranque; PostgreSQL como destino configurado.
6. PBKDF2-SHA256 600.000 iteraciones con migración del formato anterior.
7. Impresión paginada, PDF propio y exportación Xlsx sin dependencias externas.
8. Esquema PostgreSQL versionado (`001_inicial.sql`) con checksum, FK, constraints,
   `NUMERIC(14,2)` y seed idempotente.
9. `IUnitOfWork` PostgreSQL con `FOR UPDATE`, `pg_advisory_xact_lock` y rollback real.
10. Cadena de conexión cifrada con DPAPI; backup con `pg_dump` y restore con `pg_restore`.
11. Smoke + QA E2E con interacción real de controles: alta → factura → cobro → anulación.
12. Instalador portable (PowerShell), `.gitignore` y CI de GitHub Actions.

## Entregado (v3 — contrato en `docs/ARQUITECTURA_V3.md`)

1. Facturación electrónica: comprobantes con CAE, QR AFIP, notas de crédito/débito,
   proveedor simulado y proveedor AFIP WSFE real (requiere certificado).
2. Contabilidad: asientos automáticos balanceados e idempotentes, libros IVA
   Compras/Ventas exportables.
3. Cuentas corrientes con imputación de cobros/pagos a comprobantes, vencimientos
   y morosidad.
4. Tesorería: cajas con arqueo, cuentas bancarias y tarjetas.
5. Stock con depósitos y lotes; transferencias entre depósitos.
6. API central para sincronización de sucursales con clave de API.
7. Backup programado con verificación y retención; actualizador desde GitHub Releases.
8. Reportes parametrizables guardados y KPIs reales (margen, morosidad, ticket promedio).
9. Migración `002_v3.sql` versionada y con checksum; seed de depósito y caja principal.

## Limitaciones honestas

- El CAE del modo simulado **no es válido ante AFIP**. El modo real necesita certificado
  X.509, CUIT habilitado y CryptoKey; no se incluye ninguno.
- La sincronización multisucursal es por fecha con idempotencia por Id; no resuelve
  conflictos de edición simultánea de la misma fila.
- Los lotes no se descuentan automáticamente al facturar: el stock global sigue siendo
  la fuente de verdad para ventas.
- El auto-update descarga y extrae a una carpeta de preparación; reemplazar el EXE en
  ejecución requiere reinicio o script externo.
- No hay firma de código ni MSI; el instalador es portable.
- No hay prueba de carga multiusuario; los locks de BD están implementados y verificados,
  pero no sometidos a concurrencia real sostenida.
- CI compila y prueba en Windows; no prueba PostgreSQL salvo el check manual/local.

## Decisiones

- Una sola aplicación soportada. SQLite eliminado.
- PostgreSQL elegido; la app no degrada a JSON cuando la BD está configurada.
- Las nuevas capacidades se agregan con migración nueva, nunca reescribiendo `001`.
- Los permisos se comprueban en servicios, no sólo en la UI.

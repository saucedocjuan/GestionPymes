# Plan de reconstrucción — estado real

## Entregado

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

## Pendencia honesta

- Esquema, `IUnitOfWork`, checksum de migraciones, rollback, `pg_dump` y `pg_restore`
  probados contra una instancia PostgreSQL real (14/14 checks).
- No hay firma de código del ejecutable ni MSI; el instalador es portable.
- La concurrencia multiusuario se implementó con locks de BD, pero no se hizo una
  prueba de carga con varios clientes simultáneos.
- CI compila y prueba en Windows; no prueba PostgreSQL porque el runner no incluye servidor.

## Decisiones

- Una sola aplicación soportada. SQLite eliminado.
- PostgreSQL elegido; la app no degrada a JSON cuando la BD está configurada.
- Base al final por pedido, ampliada luego por "hagamos todo".

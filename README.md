# Gestión PYME (v0.4.0)

Aplicación de gestión para PYMEs en **WinForms .NET 8 + PostgreSQL**. Una sola
aplicación soportada; la versión anterior y el ejecutable SQLite fueron eliminados.

## Descargar e instalar

Los paquetes listos para usar están en
[Releases](https://github.com/saucedocjuan/GestionPymes/releases):

- **Instalador** (`GestionPymes-Setup-*.exe`): se ejecuta y listo. No hace falta
  instalar .NET ni PostgreSQL; el instalador trae todo y prepara la base local.
- **Portable** (`GestionPymes-Portable-*.zip`): descomprimir y ejecutar
  `Iniciar GestionPymes.cmd`. Útil si Windows Defender bloquea el instalador.

Primer acceso: usuario `admin`, contraseña `Admin1234!` (la aplicación pide
cambiarla). Guía completa en [`docs/INSTALADOR.md`](docs/INSTALADOR.md).


## Arquitectura

```
src/GestionPymes.Domain          Entidades, enums e interfaces de repositorio
src/GestionPymes.Application     Servicios, reglas, permisos, resultados, DTOs de sync
src/GestionPymes.Infrastructure  PostgreSQL, migraciones, hash, AFIP WSFE, backups
src/GestionPymes.UI              WinForms (19 entradas de menú, 20 controles)
src/GestionPymes.Api             API central de sincronización (minimal API)
tests/                           xUnit, smoke+E2E de UI, check de BD real
```

La capa de aplicación no depende de WinForms ni de Npgsql. Los permisos se
verifican en los servicios, nunca sólo deshabilitando controles.

## Módulos

**Base:** inicio con KPIs, clientes, proveedores, productos, inventario,
facturación, compras, cuentas corrientes, reportes, usuarios y configuración.

**v3 (comparación con Tango Gestión):**

1. **Facturación electrónica**: facturas, notas de crédito/débito, CAE, QR AFIP,
   libros IVA; proveedor simulado por defecto y WSFEv1 real con certificado X.509.
2. **Contabilidad**: asientos automáticos balanceados e idempotentes por origen.
3. **Cuentas**: imputación de cobros/pagos a comprobantes, vencimientos y morosidad.
4. **Tesorería**: cajas, arqueos con diferencia, bancos y tarjetas.
5. **Stock**: depósitos, transferencias y lotes.
6. **Multi-sucursal**: API central con `X-Api-Key` y sincronización idempotente
   por clave natural (documento/código). El parámetro `desde` hoy **no filtra**;
   ver límites más abajo.
7. **Actualizaciones**: consulta de GitHub Releases y descarga a carpeta de preparación.
8. **Backups**: programación, verificación con `pg_restore --list` y retención.
9. **Reportes**: guardado de reportes y KPIs reales (margen, morosidad, ticket).

## Ejecutar

```powershell
.\scripts\compilar.ps1                 # build + tests + smoke/E2E + publicación
dotnet run --project src/GestionPymes.UI -c Release
```

Acceso inicial: **admin / Admin1234!** (cambio obligatorio de clave).

Sin base configurada la app usa `%APPDATA%\GestionPymes\datos.json` para arrancar.
Con `GESTIONPYMES_DB` o cadenaguardada, usa PostgreSQL y se detiene si falla, para
evitar divergencias. Ver `docs/INSTALACION.md` y `docs/ARQUITECTURA_V3.md`.

## Verificación real

- Build de los 8 proyectos: **0 errores, 0 advertencias** (`TreatWarningsAsErrors`).
- Tests unitarios: **42/42**.
- Smoke + QA E2E de UI: **28 líneas PASS** = 20 controles instanciados y
  8 aserciones funcionales (`RESULTADO: OK`).
- Check manual contra PostgreSQL: **34/34** (`RESULTADO BD: OK`, repetible),
  incluye migraciones 001–006, balance contable, identidad normalizada, FKs,
  seed del administrador, locks, rollback, numeración, `pg_dump` y `pg_restore`.
  No corre en CI.
- API self-contained: **401** sin `X-Api-Key`, **503** sin `GESTIONPYMES_DB`,
  **429** tras 30 intentos y fallo de arranque con BD inválida
  (`RESULTADO API: OK`). El smoke corre en CI; pull/push con BD real quedan
  como verificación manual y no se afirma aquí un 200.

## Límites honestos

- El CAE **simulado no es válido ante AFIP**. El modo real requiere certificado
  X.509 con clave privada, CUIT habilitado para WSFE y conectividad; no se incluye
  ninguno y no se afirma un CAE real sin respuesta positiva del organismo.
- La sincronización no resuelve conflictos de edición simultánea de la misma fila
  y **no es incremental**: cada bajada trae el catálogo completo (`desde` no
  filtra). Los lotes no se descuentan automáticamente al facturar.
- Ver `docs/AUDITORIA.md`: el informe audita el commit `8ba8dbc`; las secciones 7
  y 8 registran `0.3.1` y `0.4.0`. El lockout, los permisos en servicios, el
  ajuste por arqueo, la morosidad con fecha de corte y la UI no bloqueante ya
  están corregidos y verificados.
- El backup programado es un temporizador de la app: **sólo corre con la
  aplicación abierta**. Para copias con la app cerrada use el Programador de
  Windows o el respaldo manual.
- El auto-update prepara los archivos; reemplazar el EXE en uso requiere reinicio.
- No hay firma de código, MSI ni prueba de carga multiusuario sostenida.
- Los libros IVA son exportables para el contador, no una DDJJ oficial.

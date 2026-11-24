# Gestión PYME — reconstrucción desde cero (v0.1.0)

Estado: **aplicación funcional en local, base de datos pendiente**.

Este proyecto se creó desde cero el 2026-11-23. La versión anterior se envió a la papelera; no se reutilizó código, documentación ni esquema.

## Arquitectura

```
src/GestionPymes.Domain          Entidades, enums e interfaces de repositorio
src/GestionPymes.Application     Servicios, reglas de negocio, permisos, resultados
src/GestionPymes.Infrastructure  Persistencia local temporal, reloj, hash de contraseñas
src/GestionPymes.UI              WinForms .NET 8 (login, menú, 11 módulos)
tests/GestionPymes.Tests         xUnit sobre reglas de negocio
```

La capa de aplicación **no depende** de WinForms ni de la persistencia. Las reglas se comprueban en servicios, no sólo deshabilitando botones.

## Módulos implementados

- **Inicio**: KPIs del mes y últimas facturas.
- **Clientes / Proveedores / Productos**: ABM con filtros y validaciones.
- **Inventario**: entradas, salidas y ajustes con historial; el stock sólo se modifica aquí (o en el alta inicial del producto).
- **Facturación**: alta con ítems, IVA y descuentos recalculados en servidor, numeración anual, cobro parcial, anulación con reversión exacta, vista previa e impresión paginada.
- **Compras**: alta con ítems, deuda, pago y anulación con reversión exacta.
- **Cuentas**: movimientos de clientes y proveedores, saldos y cobros/pagos.
- **Reportes**: resumen del período, stock bajo, saldos y exportación CSV.
- **Usuarios**: ABM con roles (Administrador, Vendedor, Almacenero, Consulta).
- **Configuración**: datos de la empresa y alícuota por defecto.

## Reglas críticas ya cubiertas por tests

1. El stock **nunca** se escribe desde el maestro de productos.
2. Anular un comprobante pagado revierte **todos** sus asientos: el neto queda en cero.
3. `MarcarPagada` acredita sólo la diferencia pendiente, aunque haya cobros parciales previos.
4. Los permisos se aplican en los servicios: un rol `Consulta` no puede modificar nada aunque llame directamente al repositorio/servicio.
5. Hashes PBKDF2-SHA256 de 600 000 iteraciones en formato `pbkdf2$600000$salt$hash`, con migración transparente del formato legacy de 100 000.
6. Los datos (incluidos ítems de facturas y saldos) sobreviven a un reinicio.

## Ejecutar

```powershell
dotnet build GestionPymes.slnx -c Release
dotnet test  GestionPymes.slnx -c Release
dotnet run --project src/GestionPymes.UI -c Release
```

Acceso inicial: **admin / Admin1234!** (el sistema pide cambiarlo; el cambio está marcado en el usuario).

Los datos se guardan temporalmente en `%APPDATA%\GestionPymes\datos.json`. **Esto se reemplazará por PostgreSQL al final de la reconstrucción.**

## Verificación actual

- Build: **0 errores, 0 advertencias** (`TreatWarningsAsErrors` activo).
- Pruebas de negocio: **14/14** en `tests/GestionPymes.Tests`.
- Smoke test de UI: **14/14 pantallas** construidas sin excepciones (`tests/GestionPymes.UI.Smoke`), incluido `FormPrincipal`.
- Ejecutable publicado: inicia, acepta el login y abre la ventana principal.
- `scripts/compilar.ps1` ejecuta build + tests + smoke + publicación en un solo paso.

## Pendiente explícito (no hecho)

La estructura de la base de datos se deja **para el final**, por decisión del usuario. Hoy no hay esquema SQL, migraciones ni conexión a PostgreSQL. Tampoco hay instalador, backup ni PDF propio: se agregarán después de cerrar la funcionalidad y la UI.

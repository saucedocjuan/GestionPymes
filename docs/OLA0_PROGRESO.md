# Ola 0 — base transversal: estado final verificado

Fecha: 2026-11-30
Repositorio: `https://github.com/saucedocjuan/GestionPymes`
Rama local: `master`

Este documento cierra la brecha transversal relevada en `docs/GAP_SPEC_MODULOS.md`.
No modifica producción de GestionLogistica: todo el trabajo se hizo en el repo de
GestionPymes, con base de datos PostgreSQL aislada en `127.0.0.1:55432`.

## Alcance completado

| Bloque | Resultado | Commit |
|---|---|---|
| Auditoría de módulos y matriz de brechas | Documentado | `50d245e`, `ec91b29` |
| Estilo de grillas sin cambiar anchos/encabezados/valores | Verificado | `fec1a48` |
| `Anular` vs `Aprobar`; anular pagado exige aprobación | Implementado | `47bcca8` |
| Auditoría inmutable en BD y visor con permiso propio | Implementado | `663e4aa` |
| Contraasiento automático al anular comprobantes contabilizados | Implementado | `101cf0b` |
| Módulos activables que ocultan menú y bloquean servicios | Implementado | `674553b` |
| Multiempresa con selector en login, menú *Empresas* y partición en BD | Implementado | `fb5d24a` |
| Búsqueda global y exportación general CSV/XLSX/PDF | Implementado | `9ad64f9` |
| Importadores CSV/XLSX con validación por servicios | Implementado | `c45298a` |
| Job de backup fuera del `Timer` de WinForms | Implementado | `a3cd63b` |
| Paginación `LIMIT/OFFSET` y prueba de carga con 100.000 productos | Implementado | `f4455a8` |

Los siete bloqueantes de la Ola 0 quedaron cubiertos. La matriz de brechas pasó de
**15 OK / 40 PARCIAL / 39 NO** a **24 OK / 38 PARCIAL / 32 NO**. La base transversal
pasó de 4 a 12 de 14 ítems completos; quedan abiertos el borrado físico de algunos
maestros y la prueba automática de restauración en CI.

## Decisiones respetadas

- No se crearon dos ediciones ni conmutadores rígidos: "simple" es la base y
  "avanzada" son las capacidades v3. Los módulos están todos activos por defecto;
  la desactivación es explícita y persistida en `EmpresaConfig.ModulosActivos`.
- Los núcleo (`Inicio`, `Usuarios`, `Configuración`, `Auditoría`, `Actualizaciones`)
  no se pueden desactivar.
- Los datos previos a la migración multiempresa permanecen en la empresa 1: no se
  borraron ni movieron filas. La migración `009` agrega columnas y claves foráneas;
  la `010` alinea la secuencia de `empresas` sin tocar filas.
- La empresa nueva hereda configuración, depósito, caja y administradores de la
  empresa activa; no hereda comprobantes ni movimientos.
- Ninguna contraseña, clave API ni cadena de conexión se escribió en el repositorio
  ni en la evidencia.

## Verificación

Comandos ejecutados desde la raíz del repositorio:

```powershell
dotnet build GestionPymes.slnx -c Release --nologo
dotnet test  GestionPymes.slnx -c Release --no-build --nologo
dotnet run --project tests/GestionPymes.UI.Smoke -c Release --no-build
dotnet run --project tests/GestionPymes.DB.Check -c Release --no-build   # con GESTIONPYMES_DB del entorno aislado
dotnet run --project src/GestionPymes.Programador -c Release --no-build  # sin GESTIONPYMES_DB
```

Resultados:

- Compilación: **0 errores, 0 advertencias**.
- Tests unitarios: **65/65 correctos**.
- Smoke de UI: **RESULTADO: OK**, incluye alta de cliente/producto/empresa desde la
  UI, búsqueda global, factura, cobro, anulación, stock restaurado, cambio de clave,
  importación de XLSX y generación de PDF/XLSX válidos.
- Check de PostgreSQL: **RESULTADO BD: OK**, incluye 10 migraciones idempotentes,
  trigger de auditoría, 23 tablas con `empresa_id`, aislamiento entre empresas,
  índices tenant-scoped y paginación en servidor.
- Programador de backups sin `GESTIONPYMES_DB`: código de salida **2**, sin fugas de
  información sensible.

Evidencia en texto: `docs/evidencia/ola0-build-test.txt`, `ola0-smoke.txt`,
`ola0-db-check.txt` y `ola0-programador.txt`.

## Documentación relacionada

- `docs/AUDITORIA_MODULOS.md`: menú real, visibilidad por módulo y núcleo no ocultable.
- `docs/GAP_SPEC_MODULOS.md`: matriz de 94 requisitos actualizada.
- `docs/BACKUP_PROGRAMADO.md`: instalación del job con Task Scheduler o cron.

## Pendiente fuera de la Ola 0

Olas 1 a 3 de `docs/GAP_SPEC_MODULOS.md`: letras A/B/C y QR impreso, remitos,
presupuestos y pedidos, mostrador, condiciones de pago, recepción de compras,
toma de inventario, recibos, cierre de caja, plan de cuentas, stock valorizado,
listas de precios, comisiones, e-commerce, controlador fiscal, producción y
centros de costo.

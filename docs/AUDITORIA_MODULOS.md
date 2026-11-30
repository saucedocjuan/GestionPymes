# Auditoría de módulos — base para decidir visibilidad

Fecha: 2026-11-30 (actualizado al cierre de la Ola 0)
Fuente: `src/GestionPymes.UI/FormPrincipal.cs` (menú real), `src/GestionPymes.Domain/Enums.cs`
(`Modulo`), `src/GestionPymes.Application/Authorization/Permisos.cs`,
`src/GestionPymes.Application/Servicios/ConfiguracionService.cs` y los controles de
`src/GestionPymes.UI/`.

## Aclaración importante

Hoy **no existen dos ediciones del producto**. No hay un modo "simple" y un modo
"avanzado" implementados. Las columnas "Versión simple" y "Versión avanzada" clasifican
las capacidades que **ya están en el código**: "simple" es lo imprescindible para
operar y "avanzada" son las funciones que hoy viven en la capa v3.

**Sí existe un conmutador de visibilidad.** `EmpresaConfig.ModulosActivos` persiste una
lista separada por comas: cadena vacía = todos activos (comportamiento de las
instalaciones anteriores). `Permisos.ConfigurarModulosActivos` la aplica al iniciar
sesión; `AgregarMenu` no agrega el ítem cuando el módulo está desactivado y
`Permisos.Exigir` bloquea también el servicio. `Inicio`, `Usuarios`, `Configuración`,
`Auditoría` y `Actualizaciones` son núcleo y no se pueden desactivar.

El menú tiene 24 entradas: 21 creadas con `AgregarMenu`, más `Sistema`, `Seguridad`
y `Salir`. El enum `Modulo` tiene 18 valores. `Fact. electrónica` y
`Reportes avanzados` tienen clave propia desde la Ola 0; antes compartían permiso con
`Facturación` y `Reportes`.

## Tabla

| # | Módulo del menú | Control / módulo | Versión simple (base) | Versión avanzada (ya implementada) | ¿Se puede ocultar hoy? |
|---|---|---|---|---|---|
| 1 | Inicio | `DashboardControl` / `Inicio` | 4 tarjetas del mes (ventas, compras, cobros, stock bajo) y últimas 15 facturas | KPIs completos en *Reportes avanzados* (margen, morosidad, ticket) | **No.** Núcleo y pantalla de arranque |
| 2 | Clientes | `CrudControl<Cliente>` / `Clientes` | ABM de clientes con condición IVA y validación | Saldos, vencimientos e imputación de cobros en *Cuentas* | **Sí.** `Clientes` |
| 3 | Proveedores | `CrudControl<Proveedor>` / `Proveedores` | ABM de proveedores | Cuenta corriente de proveedores y libro IVA Compras | **Sí.** `Proveedores` |
| 4 | Productos | `CrudControl<Producto>` / `Productos` | ABM con precios, stock, mínimo y activo (stock no editable en el editor) | Depósitos y lotes en *Inventario*; ventas por producto en *Reportes avanzados* | **Sí**, pero *Vendedor* y *Almacenero* dependen de él |
| 5 | Inventario | `InventarioControl` / `Inventario` | Movimientos de stock con motivo y documento | Depósitos, transferencias, ingreso de lotes y stock por depósito | **Sí.** `Inventario` |
| 6 | Facturación | `FacturasControl` / `Facturacion` | Buscar/listar, nueva factura, imprimir, PDF, anular y marcar pagada | Cobro imputado, anulación con contraasiento y aprobación para comprobantes pagados | **Sí.** `Facturacion` |
| 7 | Compras | `ComprasControl` / `Compras` | Buscar/listar, nueva compra, marcar pagada y anular | Libro IVA Compras y contraasiento al anular | **Sí.** `Compras` |
| 8 | Cuentas | `CuentasControl` / `Cuentas` | Movimientos por cliente/proveedor con saldo y forma de pago | Cobro/pago rápido imputado, vencimientos y morosidad | **Sí**, pero *Facturación* la usa para cobrar |
| 9 | Reportes | `ReportesControl` / `Reportes` | Resumen del período, stock bajo y saldos; exportación CSV/XLSX | Reportes guardados, KPIs y ventas por producto | **Sí.** `Reportes` oculta también *Buscar* y *Exportar* |
| 10 | Buscar | `BusquedaGlobalControl` / `Reportes` | Búsqueda única en clientes, productos y comprobantes | Resultados filtrados por permiso por módulo y por empresa | **Sí**, junto con `Reportes` |
| 11 | Exportar | `ExportacionControl` / `Reportes` | Vista previa y CSV de los módulos consultables | XLSX y PDF de 11 módulos | **Sí**, junto con `Reportes` |
| 12 | Importar | `ImportacionControl` / `Clientes` | Alta desde CSV/XLSX con cabeceras | Validación por servicios (duplicados, stock inicial y auditoría) | **Sí**, junto con `Clientes` |
| 13 | Usuarios | `UsuariosControl` / `Usuarios` | ABM de usuarios con 4 roles y contraseña hasheada | Matriz de permisos por módulo y acción; cambio obligatorio de clave | **No.** Núcleo de administración |
| 14 | Auditoría | `AuditoriaControl` / `Auditoria` | Visor de quién/qué/cuándo con filtros y CSV | Registro inmutable por trigger en PostgreSQL y wrapper de sólo lectura | **No.** Núcleo |
| 15 | Configuración | `ConfiguracionControl` / `Configuracion` | Datos de empresa, IVA, símbolo monetario y días de vencimiento | Cadena de BD, migraciones, módulos activos, respaldos y modo electrónico | **No.** Núcleo |
| 16 | Empresas | `EmpresasControl` / `Configuracion` | Alta y selección de empresa activa | Herencia de configuración, depósito, caja y administradores | **No**, comparte `Configuracion` |
| 17 | Fact. electrónica | `ElectronicaControl` / `Electronica` | Emisión de comprobantes con CAE simulado (aviso explícito) | Notas de crédito/débito, QR AFIP y proveedor WSFEv1 real con certificado | **Sí.** Clave propia `Electronica` |
| 18 | Contabilidad | `ContabilidadControl` / `Contabilidad` | Listado de asientos | Generación balanceada e idempotente; libros IVA; contraasientos por anulación | **Sí.** `Contabilidad` |
| 19 | Tesorería | `TesoreriaControl` / `Tesoreria` | Cajas e ingresos/egresos | Arqueos con diferencia, cuentas bancarias y tarjetas | **Sí.** `Tesoreria` |
| 20 | Sucursales | `SucursalesControl` / `Sucursales` | Listado de sucursales | Sincronización HTTP con API key, subir/bajar, cancelable e idempotente | **Sí.** `Sucursales` |
| 21 | Reportes avanzados | `ReportesAvanzadosControl` / `ReportesAvanzados` | No existe como versión simple; todo el control es avanzado | KPIs, ventas por producto, guardar/abrir/eliminar reportes y CSV | **Sí.** Clave propia `ReportesAvanzados` |
| 22 | Sistema | `ToolStripMenuItem` (sin `Modulo` propio) | Respaldar ahora | Buscar actualizaciones desde GitHub Releases; job externo de backup | **Parcial.** Las acciones internas exigen `Actualizaciones` |
| 23 | Seguridad | `ToolStripMenuItem` (sin `Modulo` propio) | Cambiar contraseña y cerrar sesión | No tiene | **No.** Creado directamente |
| 24 | Salir | `ToolStripMenuItem` (sin `Modulo` propio) | Cerrar la aplicación | No tiene | **No.** Creado directamente |

`Actualizaciones` es núcleo, no tiene entrada propia en el menú y sólo gobierna las
acciones dentro de *Sistema*.

## Conclusión operativa

1. La visibilidad se decide en `Configuración`, se persiste en
   `EmpresaConfig.ModulosActivos` y se aplica al iniciar sesión. No requiere recompilar.
2. Ocultar un módulo también bloquea sus servicios: `Permisos.Exigir` se comprueba en
   Application, no sólo en la UI.
3. Los módulos núcleo (`Inicio`, `Usuarios`, `Configuración`, `Auditoría`,
   `Actualizaciones`) no se pueden desactivar; la instalación quedaría ingobernable.
4. `Sistema`, `Seguridad` y `Salir` no pasan por `AgregarMenu`; sus acciones internas
   sí comprueban permisos de `Actualizaciones` cuando corresponde.
5. Los permisos siguen siendo por rol: `Administrador` tiene todo; `Vendedor`,
   `Almacenero` y `Consulta` conservan la matriz documentada en `Permisos.cs`.

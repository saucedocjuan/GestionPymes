# Auditoría de módulos — base para decidir visibilidad

Fecha: 2026-11-30
Fuente: `src/GestionPymes.UI/FormPrincipal.cs` (menú real), `src/GestionPymes.Domain/Enums.cs`
(`Modulo`), `src/GestionPymes.Application/Authorization/Permisos.cs` y los controles de
`src/GestionPymes.UI/`.

## Aclaración importante

Hoy **no existen dos ediciones del producto**. No hay un modo "simple" y un modo
"avanzado" implementados, ni un flag de configuración para ocultar módulos.
Las columnas "Versión simple" y "Versión avanzada" clasifican las capacidades que
**ya están en el código**: "simple" es lo imprescindible para operar y "avanzada"
son las funciones que hoy viven en la capa v3. Sirve como insumo para la decisión
de qué queda visible y qué pasa a opcional; no describe un conmutador existente.

El menú tiene 19 entradas: 16 creadas con `AgregarMenu`, más `Sistema`, `Seguridad`
y `Salir`. El enum `Modulo` tiene 15 valores. `Fact. electrónica` usa el permiso
`Modulo.Facturacion` y `Reportes avanzados` usa `Modulo.Reportes`; `Actualizaciones`
no tiene entrada propia en el menú, sólo se usa para permisos dentro de `Sistema`.

## Tabla

| # | Módulo del menú | Control / módulo | Versión simple (base) | Versión avanzada (ya implementada) | ¿Se puede ocultar hoy? |
|---|---|---|---|---|---|
| 1 | Inicio | `DashboardControl` / `Inicio` | 4 tarjetas del mes (ventas, compras, cobros, stock bajo) y últimas 15 facturas | KPIs completos en *Reportes avanzados* (margen, morosidad, ticket) | **No.** Menú fijo y además es la pantalla de arranque (`FormPrincipal.cs:140`) |
| 2 | Clientes | `CrudControl<Cliente>` / `Clientes` | ABM de clientes con condición IVA y validación | Saldos, vencimientos e imputación de cobros en *Cuentas* | **No.** Sin flag de visibilidad |
| 3 | Proveedores | `CrudControl<Proveedor>` / `Proveedores` | ABM de proveedores | Cuenta corriente de proveedores y libro IVA Compras | **No.** Sin flag de visibilidad |
| 4 | Productos | `CrudControl<Producto>` / `Productos` | ABM con precios, stock, mínimo y activo (stock no editable en el editor) | Depósitos y lotes en *Inventario*; ventas por producto en *Reportes avanzados* | **No.** Vendedor y Almacenero dependen de él |
| 5 | Inventario | `InventarioControl` / `Inventario` | Movimientos de stock con motivo y documento | Depósitos, transferencias, ingreso de lotes y stock por depósito | **No.** Sin flag de visibilidad |
| 6 | Facturación | `FacturasControl` / `Facturacion` | Buscar/listar, nueva factura, imprimir, PDF, anular y marcar pagada | Cobro imputado a comprobante con medio de pago (`CuentaService`) | **No.** Sin flag de visibilidad |
| 7 | Compras | `ComprasControl` / `Compras` | Buscar/listar, nueva compra, marcar pagada y anular | Libro IVA Compras y asientos automáticos en *Contabilidad* | **No.** Sin flag de visibilidad |
| 8 | Cuentas | `CuentasControl` / `Cuentas` | Movimientos por cliente/proveedor con saldo y forma de pago | Cobro/pago rápido imputado, vencimientos y morosidad | **No.** *Facturación* la usa para cobrar |
| 9 | Reportes | `ReportesControl` / `Reportes` | Resumen del período, stock bajo y saldos; exportación CSV/XLSX | Reportes guardados, KPIs y ventas por producto | **No.** Sin flag de visibilidad |
| 10 | Usuarios | `UsuariosControl` / `Usuarios` | ABM de usuarios con 4 roles y contraseña hasheada | Matriz de permisos por módulo y acción en Application; cambio obligatorio de clave | **No.** Ocultarlo para todos deja sin administración de accesos |
| 11 | Configuración | `ConfiguracionControl` / `Configuracion` | Datos de empresa, IVA, símbolo monetario y días de vencimiento | Cadena de BD y migraciones, respaldos programados/restauración, certificado AFIP y modo simulado | **No.** Contiene la configuración de BD y de electrónica |
| 12 | Fact. electrónica | `ElectronicaControl` / `Facturacion` | Emisión de comprobantes con CAE simulado (aviso explícito) | Notas de crédito/débito, QR AFIP y proveedor WSFEv1 real con certificado | **No.** Comparte permiso con *Facturación*: negarlo no oculta el ítem |
| 13 | Contabilidad | `ContabilidadControl` / `Contabilidad` | Listado de asientos | Generación balanceada e idempotente; libros IVA en CSV/XLSX | **No.** Sin flag de visibilidad |
| 14 | Tesorería | `TesoreriaControl` / `Tesoreria` | Cajas e ingresos/egresos | Arqueos con diferencia, cuentas bancarias y tarjetas | **No.** Sin flag de visibilidad |
| 15 | Sucursales | `SucursalesControl` / `Sucursales` | Listado de sucursales | Sincronización HTTP con API key, subir/bajar, cancelable e idempotente | **No.** Sin flag de visibilidad |
| 16 | Reportes avanzados | `ReportesAvanzadosControl` / `Reportes` | No existe como versión simple; todo el control es avanzado | KPIs, ventas por producto, guardar/abrir/eliminar reportes y CSV | **No.** Comparte permiso con *Reportes*: negarlo no oculta el ítem |
| 17 | Sistema | `ToolStripMenuItem` (sin `Modulo` propio) | Respaldar ahora | Buscar actualizaciones desde GitHub Releases | **No.** Creado directamente, no pasa por `AgregarMenu` |
| 18 | Seguridad | `ToolStripMenuItem` (sin `Modulo` propio) | Cambiar contraseña y cerrar sesión | No tiene | **No.** Creado directamente, sin control de módulo |
| 19 | Salir | `ToolStripMenuItem` (sin `Modulo` propio) | Cerrar la aplicación | No tiene | **No.** Creado directamente, sin control de módulo |

## Conclusión operativa

1. **Hoy no se puede ocultar ningún módulo sin recompilar.** `AgregarMenu` agrega
   siempre el `ToolStripMenuItem`; el permiso se evalúa recién en el `Click` y
   muestra un MessageBox de "Acceso denegado", pero el ítem sigue visible.
2. `Sistema`, `Seguridad` y `Salir` ni siquiera pasan por el control de permisos
   del menú (sí lo tienen las acciones internas de `Sistema`).
3. Para poder decidir visibilidad por perfil hace falta un cambio pequeño y
   localizado: un flag de visibilidad (por instalación o por rol) consultado en
   `AgregarMenu` antes de `menu.Items.Add(item)`, y manejar aparte el arranque de
   `Inicio` y los menús creados directamente.
4. Ocultar módulos no quita las capacidades: los servicios siguen disponibles en
   Application. Si se quiere que un módulo opcional **no exista** para ese perfil,
   el flag debe combinarse con la matriz de `Permisos`, no sólo con la UI.

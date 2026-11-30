# Brecha entre la especificación objetivo y el sistema actual

Fecha: 2026-11-30
Método: contraste de la especificación aportada por el usuario con el código real
de `src/`, migraciones SQL, tests y documentación. Estado verificado por archivo:línea.

## Leyenda

- **OK** — implementado y verificable en código/tests.
- **PARCIAL** — existe una parte, pero falta algo de lo pedido (UI, persistencia, permiso o automatización).
- **NO** — no hay implementación en el repositorio.

## Resumen ejecutivo

94 requisitos relevados: **15 OK (16%)**, **40 PARCIAL (43%)**, **39 NO (41%)**.
Es un conteo de ítems de la especificación, no de tests ni de líneas de código.

La base transversal —la que el usuario marcó como "todo lo demás depende de esto"— es
la zona más débil: sólo 4 de 14 ítems están completos. Faltan multiempresa,
búsqueda global, contraasientos, permisos de anulación/aprobación y visor de
auditoría; y backups, auditoría, anulaciones y exportación son parciales.
**Conviene cerrar esa capa antes de sumar funcionalidad de ventas o compras**, porque
muchas de esas funciones se apoyan en ella (por ejemplo, contraasientos para
anular, `empresa_id` para multiempresa y permisos finos para aprobar).

### Bloqueantes de la base (Orden 0)

1. Multiempresa real: `empresa_id` en entidades/tablas/repositorios + selector.
2. Acciones `Anular` y `Aprobar` en `Accion` y en la matriz de `Permisos`.
3. Auditoría inmutable en BD (trigger/check) + pantalla de consulta.
4. Contraasiento contable en `Anular` de facturas y compras.
5. Búsqueda global y exportación general a Excel/PDF.
6. Flags de módulos activables (base de la decisión de visibilidad).
7. Importadores de Excel como puerta de entrada de datos.

### Orden propuesto

- **Ola 0 — base transversal:** los 7 bloqueantes de arriba; además paginación en
  servidor y prueba de carga, y job de backup fuera del `Timer` de WinForms.
- **Ola 1 — Esencial operativo:** letras A/B/C y QR impreso; remitos, presupuestos
  y pedidos convertibles; mostrador con lector; condiciones de pago; pedidos y
  recepción de compras con retenciones; toma de inventario, códigos y costeo;
  recibos, límite de crédito y antigüedad; apertura/cierre de caja y conciliación;
  plan de cuentas, cierre de períodos y asientos automáticos; stock valorizado.
- **Ola 2 — Importante:** listas de precios, vendedores/comisiones, recurrencia y
  envío de comprobantes; comparativo de proveedores y reposición sugerida;
  variantes, kits y unidades; cheques, intereses y recordatorios; conciliación
  semiautomática, flujo de fondos y liquidaciones; balance/mayor/diario;
  comparativos y reportes programados; logo/formatos y numeración por PDV.
- **Ola 3 — Avanzado:** e-commerce, controlador fiscal, series/producción,
  centros de costo, ajuste por inflación y presupuestos.

---

## 1. Base transversal

| Requisito | Estado | Evidencia | Observación |
|---|---|---|---|
| Multiusuario con roles y permisos | **OK** | `Domain/Entities/Usuario.cs:7-13`; `Application/Servicios/AuthService.cs:31-61`; `Application/Authorization/Permisos.cs:11-55`; `ServicioBase.cs:27-32`; `UI/FormPrincipal.cs:170-183` | Login, matriz rol/módulo y verificación en servicios y menú. |
| Permisos por función **ver / crear / anular / aprobar** | **NO** | `Domain/Enums.cs:50-56`; `Permisos.cs:13-41`; `FacturaService.cs:137-140` | `Accion` sólo tiene `Leer/Crear/Editar/Eliminar`. Anular se autoriza como `Eliminar`; no existe `Aprobar` como permiso. |
| Auditoría quién / qué / cuándo | **OK** | `Domain/Entities/Auditoria.cs:8-15`; `ServicioBase.cs:38-50`; `AuthService.cs:52-57`; `Migraciones/001_inicial.sql:159-170` | Entidad, helper centralizado, tabla con índice por fecha y auditoría de login. |
| Auditoría sin poder borrar | **PARCIAL** | `Auditoria.cs:5`; `IRepository.cs:15`; `RepositorioSql.cs:84-89`; `001_inicial.sql:159-170` | Inmutable por convención: el repositorio genérico expone `Eliminar`; no hay trigger ni restricción en BD. Tampoco hay endpoint de borrado. |
| Visualizar auditoría | **NO** | `UI/FormPrincipal.cs:31-50` | No hay menú ni control de auditoría en la UI. |
| Anulación lógica | **OK** | `FacturaService.cs:137-155`; `CompraService.cs:108-126`; `MovimientosHelper.cs:33-48`; `tests/ReglasNegocioTests.cs:110-144` | Cambia estado a `Anulada`, revierte movimientos con sufijo `-ANU` y devuelve stock. |
| Anulación con **contraasiento contable** | **NO** | `ContabilidadService.cs:62-93`; `Migraciones/003_integridad.sql:7-8` | Los comprobantes anulados se excluyen de `GenerarAsientos`; no se genera asiento inverso y el índice único impide duplicar origen. |
| Nunca borrado físico | **PARCIAL** | `RepositorioSql.cs:84-89`; `ClienteService.cs:48-59`; `ProductoService.cs:65-74`; `UsuarioService.cs:103-110` | Facturas y compras no se borran; clientes, productos, usuarios y reportes sí usan `DELETE` físico. |
| Backups (pg_dump/pg_restore, verificación, retención) | **OK** | `Infrastructure/Backup/RespaldadorPostgres.cs:30-86`; `BackupService.cs:27-46,116-161` | Dump `.partial`, cabecera `PGDMP`, `pg_restore --list`, restauración y retención de dumps propios. |
| Backups **automáticos** | **PARCIAL** | `UI/FormBackupProgramado.cs:9-11,51-52`; `FormPrincipal.cs:18,142-162`; `INSTALACION.md:86-90` | Configuración 1–720 h y retención, pero el disparador es un `Timer` de WinForms: sólo corre con la app abierta. |
| Restauración **probada** | **PARCIAL** | `FormRespaldos.cs:101-114`; `BackupService.cs:74-92`; `tests/DB.Check/Program.cs:327-343`; `.github/workflows/ci.yml:27-30` | La prueba real de dump/restore es condicional y manual; CI no la ejecuta. |
| Multiempresa (una instalación, varias razones sociales) | **NO** | `EmpresaConfig.cs:5-23`; `001_inicial.sql:148-174`; `ConfiguracionService.cs:13-35` | No hay `empresa_id` en entidades ni tablas; `EmpresaConfig` es única y no hay selector. |
| Búsqueda rápida en todas las pantallas | **NO** | `FormPrincipal.cs:30-50`; `FacturasControl.cs:13-15,30-31`; `ComprasControl.cs:11,25-26` | Sólo filtros puntuales (número/cliente/proveedor y fechas). No hay búsqueda global. |
| Exportar todo a Excel y PDF | **PARCIAL** | `ReportesControl.cs:31,98-116`; `ContabilidadControl.cs:43-46,84-106`; `FacturasControl.cs:20,107-120`; `Impresion/XlsxSimple.cs:8-10`; `Impresion/PdfSimple.cs:6-12` | XLSX en reportes y libros IVA; CSV en varios; PDF sólo en facturas. El resto no exporta. |

---

## 2. Ventas y facturación

| Requisito | Estado | Evidencia | Observación |
|---|---|---|---|
| Facturas A, B, C | **PARCIAL** | `Enums.cs:58-63`; `AfipWsfeFacturador.cs:270-276` | Sólo `Factura` genérica y `CbteTipo=1` (A); sin letra seleccionable ni B/C. |
| Notas de crédito y débito | **OK** | `FacturacionElectronicaService.cs:44-68`; `ElectronicaControl.cs:53-54` | Emisión con importe/motivo, IVA prorrateado y referencia al origen; AFIP usa tipos 2/3. |
| CAE real vía AFIP WSFE | **PARCIAL** | `AfipWsfeFacturador.cs:84-89,217-231`; `ServiciosApp.cs:75-78` | Proveedor firmado WSAA/WSFEv1 existe, pero por defecto `ElectronicoActivo=false` y `ElectronicoModoSimulado=true`. |
| CAE en modo simulado | **OK** | `FacturadorSimulado.cs:20-32` | CAE local con prefijo `SIM`, estado `Pendiente` y aviso de no validez ante AFIP. |
| QR del comprobante | **PARCIAL** | `FacturacionElectronicaService.cs:90-108`; `ElectronicaControl.cs:154-179` | Se genera la URL y se copia al portapapeles; no se imprime en el comprobante. |
| Configuración del modo electrónico | **OK** | `EmpresaConfig.cs:20-22`; `ConfiguracionControl.cs:15-16,53-54,158-159`; `002_v3.sql:31-34` | Flag persistido, editable y usado para elegir proveedor. |
| Remitos | **NO** | `IUnitOfWork.cs:7-29`; `001_inicial.sql:47,78` | Sin entidad, repositorio ni tabla. |
| Presupuestos | **NO** | `FormPrincipal.cs:38-39`; `IUnitOfWork.cs:7-29` | Sin módulo ni modelo. |
| Pedidos de venta convertibles en factura | **NO** | `FacturaService.cs:28-107` | Alta directa; sin documento previo. |
| Venta de mostrador con lector y ticket | **NO** | `FacturaEditor.cs:48-55`; `ImpresorFactura.cs:25` | Selección manual por ComboBox e impresión A4 paginada. |
| Condiciones de pago y vencimientos | **PARCIAL** | `Factura.cs:16-19`; `FacturaEditor.cs:34-39`; `CuentaService.cs:67-104,321-324` | `FormaPago` libre, vencimiento opcional/global; sin condiciones ni cuotas. |
| Percepciones e impuestos configurables (IVA, IIBB) | **PARCIAL** | `Producto.cs:15`; `EmpresaConfig.cs:13`; `Factura.cs:13,34` | IVA configurable por empresa/producto/ítem; sin percepciones ni IIBB. |
| Listas de precios y descuentos por cliente/rubro | **PARCIAL** | `Producto.cs:11-12`; `Factura.cs:32`; `Cliente.cs:5-13` | Precio único; descuento manual por ítem; cliente sin rubro ni listas. |
| Vendedores y comisiones | **NO** | `Enums.cs:3-9`; `Factura.cs:5-21` | `Vendedor` es sólo rol de permisos; sin vendedor en comprobantes. |
| Facturación recurrente | **NO** | `IUnitOfWork.cs:7-29`; `ServiciosApp.cs:40-65` | Sin entidad/servicio de recurrencia. |
| Envío por mail o WhatsApp | **NO** | `Cliente.cs:10`; `FacturasControl.cs:28-34,107-130` | Sólo vista previa, impresión y PDF. |
| Factura de exportación | **NO** | `AfipWsfeFacturador.cs:163-177` | `ImpOpEx=0`, `MonId=PES` fijos. |
| Monotributo | **PARCIAL** | `CrudControl.cs:105`; `FacturaService.cs:50-55` | Sólo etiqueta `CondicionIva`; el IVA se calcula igual que para RI. |
| Integración e-commerce | **NO** | `Api/Program.cs:107,160`; `Enums.cs:73-82` | API expone sólo `/api/sync/pull` y `/push`. |
| Punto de venta fiscal | **NO** | `AfipWsfeFacturador.cs:24-25,87` | Integración SOAP WSFEv1; sin controlador de impresora fiscal. |

## 3. Compras y proveedores

| Requisito | Estado | Evidencia | Observación |
|---|---|---|---|
| Pedidos de compra | **NO** | `ComprasControl.cs:23-28`; `Compra.cs:5-18` | Alta directa de compra; sin pedido previo. |
| Recepción de mercadería | **PARCIAL** | `CompraService.cs:58-65`; `MovimientosHelper.cs:51-75` | Entrada de stock automática al guardar; sin recepción separada ni diferencias. |
| Carga de facturas de proveedor | **PARCIAL** | `Compra.cs:7-17`; `CompraService.cs:39-47` | Número interno, IVA y cuenta corriente; sin número de factura del proveedor ni CAE. |
| Cuenta corriente de proveedores con vencimientos | **OK** | `CuentaService.cs:8,67-104,135-243`; `Compra.cs:16` | Saldo, vencimientos, morosidad e imputación de pagos. |
| Retenciones (ganancias, IVA, IIBB) en pagos | **NO** | `CuentaService.cs:63-65,219-243`; `Movimientos.cs:20-36` | Sólo monto y `MedioPago`; sin conceptos ni cálculo. |
| Comparación de precios entre proveedores | **NO** | `CompraEditor.cs:48-53`; `ReportesService.cs:120-145` | Precio inicial del maestro; sin histórico por proveedor. |
| Reposición sugerida según stock y ventas | **PARCIAL** | `ProductoService.cs:12-21`; `ReportesService.cs:52-55` | Listado de stock bajo; sin proyección ni sugerencia. |
| Costos actualizados automáticamente | **NO** | `CompraService.cs:58-71`; `MovimientosHelper.cs:51-75`; `ReportesService.cs:99-100` | `PrecioCompra` no se actualiza con compras; `Lote.Costo` no valora. |

## 4. Stock e inventario

| Requisito | Estado | Evidencia | Observación |
|---|---|---|---|
| Productos y servicios en una entidad con indicador de control de stock | **PARCIAL** | `Producto.cs:5-16`; `IUnitOfWork.cs:7-29` | Sólo entidad `Producto`; no hay entidad de servicio ni flag `ControlaStock`. |
| Código interno, de barras y alternativo | **PARCIAL** | `Producto.cs:7`; `001_inicial.sql:32-45` | Existe `Codigo`; faltan barcode y alternativo. |
| Movimientos con trazabilidad completa | **PARCIAL** | `Movimientos.cs:5-18`; `ServicioBase.cs:39-50`; `InventarioService.cs:161-164` | Fecha, tipo, antes/después, motivo, documento, depósito, lote, usuario y auditoría; sin `ComprobanteId` tipado ni consumo de lote. |
| Stock mínimo, máximo y alertas | **PARCIAL** | `Producto.cs:13-14`; `ProductoService.cs:12-21`; `EstiloGrilla.cs:147-155` | Mínimo, reporte de stock bajo y alerta visual; no existe máximo. |
| Ajustes con motivo y permiso | **OK** | `InventarioService.cs:23-45`; `Permisos.cs:27-38`; `Enums.cs:17-22` | Registra `Ajuste` con motivo/documento y exige `Inventario/Crear`. |
| Toma de inventario con conteo físico | **NO** | `IUnitOfWork.cs:7-29`; `ReglasNegocioTests.cs:215` | "Conteo físico" es sólo texto de motivo; sin conteo por producto/depósito ni diferencias. |
| Depósitos y transferencias | **OK** | `Operaciones.cs:5-10`; `InventarioService.cs:51-99`; `InventarioControl.cs:37-42` | Alta, transferencia con dos movimientos y stock por depósito. |
| Variantes y unidades de medida con conversión | **NO** | `Producto.cs:7-16`; `001_inicial.sql:32-45` | `Unidad` es texto libre; sin variantes ni conversiones. |
| Combos/kits | **NO** | `Factura.cs:24-35`; `IUnitOfWork.cs:7-29` | Ítems planos; sin composición ni desglose. |
| Costeo PPP o último costo configurable | **NO** | `Producto.cs:11`; `ReportesService.cs:97-100`; `EmpresaConfig.cs:5-24` | Se usa `PrecioCompra` fijo para margen; sin método de costeo. |
| Lotes y vencimientos, series, producción simple | **PARCIAL** | `Operaciones.cs:12-20`; `InventarioService.cs:112-164` | Lotes con vencimiento y costo; faltan series y producción. |

## 5. Cobranzas y cuentas corrientes

| Requisito | Estado | Evidencia | Observación |
|---|---|---|---|
| Cuenta corriente de clientes con imputación a comprobantes | **OK** | `Movimientos.cs:20-37`; `AplicacionCuenta` en `Contabilidad.cs:25-32`; `CuentaService.cs:135-244`; `CuentasControl.cs:108-140` | `RegistrarCobro` crea la aplicación, valida pendiente y marca la factura pagada. |
| Vencimientos, saldos y antigüedad de deuda | **PARCIAL** | `CuentaService.cs:22-32,67-133`; `CuentasControl.cs:154-159` | Saldo, vencimiento, `DiasAtraso` y morosidad por comprobante; sin buckets de antigüedad. |
| Recibos con todos los medios de pago | **PARCIAL** | `Enums.cs:73-82`; `CuentaService.cs:211-244` | Cobro con `MedioPago` y comprobante `CO-…`; sin entidad Recibo ni impresión. |
| Límite de crédito con bloqueo configurable | **PARCIAL** | `Cliente.cs:12`; `001_inicial.sql:17`; `FacturaService.cs:28-56` | Campo persistido; sin validación de bloqueo al facturar ni opción configurable. |
| Recordatorios automáticos de deuda | **NO** | `Cliente.cs:5-14`; `ServiciosApp.cs:16-32` | Solo email; sin servicio/job de notificaciones. |
| Cheques en cartera, depositados, rechazados, endosados | **NO** | `Enums.cs:73-82`; `IUnitOfWork.cs:7-29` | `Cheque` es sólo valor del enum `MedioPago`. |
| Intereses por mora | **NO** | `CuentaService.cs:112-133`; `Movimientos.cs:20-37` | Morosidad calcula vencidos; no calcula ni imputa intereses. |

## 6. Tesorería

| Requisito | Estado | Evidencia | Observación |
|---|---|---|---|
| Cajas con apertura, cierre y arqueo con diferencia | **PARCIAL** | `Enums.cs:84-90`; `TesoreriaService.cs:13-26,34-78` | Arqueo con diferencia y ajuste de saldo implementado; apertura/cierre sólo en enum/SQL, sin sesión de caja. |
| Bancos, movimientos y conciliación manual | **PARCIAL** | `Tesoreria.cs:35-42`; `TesoreriaService.cs:80-100`; `IUnitOfWork.cs:20-24` | ABM/listado de cuentas; sin movimientos bancarios ni conciliación. |
| Medios de pago (efectivo, transferencia, tarjeta, cheque, billeteras) | **OK** | `Enums.cs:73-82`; `002_v3.sql:99-109`; `TesoreriaService.cs:28-32` | Enum y CHECK SQL usados en caja, cuentas y facturas; billeteras como `MercadoPago`/`Otro`, sin pasarela. |
| Conciliación semiautomática importando extracto | **NO** | `TesoreriaService.cs:8-11`; `IUnitOfWork.cs:20-24` | Sin importación, matching ni entidad de conciliación. |
| Flujo de fondos proyectado | **NO** | `ReportesService.cs:17-26,80-117` | Reportes/KPIs son históricos; sin proyección. |
| Gestión de tarjetas y liquidaciones | **PARCIAL** | `Tesoreria.cs:44-51`; `TesoreriaService.cs:102-120`; `TesoreriaControl.cs:237-252` | Alta/listado y saldo; sin movimientos ni liquidaciones. |

## 7. Contabilidad (por capas)

| Requisito | Estado | Evidencia | Observación |
|---|---|---|---|
| Asientos automáticos desde cada operación | **PARCIAL** | `ContabilidadService.cs:44`; `ContabilidadControl.cs:42` | Generación por lote manual (facturas, compras, caja), idempotente por origen; las operaciones no la disparan solas. |
| Plan de cuentas con plantilla pyme | **NO** | `EmpresaConfig.cs:15`; `ContabilidadService.cs:34` | Sólo 4 nombres de cuenta configurables; no hay entidad ni plantilla. |
| Cierre de períodos | **NO** | `ContabilidadControl.cs:39`; `EmpresaConfig.cs:5` | No hay estado de período cerrado ni operación de cierre. |
| Libros IVA ventas y compras exportables | **OK** | `ContabilidadService.cs:134`; `ContabilidadControl.cs:43` | CSV y XLSX con rango de fechas. |
| Mapeo contable configurable | **PARCIAL** | `ConfiguracionControl.cs:25`; `ContabilidadService.cs:228` | Ventas/Compras/IVA/Caja configurables; Clientes/Proveedores/Ingresos/Egresos fijos en código. |
| Balance de sumas y saldos, libro mayor y diario | **NO** | `ContabilidadControl.cs:121`; `005_balance.sql:4` | Sólo listado de asientos y validación de balance en BD. |
| Exportar informes al contador | **PARCIAL** | `ContabilidadControl.cs:84`; `ReportesControl.cs:79` | Exportación manual CSV/XLSX y PDF de facturas; sin envío automático. |
| Centros de costo, ajuste por inflación, presupuestos | **NO** | `Contabilidad.cs:5`; `Enums.cs:31` | Sin entidades ni módulos. |

## 8. Reportes y control

| Requisito | Estado | Evidencia | Observación |
|---|---|---|---|
| Panel con ventas, cobros, deuda, stock crítico y caja | **PARCIAL** | `DashboardControl.cs:24` | Ventas, compras, cobros y stock bajo; deuda sólo en KPIs y caja en Tesorería. |
| Ventas por producto, cliente, vendedor y período | **PARCIAL** | `ReportesService.cs:120`; `ReportesAvanzadosControl.cs:41` | Sólo "Ventas por producto" con fechas; sin agrupación por cliente/vendedor ni comparativos. |
| Rentabilidad: margen por producto y por venta | **PARCIAL** | `ReportesService.cs:74,102` | Margen por producto y bruto global; no hay margen por factura. |
| Deudores y acreedores | **OK** | `ReportesControl.cs:24`; `CuentaService.cs:278` | Saldos de clientes/proveedores y morosidad por comprobante con fecha de corte. |
| Stock valorizado | **NO** | `ReportesService.cs:52`; `Producto.cs:11` | Hay cantidades y costo unitario, pero no se reporta el valor del stock. |
| Comparativos mes contra mes / año contra año | **NO** | `ReportesService.cs:30`; `ReportesAvanzadosControl.cs:39` | Un solo rango por consulta. |
| Reportes guardables y programables por mail | **PARCIAL** | `ReportesService.cs:148`; `ReportesAvanzadosControl.cs:37` | Guardar/abrir/eliminar/exportar CSV; sin programación ni envío. |
| Informe de impuestos para presentar | **PARCIAL** | `INSTALACION.md:62`; `README.md:85` | Libros IVA para el contador; no reemplaza una DDJJ oficial. |

## 9. Personalización

| Requisito | Estado | Evidencia | Observación |
|---|---|---|---|
| Campos personalizados en clientes, productos y comprobantes | **NO** | `Cliente.cs:5`; `Producto.cs:5`; `Factura.cs:5` | Modelos fijos, sin metadatos. |
| Datos de empresa, logo y formatos de comprobante | **PARCIAL** | `ConfiguracionControl.cs:22`; `ImpresorFactura.cs:27` | Datos editables; sin logo y diseño codificado. |
| Módulos que se activan/desactivan | **NO** | `AUDITORIA_MODULOS.md:10`; `FormPrincipal.cs:170` | El menú se agrega siempre; el permiso sólo bloquea el click. |
| Plantillas por rubro al instalar | **NO** | `instalar.ps1:19`; `EmpresaConfig.cs:5` | Sin selección de rubro ni plantillas. |
| Numeración configurable por punto de venta | **PARCIAL** | `FacturacionElectronicaService.cs:114`; `FacturaService.cs:158` | Aplica a electrónicos; facturas/compras locales numeran por año sin él. |

## 10. Calidad técnica

| Requisito | Estado | Evidencia | Observación |
|---|---|---|---|
| Claves con hash fuerte, bloqueo, sesiones, cambio obligatorio | **PARCIAL** | `PasswordHasher.cs:12`; `AuthService.cs:12,97`; `FormLogin.cs:88` | PBKDF2-SHA256, lockout, gate de clave temporal y cambio obligatorio; sesión única en memoria sin expiración. |
| Rendimiento con 100.000 productos y 5 años | **PARCIAL** | `001_inicial.sql:45`; `RepositorioSql.cs:51`; `README.md:84` | Hay índices y topes de grilla, pero `Listar()` trae tablas completas; sin paginación en servidor ni prueba de carga. |
| Migraciones con control de versión | **OK** | `MigradorEsquema.cs:24,55` | `schema_migrations` con SHA-256, transacción por migración y rechazo de reescrituras. |
| Actualizaciones sin perder datos | **PARCIAL** | `ActualizadorService.cs:104`; `INSTALACION.md:91` | Descarga a carpeta de preparación; reemplazo manual con reinicio; BD no se toca. |
| Manual de usuario y ayuda dentro del sistema | **NO** | `FormPrincipal.cs:31,105` | No hay entrada "Ayuda". |
| Importadores desde Excel / Tango | **NO** | `XlsxSimple.cs:7`; `AUDITORIA.md:103` | XLSX es sólo escritura; Tango aparece sólo como referencia. |
| Instalación en menos de un día | **PARCIAL** | `instalar.ps1:1`; `INSTALACION.md:14` | Portable y acceso directo; requiere PostgreSQL externo, configuración manual y reinicio; sin MSI ni firma. |

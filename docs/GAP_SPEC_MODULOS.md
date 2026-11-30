# Brecha entre la especificación objetivo y el sistema actual

Fecha: 2026-11-30
Método: contraste de la especificación aportada por el usuario con el código real
de `src/`, migraciones SQL, tests y documentación. Estado verificado por archivo:línea.

## Leyenda

- **OK** — implementado y verificable en código/tests.
- **PARCIAL** — existe una parte, pero falta algo de lo pedido (UI, persistencia, permiso o automatización).
- **NO** — no hay implementación en el repositorio.

## Resumen ejecutivo

94 requisitos relevados: **36 OK (38%)**, **29 PARCIAL (31%)**, **28 NO (30%)**.
Es un conteo de ítems de la especificación, no de tests ni de líneas de código.
Estado actualizado al séptimo cierre de la Ola 1: letras A/B/C, QR impreso,
condiciones de pago, el ciclo presupuesto → pedido → factura → remito, la venta
de mostrador con lector y ticket, el límite de crédito, la antigüedad de deuda,
la toma de inventario con conteo físico, las retenciones en pagos de compras y
los recibos imprimibles quedaron implementados y verificados; el detalle está en
`docs/OLA1_PROGRESO.md` y el de la base transversal en `docs/OLA0_PROGRESO.md`.

La base transversal —la que el usuario marcó como "todo lo demás depende de esto"— pasó
de 4 a 12 de 14 ítems completos. Siguen abiertos el borrado físico de algunos
maestros y la prueba automática de restauración en CI.
Las brechas restantes son funcionales (Olas 1 a 3), no de infraestructura.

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
| Permisos por función **ver / crear / anular / aprobar** | **OK** | `Domain/Enums.cs:57-65`; `Application/Authorization/Permisos.cs:48-82`; `Application/Servicios/FacturaService.cs`; `tests/GestionPymes.Tests/ReglasNegocioTests.cs` | `Accion` incluye `Anular` y `Aprobar`; anular una factura pagada exige `Aprobar`, reservado a `Administrador`. |
| Auditoría quién / qué / cuándo | **OK** | `Domain/Entities/Auditoria.cs:8-15`; `ServicioBase.cs:38-50`; `AuthService.cs:52-57`; `Migraciones/001_inicial.sql:159-170` | Entidad, helper centralizado, tabla con índice por fecha y auditoría de login. |
| Auditoría sin poder borrar | **OK** | `Infrastructure/Migraciones/007_auditoria_inmutable.sql`; `Application/Servicios/AuditoriaService.cs`; `tests/GestionPymes.DB.Check/Program.cs` | Trigger de BD que rechaza UPDATE/DELETE y repositorio de sólo lectura en memoria; las pruebas lo verifican. |
| Visualizar auditoría | **OK** | `UI/AuditoriaControl.cs`; `UI/FormPrincipal.cs`; `Application/Authorization/Permisos.cs` | Menú *Auditoría* con permiso propio (`Modulo.Auditoria`), filtros y exportación CSV. |
| Anulación lógica | **OK** | `FacturaService.cs:137-155`; `CompraService.cs:108-126`; `MovimientosHelper.cs:33-48`; `tests/ReglasNegocioTests.cs:110-144` | Cambia estado a `Anulada`, revierte movimientos con sufijo `-ANU` y devuelve stock. |
| Anulación con **contraasiento contable** | **OK** | `Application/Servicios/ContabilidadService.cs`; `Application/Servicios/FacturaService.cs`; `tests/GestionPymes.Tests/ReglasNegocioTests.cs` | Al anular un comprobante contabilizado se genera el asiento inverso con origen `Anulación …`, en la misma transacción y sin duplicados. |
| Nunca borrado físico | **PARCIAL** | `RepositorioSql.cs:84-89`; `ClienteService.cs:48-59`; `ProductoService.cs:65-74`; `UsuarioService.cs:103-110` | Facturas y compras no se borran; clientes, productos, usuarios y reportes sí usan `DELETE` físico. |
| Backups (pg_dump/pg_restore, verificación, retención) | **OK** | `Infrastructure/Backup/RespaldadorPostgres.cs:30-86`; `BackupService.cs:27-46,116-161` | Dump `.partial`, cabecera `PGDMP`, `pg_restore --list`, restauración y retención de dumps propios. |
| Backups **automáticos** | **OK** | `src/GestionPymes.Programador/Program.cs`; `docs/BACKUP_PROGRAMADO.md`; `Application/Servicios/BackupService.cs` | Job de consola para Task Scheduler/cron; respeta frecuencia y retención, funciona con la UI cerrada. El `Timer` de WinForms fue retirado. |
| Restauración **probada** | **PARCIAL** | `FormRespaldos.cs:101-114`; `BackupService.cs:74-92`; `tests/DB.Check/Program.cs:327-343`; `.github/workflows/ci.yml:27-30` | La prueba real de dump/restore es condicional y manual; CI no la ejecuta. |
| Multiempresa (una instalación, varias razones sociales) | **OK** | `Domain/Common/ContextoEmpresa.cs`; `Infrastructure/Migraciones/009_multiempresa.sql`; `UI/FormLogin.cs`; `UI/EmpresasControl.cs`; `tests/GestionPymes.Tests/MultiempresaTests.cs` | `empresa_id` en 24 tablas, contexto por sesión, selector en login y menú *Empresas*; migración no destructiva, datos previos en empresa 1. |
| Búsqueda rápida en todas las pantallas | **OK** | `Application/Servicios/BusquedaGlobalService.cs`; `UI/BusquedaGlobalControl.cs`; `UI/FormPrincipal.cs` | Menú *Buscar*: clientes, proveedores, productos, facturas, compras, asientos y usuarios, filtrados por permiso y empresa. |
| Exportar todo a Excel y PDF | **OK** | `Application/Servicios/ExportacionService.cs`; `UI/ExportacionControl.cs`; `UI/Impresion/XlsxSimple.cs`; `UI/Impresion/PdfSimple.cs` | Menú *Exportar* con 11 módulos, vista previa y salida CSV/XLSX/PDF; el permiso se comprueba por módulo de origen. |

---

## 2. Ventas y facturación

| Requisito | Estado | Evidencia | Observación |
|---|---|---|---|
| Facturas A, B, C | **OK** | `Domain/Enums.cs`; `Domain/ReglasFacturacion.cs`; `Factura.cs:19`; `FacturacionElectronicaService.cs`; `AfipWsfeFacturador.cs`; `tests/GestionPymes.Tests/FacturacionOla1Tests.cs` | Letra derivada de `Cliente.CondicionIva` (RI→A, monotributo/no inscripto→B, consumidor final→C); códigos AFIP 1/6/11 y migración 011 aditiva. Numeración legacy `2026-0001` conservada. |
| Notas de crédito y débito | **OK** | `FacturacionElectronicaService.cs:44-68`; `ElectronicaControl.cs:53-54` | Emisión con importe/motivo, IVA prorrateado y referencia al origen; AFIP usa tipos 2/3. |
| CAE real vía AFIP WSFE | **PARCIAL** | `AfipWsfeFacturador.cs:84-89,217-231`; `ServiciosApp.cs:75-78` | Proveedor firmado WSAA/WSFEv1 existe, pero por defecto `ElectronicoActivo=false` y `ElectronicoModoSimulado=true`. |
| CAE en modo simulado | **OK** | `FacturadorSimulado.cs:20-32` | CAE local con prefijo `SIM`, estado `Pendiente` y aviso de no validez ante AFIP. |
| QR del comprobante | **OK** | `UI/Impresion/QrComprobante.cs`; `UI/Impresion/ImpresorFactura.cs`; `UI/Impresion/PdfSimple.cs`; `UI/FacturasControl.cs` | Matriz de módulos dibujada con rectángulos en PDF y con `Graphics` en impresión; sin imágenes binarias incrustadas. El QR se busca por `FacturaId`. |
| Configuración del modo electrónico | **OK** | `EmpresaConfig.cs:20-22`; `ConfiguracionControl.cs:15-16,53-54,158-159`; `002_v3.sql:31-34` | Flag persistido, editable y usado para elegir proveedor. |
| Remitos | **OK** | `Domain/Entities/DocumentoComercial.cs`; `Application/Servicios/DocumentosService.cs`; `Infrastructure/Migraciones/012_documentos_comerciales.sql`; `UI/DocumentosControl.cs` | Se generan desde una factura, copian sus ítems y no vuelven a descontar stock; idempotentes por `FacturaId`. |
| Presupuestos | **OK** | `Domain/Entities/DocumentoComercial.cs`; `UI/DocumentoEditor.cs`; `UI/FormPrincipal.cs` | Alta con ítems, condición de pago y vencimiento; aceptar genera un pedido con `OrigenId` sin mover stock. |
| Pedidos de venta convertibles en factura | **OK** | `Application/Servicios/DocumentosService.cs`; `tests/GestionPymes.Tests/DocumentosComercialesTests.cs` | `Facturar` delega en `FacturaService`: stock, cuenta, letra y asiento se registran una sola vez; bloquea la doble facturación. |
| Venta de mostrador con lector y ticket | **OK** | `Application/Servicios/MostradorService.cs`; `Application/Servicios/ReglasTicket.cs`; `UI/MostradorControl.cs`; `UI/Impresion/ImpresorTicket.cs` | Lector por código + Enter o selección manual; venta de contado a Consumidor Final con factura C, stock del maestro y ticket PDF de 80 mm. Sin permiso de Clientes para el vendedor. |
| Condiciones de pago y vencimientos | **OK** | `Domain/ReglasFacturacion.cs`; `Factura.cs:20`; `FacturaEditor.cs`; `FacturaService.cs:41-55`; `Infrastructure/Migraciones/011_facturacion_ola1.sql` | Catálogo Contado/30/60/90 días con `Vencimiento` calculado; una fecha explícita siempre gana. Sin cuotas parciales. |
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
| Retenciones (ganancias, IVA, IIBB) en pagos | **OK** | `Domain/ReglasRetenciones.cs`; `Application/Servicios/CompraService.cs`; `UI/ComprasControl.cs`; `tests/GestionPymes.Tests/RetencionesTests.cs` | Alícuota configurable por operación, bases distintas por concepto, asientos separados con comprobante `-RET`, reversión al anular y pago desde la UI. Sin tablas ni columnas nuevas. |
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
| Toma de inventario con conteo físico | **OK** | `Application/Servicios/InventarioService.cs`; `UI/TomaInventarioControl.cs`; `tests/GestionPymes.Tests/TomaInventarioTests.cs` | Conteo por producto y depósito con diferencias, ajustes en una sola transacción y corrección del stock global. Repetir el conteo no genera movimientos nuevos; exige `Inventario/Crear`. |
| Depósitos y transferencias | **OK** | `Operaciones.cs:5-10`; `InventarioService.cs:51-99`; `InventarioControl.cs:37-42` | Alta, transferencia con dos movimientos y stock por depósito. |
| Variantes y unidades de medida con conversión | **NO** | `Producto.cs:7-16`; `001_inicial.sql:32-45` | `Unidad` es texto libre; sin variantes ni conversiones. |
| Combos/kits | **NO** | `Factura.cs:24-35`; `IUnitOfWork.cs:7-29` | Ítems planos; sin composición ni desglose. |
| Costeo PPP o último costo configurable | **NO** | `Producto.cs:11`; `ReportesService.cs:97-100`; `EmpresaConfig.cs:5-24` | Se usa `PrecioCompra` fijo para margen; sin método de costeo. |
| Lotes y vencimientos, series, producción simple | **PARCIAL** | `Operaciones.cs:12-20`; `InventarioService.cs:112-164` | Lotes con vencimiento y costo; faltan series y producción. |

## 5. Cobranzas y cuentas corrientes

| Requisito | Estado | Evidencia | Observación |
|---|---|---|---|
| Cuenta corriente de clientes con imputación a comprobantes | **OK** | `Movimientos.cs:20-37`; `AplicacionCuenta` en `Contabilidad.cs:25-32`; `CuentaService.cs:135-244`; `CuentasControl.cs:108-140` | `RegistrarCobro` crea la aplicación, valida pendiente y marca la factura pagada. |
| Vencimientos, saldos y antigüedad de deuda | **OK** | `CuentaService.cs`; `UI/CuentasControl.cs`; `tests/GestionPymes.Tests/CobranzasTests.cs` | Saldo, vencimiento, morosidad y buckets Corriente/30/60/90/+90 por cliente o proveedor, con fecha de corte y filtro por entidad. |
| Recibos con todos los medios de pago | **OK** | `Application/Servicios/ReglasRecibo.cs`; `CuentaService.cs`; `UI/Impresion/ImpresorRecibo.cs`; `UI/CuentasControl.cs`; `tests/GestionPymes.Tests/RecibosTests.cs` | Recibo generado desde el movimiento de cobro/pago, con todos los medios de pago, impresión en 80 mm y PDF. Sin entidad Recibo ni tabla nueva: las líneas son reglas puras. |
| Límite de crédito con bloqueo configurable | **OK** | `Cliente.cs:12`; `FacturaService.cs`; `tests/GestionPymes.Tests/CobranzasTests.cs` | `LimiteCredito > 0` bloquea la factura cuando saldo + total exceden el tope; `0` conserva el comportamiento histórico sin límite. Configurable por cliente en alta/edición, importación y sincronización. |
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
| Módulos que se activan/desactivan | **OK** | `Application/Authorization/Permisos.cs`; `Infrastructure/Migraciones/008_modulos_activos.sql`; `UI/FormPrincipal.cs`; `Application/Servicios/ConfiguracionService.cs` | `EmpresaConfig.ModulosActivos` persiste la selección; vacía = todos activos; núcleo no desactivable; el menú se oculta y los servicios se bloquean. |
| Plantillas por rubro al instalar | **NO** | `instalar.ps1:19`; `EmpresaConfig.cs:5` | Sin selección de rubro ni plantillas. |
| Numeración configurable por punto de venta | **PARCIAL** | `FacturacionElectronicaService.cs:114`; `FacturaService.cs:158` | Aplica a electrónicos; facturas/compras locales numeran por año sin él. |

## 10. Calidad técnica

| Requisito | Estado | Evidencia | Observación |
|---|---|---|---|
| Claves con hash fuerte, bloqueo, sesiones, cambio obligatorio | **PARCIAL** | `PasswordHasher.cs:12`; `AuthService.cs:12,97`; `FormLogin.cs:88` | PBKDF2-SHA256, lockout, gate de clave temporal y cambio obligatorio; sesión única en memoria sin expiración. |
| Rendimiento con 100.000 productos y 5 años | **PARCIAL** | `Domain/Repositories/Pagina.cs`; `Infrastructure/Persistencia/RepositorioSql.cs`; `Api/Program.cs`; `tests/GestionPymes.Tests/PaginacionTests.cs` | Paginación `LIMIT/OFFSET` en BD, endpoint `/api/productos` y prueba de carga con 100.000 productos. Las grillas de escritorio todavía cargan listas completas. |
| Migraciones con control de versión | **OK** | `MigradorEsquema.cs:24,55` | `schema_migrations` con SHA-256, transacción por migración y rechazo de reescrituras. |
| Actualizaciones sin perder datos | **PARCIAL** | `ActualizadorService.cs:104`; `INSTALACION.md:91` | Descarga a carpeta de preparación; reemplazo manual con reinicio; BD no se toca. |
| Manual de usuario y ayuda dentro del sistema | **NO** | `FormPrincipal.cs:31,105` | No hay entrada "Ayuda". |
| Importadores desde Excel / Tango | **PARCIAL** | `Application/Servicios/ImportacionService.cs`; `UI/ImportacionControl.cs`; `tests/GestionPymes.Tests/ImportacionTests.cs` | CSV y XLSX de clientes, proveedores y productos con validación por servicios; falta el formato propietario de Tango. |
| Instalación en menos de un día | **PARCIAL** | `instalar.ps1:1`; `INSTALACION.md:14` | Portable y acceso directo; requiere PostgreSQL externo, configuración manual y reinicio; sin MSI ni firma. |

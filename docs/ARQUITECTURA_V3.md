# Contrato v3 — extensiones funcionales

Este documento fija las firmas que deben respetar todas las piezas. Es la fuente de verdad
para servicios, UI, API y tests.

## Entidades nuevas (`GestionPymes.Domain.Entities`)

```csharp
public enum TipoComprobanteFE { Factura, NotaCredito, NotaDebito }
public enum EstadoElectronico { NoRequerido, Pendiente, Aprobado, Rechazado }
public enum MedioPago { Efectivo, Transferencia, TarjetaCredito, TarjetaDebito, Cheque, MercadoPago, Otro }
public enum TipoMovimientoCaja { Apertura, Ingreso, Egreso, Arqueo, Cierre }

public sealed class ComprobanteElectronico : Entity {
  public TipoComprobanteFE Tipo; public int? FacturaId; public int? ComprobanteOrigenId;
  public int PuntoVenta; public long Numero; public DateTime Fecha;
  public string DocumentoCliente; public string CuitCliente; public string RazonSocialCliente;
  public decimal Importe; public decimal TotalIva;
  public string? CAE; public DateTime? CAEFchVto; public string? QR;
  public EstadoElectronico Estado; public string Motivo;
  public string RequestJson; public string ResponseJson;
}

public sealed class Asiento : Entity {
  public DateTime Fecha; public string Numero; public string Concepto;
  public string Origen; public int OrigenId; public List<AsientoItem> Items;
}
public sealed class AsientoItem : Entity {
  public int AsientoId; public string Cuenta; public decimal Debito; public decimal Credito;
}

public sealed class AplicacionCuenta : Entity {
  public int MovimientoId; public string TipoComprobante; public int ComprobanteId;
  public decimal Monto; public DateTime Fecha;
}

public sealed class Caja : Entity { public string Nombre; public decimal Saldo; public bool Activo; }
public sealed class MovimientoCaja : Entity {
  public int CajaId; public DateTime Fecha; public TipoMovimientoCaja Tipo; public decimal Monto;
  public MedioPago Medio; public string Concepto; public string Comprobante; public int? UsuarioId;
}
public sealed class ArqueoCaja : Entity {
  public int CajaId; public DateTime Fecha; public decimal SaldoSistema; public decimal SaldoFisico;
  public decimal Diferencia; public string Observaciones; public int? UsuarioId;
}
public sealed class CuentaBancaria : Entity {
  public string Nombre; public string Banco; public string Numero; public decimal Saldo; public bool Activo;
}
public sealed class Tarjeta : Entity {
  public string Nombre; public string Marca; public MedioPago Medio; public decimal Saldo; public bool Activo;
}

public sealed class Deposito : Entity { public string Codigo; public string Nombre; public bool Activo; }
public sealed class Lote : Entity {
  public int ProductoId; public int DepositoId; public string Codigo; public DateTime? Vencimiento;
  public decimal Cantidad; public decimal Costo;
}

public sealed class Sucursal : Entity {
  public string Codigo; public string Nombre; public bool Activo; public DateTime? UltimaSincronizacion;
}
public sealed class ConfiguracionBackup : Entity {
  public bool Activo; public int FrecuenciaHoras; public string Destino; public int Retencion;
  public DateTime? UltimoBackup; public string? UltimoResultado;
}
public sealed class ReporteGuardado : Entity {
  public string Nombre; public Modulo Modulo; public string FiltrosJson; public int? UsuarioId; public DateTime Creado;
}
```

## Campos agregados a entidades existentes

- `Factura`: `DateTime? Vencimiento`, `MedioPago MedioPago`, `EstadoElectronico Electronico`.
- `Compra`: `DateTime? Vencimiento`, `MedioPago MedioPago`.
- `MovimientoCuenta`: `string TipoComprobante`, `int? ComprobanteId`, `DateTime? Vencimiento`,
  `MedioPago MedioPago`, `decimal Aplicado`.
- `MovimientoStock`: `int DepositoId`, `int? LoteId`.
- `EmpresaConfig`: `int PuntoVenta`, `string CuentaVentas`, `string CuentaCompras`,
  `string CuentaIva`, `string CuentaCaja`, `int DiasVencimiento`, `bool ElectronicoActivo`,
  `bool ElectronicoModoSimulado`, `string CertificadoPath`, `string CuitFacturador`.

## Repositorios (`IUnitOfWork`)

Se agregan propiedades con el mismo nombre plural:
`ComprobantesFE`, `Asientos`, `AplicacionesCuenta`, `Cajas`, `MovimientosCaja`,
`ArqueosCaja`, `CuentasBancarias`, `Tarjetas`, `Depositos`, `Lotes`, `Sucursales`,
`ConfiguracionesBackup`, `ReportesGuardados`.

Todos son `IRepository<T>` y deben estar implementados en `UnidadDeTrabajoMemoria`
(snapshot JSON) y `PostgresUnitOfWork` (tablas SQL con `RepositorioSql<T>`).

## Servicios de Application (`GestionPymes.Application.Servicios`)

Todos derivan de `ServicioBase` y comprueban permisos con `Autorizar(Modulo, Accion)`.
Devuelven `Result` para operaciones que pueden fallar.

```csharp
interface IFacturadorElectronico {   // Application.Abstractions
  Result Emitir(ComprobanteElectronico comprobante, EmpresaConfig empresa);
}

FacturacionElectronicaService:
  Result EmitirFactura(int facturaId);
  Result EmitirNota(int facturaId, TipoComprobanteFE tipo, decimal importe, string motivo);
  IReadOnlyList<ComprobanteElectronico> Listar();
  static string GenerarQr(ComprobanteElectronico c); // URL AFIP + base64 JSON

ContabilidadService:
  Result GenerarAsientos(DateTime desde, DateTime hasta);
  IReadOnlyList<Asiento> Listar();
  IReadOnlyList<LibroIvaFila> LibroIvaVentas(DateTime desde, DateTime hasta);
  IReadOnlyList<LibroIvaFila> LibroIvaCompras(DateTime desde, DateTime hasta);

CuentaService (extendido):
  Result RegistrarCobro(int clienteId, decimal monto, MedioPago medio, string concepto,
      IReadOnlyList<(int facturaId, decimal monto)> aplicaciones);
  decimal Pendiente(TipoCuenta tipo, int comprobanteId);
  IReadOnlyList<Vencimiento> Vencimientos(TipoCuenta tipo, DateTime? hasta = null);
  IReadOnlyList<Morosidad> Morosidad(DateTime? hasta = null);

TesoreriaService:
  Result CrearCaja(string nombre); Result Ingresar(int cajaId, decimal monto, MedioPago medio, string concepto);
  Result Egresar(int cajaId, decimal monto, MedioPago medio, string concepto);
  Result RegistrarArqueo(int cajaId, decimal saldoFisico, string observaciones); // ajusta Caja.Saldo
  IReadOnlyList<MovimientoCaja> Movimientos(int? cajaId);
  IReadOnlyList<ArqueoCaja> Arqueos(int? cajaId = null);
  IReadOnlyList<CuentaBancaria> CuentasBancarias(); IReadOnlyList<Tarjeta> Tarjetas();

InventarioService (extendido):
  Result Transferir(int productoId, int desdeId, int hastaId, decimal cantidad, string motivo);
  Result IngresarLote(int productoId, int depositoId, string codigo, decimal cantidad, decimal costo, DateTime? vencimiento);
  IReadOnlyList<Deposito> Depositos(); IReadOnlyList<Lote> Lotes(int? productoId);
  IReadOnlyList<StockDeposito> StockPorDeposito(int productoId);

SincronizacionService:
  Result Subir(string apiUrl, string apiKey, string sucursalCodigo);
  Result Bajar(string apiUrl, string apiKey, string sucursalCodigo);
  Task<Result> SubirAsync(string apiUrl, string apiKey, string sucursalCodigo, CancellationToken cancelacion = default);
  Task<Result> BajarAsync(string apiUrl, string apiKey, string sucursalCodigo, CancellationToken cancelacion = default);

BackupService:
  Result Ejecutar(string cadenaConexion);   // usa IRespaldador (Application.Abstractions)
  Result Restaurar(string archivo, string cadenaConexion);
  IReadOnlyList<ConfiguracionBackup> Configuraciones();

ActualizadorService:
  Task<Version? > VersionDisponible(string repositorio); // GitHub releases
  Task<string?> Descargar(string repositorio, string destino);

ReportesService:
  Result EliminarReporte(int id); IReadOnlyList<ReporteGuardado> ReportesGuardados();
```

Regla transversal documentada (SEC-06): `FacturaService` y `CompraService` escriben
movimientos de `Cuentas` y de `Inventario` como parte de la misma operación de
negocio. No se exige permiso adicional del módulo destino para esa escritura
automática, pero sí para leer o registrar movimientos desde los servicios de
`Cuentas`/`Inventario`. Las API públicas de esos módulos sí verifican `Accion.Leer`.

## Módulos y permisos nuevos

`Modulo.Contabilidad`, `Modulo.Tesoreria`, `Modulo.Sucursales`, `Modulo.Actualizaciones`.
Todos los roles `Administrador` tienen acceso completo; `Consulta` sólo lectura.
`Vendedor` puede Leer/Crear en `Tesoreria` y `Contabilidad` sólo Leer.

## API central

Proyecto `GestionPymes.Api` (ASP.NET Core minimal API, puerto 5080):
- `GET /api/sync/pull?sucursal=X&desde=YYYY-MM-DD&tipo=N` → lista de entidades cambiadas.
- `POST /api/sync/push` → aplica entidades con idempotencia por `Id`.
- Cabecera `X-Api-Key` validada contra `GESTIONPYMES_API_KEY`.
- Usa `PostgresUnitOfWork` contra `GESTIONPYMES_DB`.

## Límites honestos

- El proveedor AFIP real (`AfipWsfeFacturador`) requiere certificado X.509 y CUIT con
  permisos de WSFE; sin eso se usa `FacturadorSimulado`, que deja CAE ficticio y estado
  `Pendiente`. La UI debe mostrar claramente el modo.
- Multi-sucursal implementa sincronización **completa** con idempotencia por clave
  natural; `desde` no filtra y no resuelve conflictos de edición simultánea.
- Auto-update descarga y prepara los archivos; la sustitución del EXE en ejecución
  requiere reinicio manual o un script externo.
- Los book de IVA son exportables a CSV/XLSX para el contador; no presentan DDJJ AFIP.

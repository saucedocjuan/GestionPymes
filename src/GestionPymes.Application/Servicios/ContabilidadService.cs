using System.Globalization;
using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

/// <summary>Generación de asientos contables y libros de IVA a partir de los comprobantes.</summary>
public sealed class ContabilidadService : ServicioBase
{
    private const string OrigenFactura = "Factura";
    private const string OrigenCompra = "Compra";
    private const string OrigenCaja = "Caja";
    private const string OrigenAnulacionFactura = "Anulación Factura";
    private const string OrigenAnulacionCompra = "Anulación Compra";

    private static readonly object CandadoNumeracion = new();

    public ContabilidadService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj) : base(uow, usuario, reloj) { }

    /// <summary>Fila exportable de un libro de IVA (ventas o compras).</summary>
    public sealed record LibroIvaFila(
        DateTime Fecha,
        string TipoComprobante,
        string Numero,
        string Documento,
        string RazonSocial,
        decimal Neto,
        decimal Iva,
        decimal Total)
    {
        public LibroIvaFila() : this(default, string.Empty, string.Empty, string.Empty, string.Empty, 0m, 0m, 0m) { }
    }

    private sealed record Cuentas(
        string Ventas,
        string Compras,
        string Iva,
        string Caja,
        string Clientes,
        string Proveedores,
        string Ingresos,
        string Egresos);

    public Result GenerarAsientos(DateTime desde, DateTime hasta)
    {
        var autorizacion = Autorizar(Modulo.Contabilidad, Accion.Crear);
        if (!autorizacion) return autorizacion;
        if (desde.Date > hasta.Date) return Result.Fallo("El rango de fechas es inválido.");

        var cuentas = ObtenerCuentas();

        lock (CandadoNumeracion)
        {
            UoW.BloquearNumeracion("asientos");
            try
            {
                // Leer los existentes DENTRO del lock evita que dos transacciones
                // con el mismo snapshot generen el mismo par (origen, origen_id) (ARQ-01).
                var existentes = new HashSet<(string Origen, int OrigenId)>(
                    UoW.Asientos.Listar().Select(a => (a.Origen, a.OrigenId)));

                foreach (var factura in UoW.Facturas.Listar()
                    .Where(f => EnRango(f.Fecha, desde, hasta) && f.Estado != EstadoComprobante.Anulada)
                    .OrderBy(f => f.Fecha).ThenBy(f => f.Id))
                {
                    if (factura.Total <= 0m || !existentes.Add((OrigenFactura, factura.Id))) continue;

                    decimal iva = R2(factura.TotalIva);
                    decimal neto = R2(factura.Total - iva);
                    string cuentaDebe = factura.Estado == EstadoComprobante.Pagada ? cuentas.Caja : cuentas.Clientes;
                    var asiento = CrearAsiento(factura.Fecha, OrigenFactura, factura.Id,
                        "Factura N° " + factura.Numero + " · " + factura.ClienteNombre,
                        (cuentaDebe, neto + iva, 0m),
                        (cuentas.Ventas, 0m, neto),
                        (cuentas.Iva, 0m, iva));
                    Agregar(asiento);
                }

                foreach (var compra in UoW.Compras.Listar()
                    .Where(c => EnRango(c.Fecha, desde, hasta) && c.Estado != EstadoComprobante.Anulada)
                    .OrderBy(c => c.Fecha).ThenBy(c => c.Id))
                {
                    if (compra.Total <= 0m || !existentes.Add((OrigenCompra, compra.Id))) continue;

                    decimal iva = R2(compra.TotalIva);
                    decimal neto = R2(compra.Total - iva);
                    var asiento = CrearAsiento(compra.Fecha, OrigenCompra, compra.Id,
                        "Compra N° " + compra.Numero + " · " + compra.ProveedorNombre,
                        (cuentas.Compras, neto, 0m),
                        (cuentas.Iva, iva, 0m),
                        (cuentas.Proveedores, 0m, neto + iva));
                    Agregar(asiento);
                }

                foreach (var movimiento in UoW.MovimientosCaja.Listar()
                    .Where(m => EnRango(m.Fecha, desde, hasta))
                    .OrderBy(m => m.Fecha).ThenBy(m => m.Id))
                {
                    decimal monto = R2(movimiento.Monto);
                    if (monto == 0m || !existentes.Add((OrigenCaja, movimiento.Id))) continue;

                    // ARQ-05: el ajuste de arqueo puede ser negativo (faltante).
                    bool ingreso = movimiento.Tipo is TipoMovimientoCaja.Apertura
                        or TipoMovimientoCaja.Ingreso
                        || (movimiento.Tipo == TipoMovimientoCaja.Arqueo && monto > 0m);
                    monto = Math.Abs(monto);
                    string concepto = "Caja · " + movimiento.Tipo + " · " + movimiento.Concepto;
                    var asiento = ingreso
                        ? CrearAsiento(movimiento.Fecha, OrigenCaja, movimiento.Id, concepto,
                            (cuentas.Caja, monto, 0m), (cuentas.Ingresos, 0m, monto))
                        : CrearAsiento(movimiento.Fecha, OrigenCaja, movimiento.Id, concepto,
                            (cuentas.Egresos, monto, 0m), (cuentas.Caja, 0m, monto));
                    Agregar(asiento);
                }

                UoW.GuardarCambios();
                return Result.Ok();
            }
            catch (InvalidOperationException ex)
            {
                UoW.DescartarCambios();
                return Result.Fallo(ex.Message);
            }
        }
    }

    /// <summary>
    /// Contraasiento de una anulación. Invierte las cuentas del asiento original
    /// si éste existe; no crea nada si el comprobante nunca fue contabilizado.
    /// Se llama desde Anular dentro de la misma transacción, por eso no hace
    /// GuardarCambios: lo hace la operación que lo invoca.
    /// </summary>
    public Result RevertirFactura(int facturaId, string numero) =>
        Revertir(OrigenFactura, OrigenAnulacionFactura, facturaId, "factura", numero);

    public Result RevertirCompra(int compraId, string numero) =>
        Revertir(OrigenCompra, OrigenAnulacionCompra, compraId, "compra", numero);

    private Result Revertir(string origen, string origenReversion, int origenId, string tipo, string numero)
    {
        var asientos = UoW.Asientos.Listar();
        if (asientos.Any(a => a.Origen == origenReversion && a.OrigenId == origenId)) return Result.Ok();

        var original = asientos.FirstOrDefault(a => a.Origen == origen && a.OrigenId == origenId);
        if (original == null || original.Items.Count == 0) return Result.Ok();

        var invertidos = original.Items
            .Select(i => (i.Cuenta, Debito: i.Credito, Credito: i.Debito))
            .ToArray();

        lock (CandadoNumeracion)
        {
            UoW.BloquearNumeracion("asientos");
            try
            {
                // Segunda comprobación dentro del lock: dos anulaciones concurrentes
                // no deben generar dos contraasientos del mismo comprobante.
                if (UoW.Asientos.Listar().Any(a => a.Origen == origenReversion && a.OrigenId == origenId))
                    return Result.Ok();

                var asiento = CrearAsiento(Reloj.Ahora, origenReversion, origenId,
                    $"Contraasiento por anulación de {tipo} N° {numero}", invertidos);
                Agregar(asiento);
                return Result.Ok();
            }
            catch (InvalidOperationException ex)
            {
                UoW.DescartarCambios();
                return Result.Fallo(ex.Message);
            }
        }
    }

    public IReadOnlyList<Asiento> Listar()
    {
        var autorizacion = Autorizar(Modulo.Contabilidad, Accion.Leer);
        if (!autorizacion) return Array.Empty<Asiento>();
        return UoW.Asientos.Listar().OrderByDescending(a => a.Fecha).ThenByDescending(a => a.Id).ToList();
    }

    public IReadOnlyList<LibroIvaFila> LibroIvaVentas(DateTime desde, DateTime hasta)
    {
        var autorizacion = Autorizar(Modulo.Contabilidad, Accion.Leer);
        if (!autorizacion || desde.Date > hasta.Date) return Array.Empty<LibroIvaFila>();

        return UoW.Facturas.Listar()
            .Where(f => EnRango(f.Fecha, desde, hasta) && f.Estado != EstadoComprobante.Anulada)
            .OrderBy(f => f.Fecha).ThenBy(f => f.Id)
            .Select(f =>
            {
                var cliente = UoW.Clientes.Obtener(f.ClienteId);
                string razon = cliente?.RazonSocial ?? string.Empty;
                if (string.IsNullOrWhiteSpace(razon)) razon = f.ClienteNombre;
                return new LibroIvaFila(
                    f.Fecha.Date, OrigenFactura, f.Numero, cliente?.Documento ?? string.Empty, razon,
                    R2(f.Subtotal), R2(f.TotalIva), R2(f.Total));
            }).ToList();
    }

    public IReadOnlyList<LibroIvaFila> LibroIvaCompras(DateTime desde, DateTime hasta)
    {
        var autorizacion = Autorizar(Modulo.Contabilidad, Accion.Leer);
        if (!autorizacion || desde.Date > hasta.Date) return Array.Empty<LibroIvaFila>();

        return UoW.Compras.Listar()
            .Where(c => EnRango(c.Fecha, desde, hasta) && c.Estado != EstadoComprobante.Anulada)
            .OrderBy(c => c.Fecha).ThenBy(c => c.Id)
            .Select(c =>
            {
                var proveedor = UoW.Proveedores.Obtener(c.ProveedorId);
                string razon = proveedor?.RazonSocial ?? string.Empty;
                if (string.IsNullOrWhiteSpace(razon)) razon = c.ProveedorNombre;
                return new LibroIvaFila(
                    c.Fecha.Date, OrigenCompra, c.Numero, proveedor?.Documento ?? string.Empty, razon,
                    R2(c.Subtotal), R2(c.TotalIva), R2(c.Total));
            }).ToList();
    }

    private void Agregar(Asiento asiento)
    {
        UoW.Asientos.Agregar(asiento);
        foreach (var item in asiento.Items) item.AsientoId = asiento.Id;
        UoW.Asientos.Actualizar(asiento); // conserva los AsientoId en el repositorio
        Auditar(Modulo.Contabilidad, Accion.Crear, "Asiento", asiento.Id,
            asiento.Numero + " · " + asiento.Concepto);
    }

    private Asiento CrearAsiento(DateTime fecha, string origen, int origenId, string concepto,
        params (string Cuenta, decimal Debito, decimal Credito)[] items)
    {
        var asiento = new Asiento
        {
            Fecha = fecha.Date,
            Numero = SiguienteNumero(fecha),
            Concepto = concepto.Length <= 200 ? concepto : concepto[..200],
            Origen = origen,
            OrigenId = origenId
        };

        foreach (var item in items)
        {
            decimal debito = R2(item.Debito);
            decimal credito = R2(item.Credito);
            if (debito == 0m && credito == 0m) continue;
            asiento.Items.Add(new AsientoItem
            {
                Cuenta = item.Cuenta,
                Debito = Math.Max(0m, debito),
                Credito = Math.Max(0m, credito)
            });
        }

        // ARQ-06: la regla de negocio deja de ser una convención y se valida
        // antes de persistir; la migración 005 la replica en PostgreSQL.
        if (!asiento.Balanceado)
            throw new InvalidOperationException(
                $"El asiento {asiento.Numero} no está balanceado: " +
                $"débito {asiento.Items.Sum(i => i.Debito).ToString("C2")}, " +
                $"crédito {asiento.Items.Sum(i => i.Credito).ToString("C2")}.");
        return asiento;
    }

    private string SiguienteNumero(DateTime fecha)
    {
        string prefijo = "AS-" + fecha.ToString("yyyyMM", CultureInfo.InvariantCulture) + "-";
        int maximo = UoW.Asientos.Listar()
            .Where(a => a.Numero.StartsWith(prefijo, StringComparison.Ordinal))
            .Select(a => a.Numero[prefijo.Length..])
            .Where(s => int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            .Select(s => int.Parse(s, CultureInfo.InvariantCulture))
            .DefaultIfEmpty(0).Max();
        return prefijo + (maximo + 1).ToString("D4", CultureInfo.InvariantCulture);
    }

    private Cuentas ObtenerCuentas()
    {
        var cfg = UoW.Empresa.Listar().FirstOrDefault() ?? new EmpresaConfig();
        return new Cuentas(
            Nombre(cfg.CuentaVentas, "Ventas"),
            Nombre(cfg.CuentaCompras, "Compras"),
            Nombre(cfg.CuentaIva, "IVA Fiscal"),
            Nombre(cfg.CuentaCaja, "Caja"),
            "Clientes",
            "Proveedores",
            "Ingresos",
            "Egresos");
    }

    private static string Nombre(string? configurado, string porDefecto) =>
        string.IsNullOrWhiteSpace(configurado) ? porDefecto : configurado.Trim();

    private static bool EnRango(DateTime fecha, DateTime desde, DateTime hasta) =>
        fecha.Date >= desde.Date && fecha.Date < hasta.Date.AddDays(1);
}

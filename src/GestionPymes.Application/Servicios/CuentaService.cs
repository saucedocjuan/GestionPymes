using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

/// <summary>Cuentas corrientes de clientes y proveedores.</summary>
public sealed class CuentaService : ServicioBase
{
    public CuentaService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj) : base(uow, usuario, reloj) { }

    public IReadOnlyList<MovimientoCuenta> Listar(TipoCuenta tipo, int? entidadId = null,
        DateTime? desde = null, DateTime? hasta = null) =>
        UoW.MovimientosCuenta.Listar()
            .Where(m => m.Tipo == tipo && (!entidadId.HasValue || m.EntidadId == entidadId.Value))
            .Where(m => !desde.HasValue || m.Fecha.Date >= desde.Value.Date)
            .Where(m => !hasta.HasValue || m.Fecha < hasta.Value.Date.AddDays(1))
            .OrderByDescending(m => m.Fecha).ThenByDescending(m => m.Id).ToList();

    public decimal Saldo(TipoCuenta tipo, int entidadId) => MovimientosHelper.Saldo(UoW, tipo, entidadId);

    public Result Registrar(TipoCuenta tipo, int entidadId, decimal monto, string concepto, string formaPago,
        bool esCredito, string? comprobante = null)
    {
        var autorizacion = Autorizar(Modulo.Cuentas, Accion.Crear);
        if (!autorizacion) return autorizacion;

        bool existe = tipo == TipoCuenta.Cliente
            ? UoW.Clientes.Obtener(entidadId) != null
            : UoW.Proveedores.Obtener(entidadId) != null;
        if (!existe) return Result.Fallo("Debe seleccionar una entidad válida.");
        if (monto <= 0) return Result.Fallo("El monto debe ser mayor que cero.");
        if (string.IsNullOrWhiteSpace(concepto)) return Result.Fallo("El concepto es obligatorio.");

        comprobante = string.IsNullOrWhiteSpace(comprobante)
            ? "AJ-" + Reloj.Ahora.ToString("yyyyMMddHHmmss")
            : comprobante.Trim();
        MovimientosHelper.Agregar(UoW, tipo, entidadId, Reloj.Hoy, concepto.Trim(),
            debito: esCredito ? 0m : monto, credito: esCredito ? monto : 0m,
            comprobante: comprobante, formaPago: formaPago, usuarioId: UsuarioId);
        Auditar(Modulo.Cuentas, Accion.Crear, tipo.ToString(), entidadId,
            (esCredito ? "Cobro " : "Pago ") + monto.ToString("C2") + " · " + concepto);
        UoW.GuardarCambios();
        return Result.Ok();
    }

    public Result RegistrarCobro(int clienteId, decimal monto, MedioPago medio, string concepto,
        IReadOnlyList<(int facturaId, decimal monto)> aplicaciones) =>
        RegistrarImputado(TipoCuenta.Cliente, clienteId, monto, medio, concepto, aplicaciones);

    public Result RegistrarPago(int proveedorId, decimal monto, MedioPago medio, string concepto,
        IReadOnlyList<(int compraId, decimal monto)> aplicaciones) =>
        RegistrarImputado(TipoCuenta.Proveedor, proveedorId, monto, medio, concepto, aplicaciones);

    public IReadOnlyList<Vencimiento> Vencimientos(TipoCuenta tipo)
    {
        var autorizacion = Autorizar(Modulo.Cuentas, Accion.Leer);
        if (!autorizacion) return Array.Empty<Vencimiento>();

        int dias = DiasVencimiento;
        var resultado = new List<Vencimiento>();

        if (tipo == TipoCuenta.Cliente)
        {
            var nombres = UoW.Clientes.Listar().ToDictionary(c => c.Id, c => c.RazonSocial);
            foreach (var factura in UoW.Facturas.Listar())
            {
                decimal pendiente = PendienteFactura(factura);
                if (pendiente <= 0) continue;
                DateTime vencimiento = CalcularVencimiento(factura.Fecha, factura.Vencimiento, dias);
                resultado.Add(new Vencimiento(TipoCuenta.Cliente, factura.ClienteId,
                    nombres.TryGetValue(factura.ClienteId, out var nombre) ? nombre : string.Empty,
                    factura.Numero, R2(factura.Total), pendiente, vencimiento,
                    Math.Max(0, (Reloj.Hoy - vencimiento).Days)));
            }
        }
        else
        {
            var nombres = UoW.Proveedores.Listar().ToDictionary(p => p.Id, p => p.RazonSocial);
            foreach (var compra in UoW.Compras.Listar())
            {
                decimal pendiente = PendienteCompra(compra);
                if (pendiente <= 0) continue;
                DateTime vencimiento = CalcularVencimiento(compra.Fecha, compra.Vencimiento, dias);
                resultado.Add(new Vencimiento(TipoCuenta.Proveedor, compra.ProveedorId,
                    nombres.TryGetValue(compra.ProveedorId, out var nombre) ? nombre : string.Empty,
                    compra.Numero, R2(compra.Total), pendiente, vencimiento,
                    Math.Max(0, (Reloj.Hoy - vencimiento).Days)));
            }
        }

        return resultado
            .OrderBy(v => v.Vencimiento)
            .ThenBy(v => v.Comprobante, StringComparer.Ordinal)
            .ToList();
    }

    public IReadOnlyList<Morosidad> Morosidad()
    {
        var autorizacion = Autorizar(Modulo.Cuentas, Accion.Leer);
        if (!autorizacion) return Array.Empty<Morosidad>();

        var vencidos = Vencimientos(TipoCuenta.Cliente)
            .Concat(Vencimientos(TipoCuenta.Proveedor))
            .Where(v => v.DiasAtraso > 0)
            .ToList();

        return vencidos
            .GroupBy(v => new { v.Tipo, v.EntidadId })
            .Select(g => new Morosidad(
                g.Key.Tipo,
                g.Key.EntidadId,
                g.First().EntidadNombre,
                R2(g.Sum(v => v.Pendiente)),
                g.Count()))
            .OrderByDescending(m => m.TotalVencido)
            .ThenBy(m => m.EntidadNombre, StringComparer.Ordinal)
            .ToList();
    }

    private Result RegistrarImputado(TipoCuenta tipo, int entidadId, decimal monto, MedioPago medio,
        string concepto, IReadOnlyList<(int comprobanteId, decimal monto)> aplicaciones)
    {
        var autorizacion = Autorizar(Modulo.Cuentas, Accion.Crear);
        if (!autorizacion) return autorizacion;

        // Se valida todo antes de tomar el lock: una salida anticipada con el
        // advisory lock activo retendría la numeración hasta cerrar la app (P-01).
        bool existe = tipo == TipoCuenta.Cliente
            ? UoW.Clientes.Obtener(entidadId) != null
            : UoW.Proveedores.Obtener(entidadId) != null;
        if (!existe) return Result.Fallo("Debe seleccionar una entidad válida.");

        monto = R2(monto);
        if (monto <= 0) return Result.Fallo("El monto debe ser mayor que cero.");

        var items = aplicaciones ?? Array.Empty<(int comprobanteId, decimal monto)>();
        if (items.Any(a => a.monto <= 0))
            return Result.Fallo("El monto de cada aplicación debe ser mayor que cero.");

        decimal totalAplicado = R2(items.Sum(a => R2(a.monto)));
        if (totalAplicado > monto)
            return Result.Fallo("El total de las aplicaciones no puede superar el monto.");

        string tipoComprobante = tipo == TipoCuenta.Cliente ? "Factura" : "Compra";
        var porComprobante = new Dictionary<int, decimal>();
        foreach (var item in items)
        {
            decimal valor = R2(item.monto);
            porComprobante[item.comprobanteId] = porComprobante.TryGetValue(item.comprobanteId, out var previo)
                ? R2(previo + valor)
                : valor;
        }

        int dias = DiasVencimiento;
        var facturas = new Dictionary<int, (Factura Factura, decimal Pendiente)>();
        var compras = new Dictionary<int, (Compra Compra, decimal Pendiente)>();
        var vencimientos = new List<DateTime>();
        string? numeroUnico = null;

        foreach (var (comprobanteId, aplicado) in porComprobante)
        {
            if (tipo == TipoCuenta.Cliente)
            {
                var factura = UoW.Facturas.Obtener(comprobanteId);
                if (factura == null) return Result.Fallo("No se encontró la factura.");
                if (factura.ClienteId != entidadId) return Result.Fallo("La factura no pertenece al cliente.");
                if (factura.Estado == EstadoComprobante.Anulada)
                    return Result.Fallo("No se puede aplicar a una factura anulada.");

                decimal pendiente = PendienteFactura(factura);
                if (aplicado > pendiente)
                    return Result.Fallo($"El monto aplicado supera el saldo pendiente de la factura {factura.Numero}.");

                facturas.Add(factura.Id, (factura, pendiente));
                numeroUnico ??= factura.Numero;
                vencimientos.Add(CalcularVencimiento(factura.Fecha, factura.Vencimiento, dias));
            }
            else
            {
                var compra = UoW.Compras.Obtener(comprobanteId);
                if (compra == null) return Result.Fallo("No se encontró la compra.");
                if (compra.ProveedorId != entidadId) return Result.Fallo("La compra no pertenece al proveedor.");
                if (compra.Estado == EstadoComprobante.Anulada)
                    return Result.Fallo("No se puede aplicar a una compra anulada.");

                decimal pendiente = PendienteCompra(compra);
                if (aplicado > pendiente)
                    return Result.Fallo($"El monto aplicado supera el saldo pendiente de la compra {compra.Numero}.");

                compras.Add(compra.Id, (compra, pendiente));
                numeroUnico ??= compra.Numero;
                vencimientos.Add(CalcularVencimiento(compra.Fecha, compra.Vencimiento, dias));
            }
        }

        string generado = (tipo == TipoCuenta.Cliente ? "CO-" : "PA-") + Reloj.Ahora.ToString("yyyyMMddHHmmss");
        string comprobante = porComprobante.Count == 1 && !string.IsNullOrWhiteSpace(numeroUnico)
            ? numeroUnico
            : generado;

        UoW.BloquearNumeracion($"cuentas-{tipo}{entidadId}");
        try
        {
            var movimiento = MovimientosHelper.Agregar(UoW, tipo, entidadId, Reloj.Hoy,
                (concepto ?? string.Empty).Trim(),
                debito: tipo == TipoCuenta.Proveedor ? monto : 0m,
                credito: tipo == TipoCuenta.Cliente ? monto : 0m,
                comprobante: comprobante, formaPago: medio.ToString(), usuarioId: UsuarioId);

            movimiento.TipoComprobante = porComprobante.Count > 0 ? tipoComprobante : string.Empty;
            movimiento.ComprobanteId = porComprobante.Count == 1 ? porComprobante.Keys.First() : null;
            movimiento.Vencimiento = vencimientos.Count == 0
                ? null
                : porComprobante.Count == 1 ? vencimientos[0] : vencimientos.Min();
            movimiento.MedioPago = medio;
            movimiento.Aplicado = totalAplicado;
            UoW.MovimientosCuenta.Actualizar(movimiento);

            foreach (var item in items)
            {
                UoW.AplicacionesCuenta.Agregar(new AplicacionCuenta
                {
                    MovimientoId = movimiento.Id,
                    TipoComprobante = tipoComprobante,
                    ComprobanteId = item.comprobanteId,
                    Monto = R2(item.monto),
                    Fecha = Reloj.Hoy
                });
            }

            foreach (var (id, item) in facturas)
            {
                if (R2(item.Pendiente - porComprobante[id]) <= 0)
                {
                    item.Factura.Estado = EstadoComprobante.Pagada;
                    UoW.Facturas.Actualizar(item.Factura);
                }
            }

            foreach (var (id, item) in compras)
            {
                if (R2(item.Pendiente - porComprobante[id]) <= 0)
                {
                    item.Compra.Estado = EstadoComprobante.Pagada;
                    UoW.Compras.Actualizar(item.Compra);
                }
            }

            string detalle = (tipo == TipoCuenta.Cliente ? "Cobro " : "Pago ") + monto.ToString("C2")
                + " · " + (concepto ?? string.Empty).Trim();
            if (totalAplicado > 0) detalle += " · Aplicado " + totalAplicado.ToString("C2");
            Auditar(Modulo.Cuentas, Accion.Crear, tipo.ToString(), entidadId, detalle);
            UoW.GuardarCambios();
            return Result.Ok();
        }
        catch (InvalidOperationException ex)
        {
            UoW.DescartarCambios();
            return Result.Fallo(ex.Message);
        }
    }

    private decimal PendienteFactura(Factura factura) =>
        factura.Estado == EstadoComprobante.Anulada
            ? 0m
            : R2(Math.Max(0m, factura.Total - Aplicado("Factura", factura.Id, factura.Numero,
                TipoCuenta.Cliente, factura.ClienteId)));

    private decimal PendienteCompra(Compra compra) =>
        compra.Estado == EstadoComprobante.Anulada
            ? 0m
            : R2(Math.Max(0m, compra.Total - Aplicado("Compra", compra.Id, compra.Numero,
                TipoCuenta.Proveedor, compra.ProveedorId)));

    private decimal Aplicado(string tipoComprobante, int comprobanteId, string numero,
        TipoCuenta tipo, int entidadId)
    {
        var aplicaciones = UoW.AplicacionesCuenta.Listar()
            .Where(a => a.TipoComprobante == tipoComprobante && a.ComprobanteId == comprobanteId)
            .ToList();

        decimal resultado;
        if (aplicaciones.Count > 0)
            resultado = aplicaciones.Sum(a => a.Monto);
        else
            resultado = UoW.MovimientosCuenta.Listar()
                .Where(m => m.Tipo == tipo && m.EntidadId == entidadId
                    && m.TipoComprobante == tipoComprobante && m.ComprobanteId == comprobanteId)
                .Sum(m => m.Aplicado);

        // Compatibilidad con cobros/pagos registrados antes de las imputaciones.
        resultado += UoW.MovimientosCuenta.Listar()
            .Where(m => m.Tipo == tipo && m.EntidadId == entidadId
                && string.IsNullOrEmpty(m.TipoComprobante) && m.Comprobante == numero)
            .Sum(m => tipo == TipoCuenta.Cliente ? m.Credito : m.Debito);

        return R2(resultado);
    }

    private int DiasVencimiento => UoW.Empresa.Listar().FirstOrDefault()?.DiasVencimiento ?? 30;

    private static DateTime CalcularVencimiento(DateTime fecha, DateTime? vencimiento, int dias) =>
        (vencimiento ?? fecha.AddDays(dias)).Date;
}

/// <summary>Datos de un comprobante con saldo pendiente y su vencimiento.</summary>
public abstract record VencimientoDatos
{
    public TipoCuenta Tipo { get; init; }
    public int EntidadId { get; init; }
    public string EntidadNombre { get; init; } = string.Empty;
    public string Comprobante { get; init; } = string.Empty;
    public decimal Importe { get; init; }
    public decimal Pendiente { get; init; }
    public DateTime Vencimiento { get; init; }
    public int DiasAtraso { get; init; }
}

/// <summary>Vencimiento de factura o compra; la herencia evita colidir con la propiedad Vencimiento.</summary>
public sealed record Vencimiento : VencimientoDatos
{
    public Vencimiento() { }

    public Vencimiento(TipoCuenta tipo, int entidadId, string entidadNombre, string comprobante,
        decimal importe, decimal pendiente, DateTime vencimiento, int diasAtraso)
    {
        Tipo = tipo;
        EntidadId = entidadId;
        EntidadNombre = entidadNombre;
        Comprobante = comprobante;
        Importe = importe;
        Pendiente = pendiente;
        Vencimiento = vencimiento;
        DiasAtraso = diasAtraso;
    }
}

/// <summary>Resumen de comprobantes vencidos por cliente o proveedor.</summary>
public sealed record Morosidad(
    TipoCuenta Tipo,
    int EntidadId,
    string EntidadNombre,
    decimal TotalVencido,
    int ComprobantesVencidos)
{
    public Morosidad() : this(default, 0, string.Empty, 0m, 0) { }
}

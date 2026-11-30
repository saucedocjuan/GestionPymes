using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

public sealed class FacturaService : ServicioBase
{
    private static readonly object CandadoNumeracion = new();
    private readonly ContabilidadService? _contabilidad;

    public FacturaService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj,
        ContabilidadService? contabilidad = null) : base(uow, usuario, reloj) => _contabilidad = contabilidad;

    public IReadOnlyList<Factura> Listar(DateTime? desde = null, DateTime? hasta = null, string? filtro = null)
    {
        if (!Autorizar(Modulo.Facturacion, Accion.Leer)) return Array.Empty<Factura>();
        var texto = (filtro ?? string.Empty).Trim();
        return UoW.Facturas.Listar()
            .Where(f => !desde.HasValue || f.Fecha.Date >= desde.Value.Date)
            .Where(f => !hasta.HasValue || f.Fecha.Date <= hasta.Value.Date)
            .Where(f => texto.Length == 0 || f.Numero.Contains(texto, StringComparison.OrdinalIgnoreCase)
                || f.ClienteNombre.Contains(texto, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(f => f.Fecha).ThenByDescending(f => f.Id).ToList();
    }

    public Factura? Obtener(int id) => Autorizar(Modulo.Facturacion, Accion.Leer) ? UoW.Facturas.Obtener(id) : null;

    public Result Crear(Factura factura, string clienteNombre)
    {
        var autorizacion = Autorizar(Modulo.Facturacion, Accion.Crear);
        if (!autorizacion) return autorizacion;

        // El lock se toma sólo después de validar: un pg_advisory_xact_lock queda
        // retenido hasta el commit/rollback y una salida anticipada bloquearía a
        // los demás usuarios hasta que esta unidad de trabajo se cerrara (P-01).
        var cliente = UoW.Clientes.Obtener(factura.ClienteId);
        if (cliente == null)
            return Result.Fallo("Debe seleccionar un cliente válido.");
        if (!CondicionesPago.Existe(factura.CondicionPago))
            return Result.Fallo("La condición de pago seleccionada no es válida.");
        if (factura.Items.Count == 0)
            return Result.Fallo("La factura debe tener al menos un ítem.");
        if (factura.Fecha.Date > Reloj.Hoy)
            return Result.Fallo("No se puede emitir con fecha futura.");

        // La letra es una consecuencia de la condición fiscal del cliente; no se
        // confía al formulario. La numeración histórica no se modifica.
        factura.Letra = ReglasFacturacion.LetraPara(cliente.CondicionIva);
        factura.CondicionPago = CondicionesPago.Obtener(factura.CondicionPago).Codigo;
        factura.Vencimiento = ReglasFacturacion.CalcularVencimiento(
            factura.Fecha, factura.CondicionPago, factura.Vencimiento);
        if (factura.Vencimiento.Value.Date < factura.Fecha.Date)
            return Result.Fallo("El vencimiento no puede ser anterior a la fecha de la factura.");

        foreach (var item in factura.Items)
        {
            if (item.Cantidad <= 0) return Result.Fallo("La cantidad de cada ítem debe ser mayor que cero.");
            if (item.PrecioUnitario < 0) return Result.Fallo("El precio unitario no puede ser negativo.");
        }

        // Los totales se recalculan aquí, nunca se confían al cliente.
        foreach (var item in factura.Items)
            item.Subtotal = R2(item.Cantidad * item.PrecioUnitario - item.Descuento);
        factura.Subtotal = R2(factura.Items.Sum(i => i.Subtotal));
        factura.Descuento = R2(factura.Items.Sum(i => i.Descuento));
        factura.TotalIva = R2(factura.Items.Sum(i => i.Subtotal * i.AlicuotaIva / 100m));
        factura.Total = R2(factura.Subtotal + factura.TotalIva);
        if (factura.Total <= 0) return Result.Fallo("El total de la factura debe ser mayor que cero.");

        // LimiteCredito = 0 significa "sin limite" (comportamiento historico).
        // Se valida antes del lock para no retener numeracion en una salida fallida.
        if (cliente.LimiteCredito > 0)
        {
            decimal saldo = MovimientosHelper.Saldo(UoW, TipoCuenta.Cliente, cliente.Id);
            if (saldo + factura.Total > cliente.LimiteCredito)
                return Result.Fallo($"Límite de crédito superado para {cliente.RazonSocial}: " +
                    $"saldo {saldo:N2} + factura {factura.Total:N2} > límite {cliente.LimiteCredito:N2}.");
        }

        UoW.BloquearNumeracion("factura-" + Reloj.Hoy.Year);

        // Bloqueo de filas y validación de stock: cualquier salida fallida libera
        // la transacción completa para no retener locks de fila ni advisory.
        var requerido = factura.Items
            .Where(i => i.ProductoId.HasValue)
            .GroupBy(i => i.ProductoId!.Value)
            .Select(g => new { Id = g.Key, Cantidad = g.Sum(i => i.Cantidad) });
        foreach (var r in requerido)
        {
            var producto = UoW.Productos.ObtenerBloqueado(r.Id);
            if (producto == null || producto.Stock < r.Cantidad)
            {
                UoW.DescartarCambios();
                return producto == null
                    ? Result.Fallo("Uno de los productos ya no existe.")
                    : Result.Fallo($"Stock insuficiente en '{producto.Nombre}'. Disponible: {producto.Stock:N2}.");
            }
        }

        factura.Estado = EstadoComprobante.Pendiente;
        factura.ClienteNombre = clienteNombre;
        factura.Numero = SiguienteNumero();

        try
        {
            UoW.Facturas.Agregar(factura);
            foreach (var item in factura.Items)
            {
                item.FacturaId = factura.Id;
                if (item.ProductoId is int productoId)
                    MovimientosHelper.RegistrarMovimientoStock(UoW, productoId, TipoMovimientoStock.Salida,
                        item.Cantidad, "Venta factura N° " + factura.Numero, factura.Numero, Reloj.Ahora, UsuarioId);
            }
            UoW.Facturas.Actualizar(factura); // conserva los FacturaId en el repositorio

            MovimientosHelper.Agregar(UoW, TipoCuenta.Cliente, factura.ClienteId, factura.Fecha,
                "Factura N° " + factura.Numero, debito: factura.Total, credito: 0m,
                comprobante: factura.Numero, formaPago: factura.FormaPago, usuarioId: UsuarioId);

            Auditar(Modulo.Facturacion, Accion.Crear, "Factura", factura.Id, factura.Numero + " · " + factura.Total.ToString("C2"));
            UoW.GuardarCambios();
            return Result.Ok();
        }
        catch (InvalidOperationException ex)
        {
            UoW.DescartarCambios();
            return Result.Fallo(ex.Message);
        }
    }

    public Result MarcarPagada(int id, string formaPago)
    {
        var autorizacion = Autorizar(Modulo.Facturacion, Accion.Editar);
        if (!autorizacion) return autorizacion;

        var factura = UoW.Facturas.Obtener(id);
        if (factura == null) return Result.Fallo("No se encontró la factura.");
        if (factura.Estado == EstadoComprobante.Anulada) return Result.Fallo("No se puede cobrar una factura anulada.");
        if (factura.Estado == EstadoComprobante.Pagada) return Result.Fallo("La factura ya está pagada.");

        decimal acreditado = UoW.MovimientosCuenta.Listar()
            .Where(m => m.Tipo == TipoCuenta.Cliente && m.Comprobante == factura.Numero)
            .Sum(m => m.Credito);
        decimal pendiente = Math.Max(0m, R2(factura.Total - acreditado));

        if (pendiente > 0)
            MovimientosHelper.Agregar(UoW, TipoCuenta.Cliente, factura.ClienteId, Reloj.Hoy,
                "Cobro factura N° " + factura.Numero, debito: 0m, credito: pendiente,
                comprobante: factura.Numero, formaPago: formaPago, usuarioId: UsuarioId);

        factura.Estado = EstadoComprobante.Pagada;
        factura.FormaPago = string.IsNullOrWhiteSpace(formaPago) ? "Efectivo" : formaPago.Trim();
        UoW.Facturas.Actualizar(factura);
        Auditar(Modulo.Facturacion, Accion.Editar, "Factura", factura.Id, "Cobro " + factura.Numero);
        UoW.GuardarCambios();
        return Result.Ok();
    }

    public Result Anular(int id)
    {
        var autorizacion = Autorizar(Modulo.Facturacion, Accion.Anular);
        if (!autorizacion) return autorizacion;

        var factura = UoW.Facturas.Obtener(id);
        if (factura == null) return Result.Fallo("No se encontró la factura.");
        if (factura.Estado == EstadoComprobante.Anulada) return Result.Fallo("La factura ya está anulada.");

        // Doble control: revertir un comprobante cobrado necesita aprobación.
        if (factura.Estado == EstadoComprobante.Pagada)
        {
            var aprobacion = Autorizar(Modulo.Facturacion, Accion.Aprobar);
            if (!aprobacion) return aprobacion;
            Auditar(Modulo.Facturacion, Accion.Aprobar, "Factura", factura.Id,
                "Aprobación para anular la factura pagada " + factura.Numero);
        }

        foreach (var item in factura.Items.Where(i => i.ProductoId.HasValue))
            MovimientosHelper.RegistrarMovimientoStock(UoW, item.ProductoId!.Value, TipoMovimientoStock.Entrada,
                item.Cantidad, "Anulación factura N° " + factura.Numero, factura.Numero, Reloj.Ahora, UsuarioId);

        factura.Estado = EstadoComprobante.Anulada;
        MovimientosHelper.RevertirComprobante(UoW, TipoCuenta.Cliente, factura.ClienteId, factura.Numero, UsuarioId);
        UoW.Facturas.Actualizar(factura);
        var reversion = _contabilidad?.RevertirFactura(factura.Id, factura.Numero);
        if (reversion != null && !reversion) return reversion;
        Auditar(Modulo.Facturacion, Accion.Anular, "Factura", factura.Id, "Anulación " + factura.Numero);
        UoW.GuardarCambios();
        return Result.Ok();
    }

    /// <summary>
    /// Secuencia única por año. Se conserva el formato histórico aunque la
    /// factura tenga letra A/B/C para no reescribir comprobantes existentes.
    /// </summary>
    private string SiguienteNumero()
    {
        lock (CandadoNumeracion)
        {
            int anio = Reloj.Hoy.Year;
            string prefijo = anio + "-";
            int maximo = UoW.Facturas.Listar()
                .Where(f => f.Numero.StartsWith(prefijo, StringComparison.Ordinal))
                .Select(f => f.Numero[prefijo.Length..])
                .Where(s => int.TryParse(s, out _))
                .Select(int.Parse)
                .DefaultIfEmpty(0).Max();
            return prefijo + (maximo + 1).ToString("D4");
        }
    }
}

using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

public sealed class CompraService : ServicioBase
{
    private static readonly object CandadoNumeracion = new();
    private readonly ContabilidadService? _contabilidad;

    public CompraService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj,
        ContabilidadService? contabilidad = null) : base(uow, usuario, reloj) => _contabilidad = contabilidad;

    public IReadOnlyList<Compra> Listar(DateTime? desde = null, DateTime? hasta = null, string? filtro = null)
    {
        if (!Autorizar(Modulo.Compras, Accion.Leer)) return Array.Empty<Compra>();
        var texto = (filtro ?? string.Empty).Trim();
        return UoW.Compras.Listar()
            .Where(c => !desde.HasValue || c.Fecha.Date >= desde.Value.Date)
            .Where(c => !hasta.HasValue || c.Fecha.Date <= hasta.Value.Date)
            .Where(c => texto.Length == 0 || c.Numero.Contains(texto, StringComparison.OrdinalIgnoreCase)
                || c.ProveedorNombre.Contains(texto, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(c => c.Fecha).ThenByDescending(c => c.Id).ToList();
    }

    public Compra? Obtener(int id) => Autorizar(Modulo.Compras, Accion.Leer) ? UoW.Compras.Obtener(id) : null;

    public Result Crear(Compra compra, string proveedorNombre)
    {
        var autorizacion = Autorizar(Modulo.Compras, Accion.Crear);
        if (!autorizacion) return autorizacion;

        if (UoW.Proveedores.Obtener(compra.ProveedorId) == null)
            return Result.Fallo("Debe seleccionar un proveedor válido.");
        if (compra.Items.Count == 0) return Result.Fallo("La compra debe tener al menos un ítem.");
        if (compra.Fecha.Date > Reloj.Hoy) return Result.Fallo("No se puede registrar con fecha futura.");
        if (compra.Items.Any(i => i.Cantidad <= 0)) return Result.Fallo("La cantidad de cada ítem debe ser mayor que cero.");

        foreach (var item in compra.Items)
            item.Subtotal = R2(item.Cantidad * item.PrecioUnitario);
        compra.Subtotal = R2(compra.Items.Sum(i => i.Subtotal));
        compra.TotalIva = R2(compra.Items.Sum(i =>
        {
            var p = UoW.Productos.Obtener(i.ProductoId);
            return i.Subtotal * (p?.AlicuotaIva ?? 21m) / 100m;
        }));
        compra.Total = R2(compra.Subtotal + compra.TotalIva);
        if (compra.Total <= 0) return Result.Fallo("El total de la compra debe ser mayor que cero.");

        // El lock se toma después de todas las validaciones que pueden fallar.
        UoW.BloquearNumeracion("compra-" + Reloj.Hoy.Year);
        compra.Estado = EstadoComprobante.Pendiente;
        compra.ProveedorNombre = proveedorNombre;
        compra.Numero = SiguienteNumero();

        try
        {
            UoW.Compras.Agregar(compra);
            foreach (var item in compra.Items)
            {
                item.CompraId = compra.Id;
                MovimientosHelper.RegistrarMovimientoStock(UoW, item.ProductoId, TipoMovimientoStock.Entrada,
                    item.Cantidad, "Compra N° " + compra.Numero, compra.Numero, Reloj.Ahora, UsuarioId);
            }
            UoW.Compras.Actualizar(compra); // conserva los CompraId en el repositorio

            MovimientosHelper.Agregar(UoW, TipoCuenta.Proveedor, compra.ProveedorId, compra.Fecha,
                "Compra N° " + compra.Numero, debito: 0m, credito: compra.Total,
                comprobante: compra.Numero, formaPago: string.Empty, usuarioId: UsuarioId);

            Auditar(Modulo.Compras, Accion.Crear, "Compra", compra.Id, compra.Numero + " · " + compra.Total.ToString("C2"));
            UoW.GuardarCambios();
            return Result.Ok();
        }
        catch (InvalidOperationException ex)
        {
            UoW.DescartarCambios();
            return Result.Fallo(ex.Message);
        }
    }

    public Result MarcarPagada(int id)
    {
        var autorizacion = Autorizar(Modulo.Compras, Accion.Editar);
        if (!autorizacion) return autorizacion;

        var compra = UoW.Compras.Obtener(id);
        if (compra == null) return Result.Fallo("No se encontró la compra.");
        if (compra.Estado == EstadoComprobante.Anulada) return Result.Fallo("No se puede pagar una compra anulada.");
        if (compra.Estado == EstadoComprobante.Pagada) return Result.Fallo("La compra ya está pagada.");

        decimal pagado = UoW.MovimientosCuenta.Listar()
            .Where(m => m.Tipo == TipoCuenta.Proveedor && m.Comprobante == compra.Numero)
            .Sum(m => m.Debito);
        decimal pendiente = Math.Max(0m, R2(compra.Total - pagado));
        if (pendiente > 0)
            MovimientosHelper.Agregar(UoW, TipoCuenta.Proveedor, compra.ProveedorId, Reloj.Hoy,
                "Pago compra N° " + compra.Numero, debito: pendiente, credito: 0m,
                comprobante: compra.Numero, formaPago: "Efectivo", usuarioId: UsuarioId);

        compra.Estado = EstadoComprobante.Pagada;
        UoW.Compras.Actualizar(compra);
        Auditar(Modulo.Compras, Accion.Editar, "Compra", compra.Id, "Pago " + compra.Numero);
        UoW.GuardarCambios();
        return Result.Ok();
    }

    public Result Anular(int id)
    {
        var autorizacion = Autorizar(Modulo.Compras, Accion.Anular);
        if (!autorizacion) return autorizacion;

        var compra = UoW.Compras.Obtener(id);
        if (compra == null) return Result.Fallo("No se encontró la compra.");
        if (compra.Estado == EstadoComprobante.Anulada) return Result.Fallo("La compra ya está anulada.");

        // Doble control: revertir un comprobante pagado necesita aprobación.
        if (compra.Estado == EstadoComprobante.Pagada)
        {
            var aprobacion = Autorizar(Modulo.Compras, Accion.Aprobar);
            if (!aprobacion) return aprobacion;
            Auditar(Modulo.Compras, Accion.Aprobar, "Compra", compra.Id,
                "Aprobación para anular la compra pagada " + compra.Numero);
        }

        foreach (var item in compra.Items)
            MovimientosHelper.RegistrarMovimientoStock(UoW, item.ProductoId, TipoMovimientoStock.Salida,
                item.Cantidad, "Anulación compra N° " + compra.Numero, compra.Numero, Reloj.Ahora, UsuarioId);

        compra.Estado = EstadoComprobante.Anulada;
        MovimientosHelper.RevertirComprobante(UoW, TipoCuenta.Proveedor, compra.ProveedorId, compra.Numero, UsuarioId);
        UoW.Compras.Actualizar(compra);
        var reversion = _contabilidad?.RevertirCompra(compra.Id, compra.Numero);
        if (reversion != null && !reversion) return reversion;
        Auditar(Modulo.Compras, Accion.Anular, "Compra", compra.Id, "Anulación " + compra.Numero);
        UoW.GuardarCambios();
        return Result.Ok();
    }

    private string SiguienteNumero()
    {
        lock (CandadoNumeracion)
        {
            string prefijo = "C" + Reloj.Hoy.Year + "-";
            int maximo = UoW.Compras.Listar()
                .Where(c => c.Numero.StartsWith(prefijo, StringComparison.Ordinal))
                .Select(c => c.Numero[prefijo.Length..])
                .Where(s => int.TryParse(s, out _))
                .Select(int.Parse)
                .DefaultIfEmpty(0).Max();
            return prefijo + (maximo + 1).ToString("D4");
        }
    }
}

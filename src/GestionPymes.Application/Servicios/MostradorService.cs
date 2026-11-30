using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

/// <summary>
/// Venta rápida de mostrador. Los ítems se toman del maestro de productos: la UI
/// sólo envía códigos y cantidades, nunca precios. Toda venta queda como factura C
/// de contado, pagada al momento, y la imprime un ticket separado del comprobante A4.
/// </summary>
public sealed class MostradorService : ServicioBase
{
    /// <summary>Cliente implícito de mostrador; se da de alta una sola vez por empresa.</summary>
    public const string DocumentoConsumidorFinal = "CF-00000000";

    private readonly FacturaService _facturas;

    public MostradorService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj,
        FacturaService facturas) : base(uow, usuario, reloj) => _facturas = facturas;

    public sealed record ItemVenta(int ProductoId, decimal Cantidad);

    /// <summary>Resuelve lo que envía el lector de códigos de barras.</summary>
    public Producto? BuscarPorCodigo(string codigo)
    {
        if (!Autorizar(Modulo.Productos, Accion.Leer)) return null;
        var texto = (codigo ?? string.Empty).Trim();
        if (texto.Length == 0) return null;
        return UoW.Productos.Listar().FirstOrDefault(p => p.Activo &&
            p.Codigo.Equals(texto, StringComparison.OrdinalIgnoreCase));
    }

    public Result<Factura> Vender(IReadOnlyList<ItemVenta> items, string formaPago = "Efectivo",
        int? clienteId = null)
    {
        var autorizacion = Autorizar(Modulo.Facturacion, Accion.Crear);
        if (!autorizacion) return Result<Factura>.Fallo(autorizacion.Error);
        if (items.Count == 0) return Result<Factura>.Fallo("Agregue al menos un producto al ticket.");
        if (items.Any(i => i.Cantidad <= 0))
            return Result<Factura>.Fallo("Las cantidades deben ser mayores que cero.");

        var cliente = clienteId.HasValue ? UoW.Clientes.Obtener(clienteId.Value) : ObtenerConsumidorFinal();
        if (cliente == null) return Result<Factura>.Fallo("No se encontró el cliente seleccionado.");

        var factura = new Factura
        {
            ClienteId = cliente.Id,
            ClienteNombre = cliente.RazonSocial,
            Fecha = Reloj.Hoy,
            FormaPago = string.IsNullOrWhiteSpace(formaPago) ? "Efectivo" : formaPago.Trim(),
            CondicionPago = "Contado",
            Observaciones = "Venta de mostrador"
        };

        foreach (var item in items)
        {
            var producto = UoW.Productos.Obtener(item.ProductoId);
            if (producto == null || !producto.Activo)
                return Result<Factura>.Fallo("Uno de los productos ya no está disponible.");
            factura.Items.Add(new FacturaItem
            {
                ProductoId = producto.Id,
                Codigo = producto.Codigo,
                Descripcion = producto.Nombre,
                Cantidad = item.Cantidad,
                PrecioUnitario = producto.PrecioVenta,
                AlicuotaIva = producto.AlicuotaIva
            });
        }

        var alta = _facturas.Crear(factura, cliente.RazonSocial);
        if (!alta) return Result<Factura>.Fallo(alta.Error);

        var cobro = _facturas.MarcarPagada(factura.Id, factura.FormaPago);
        if (!cobro)
            return Result<Factura>.Fallo("La factura " + factura.Numero +
                " quedó pendiente: " + cobro.Error);

        Auditar(Modulo.Facturacion, Accion.Crear, "Mostrador", factura.Id,
            "Ticket " + factura.Numero + " · " + factura.Total.ToString("C2"));
        // El repositorio guarda una copia: se devuelve la entidad ya cobrada,
        // no la instancia inicial que quedó en Pendiente.
        return Result<Factura>.Ok(UoW.Facturas.Obtener(factura.Id)!);
    }

    private Cliente ObtenerConsumidorFinal()
    {
        var existente = UoW.Clientes.Listar()
            .FirstOrDefault(c => c.Documento.Equals(DocumentoConsumidorFinal, StringComparison.OrdinalIgnoreCase));
        if (existente != null) return existente;

        // Se crea como maestro del sistema, sin exigir permiso de Clientes: quien
        // vende en mostrador no necesita ser administrador de ese módulo.
        var cliente = new Cliente
        {
            RazonSocial = "Consumidor Final",
            Documento = DocumentoConsumidorFinal,
            CondicionIva = "Consumidor Final"
        };
        UoW.Clientes.Agregar(cliente);
        Auditar(Modulo.Facturacion, Accion.Crear, "Cliente", cliente.Id,
            "Cliente implícito para ventas de mostrador");
        UoW.GuardarCambios();
        return cliente;
    }
}

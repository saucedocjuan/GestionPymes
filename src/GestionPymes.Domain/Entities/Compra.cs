using GestionPymes.Domain.Common;

namespace GestionPymes.Domain.Entities;

public sealed class Compra : Entity
{
    public string Numero { get; set; } = string.Empty;
    public DateTime Fecha { get; set; } = DateTime.Today;
    public int ProveedorId { get; set; }
    public string ProveedorNombre { get; set; } = string.Empty;
    public decimal Subtotal { get; set; }
    public decimal TotalIva { get; set; }
    public decimal Total { get; set; }
    public EstadoComprobante Estado { get; set; } = EstadoComprobante.Pendiente;
    public string Observaciones { get; set; } = string.Empty;
    public DateTime? Vencimiento { get; set; }
    public MedioPago MedioPago { get; set; } = MedioPago.Efectivo;
    public List<CompraItem> Items { get; set; } = new();
}

public sealed class CompraItem : Entity
{
    public int CompraId { get; set; }
    public int ProductoId { get; set; }
    public string Codigo { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public decimal Cantidad { get; set; }
    public decimal PrecioUnitario { get; set; }
    public decimal Subtotal { get; set; }
}

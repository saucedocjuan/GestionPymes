using GestionPymes.Domain.Common;

namespace GestionPymes.Domain.Entities;

public sealed class Factura : Entity
{
    public string Numero { get; set; } = string.Empty;
    public DateTime Fecha { get; set; } = DateTime.Today;
    public int ClienteId { get; set; }
    public string ClienteNombre { get; set; } = string.Empty;
    public decimal Subtotal { get; set; }
    public decimal Descuento { get; set; }
    public decimal TotalIva { get; set; }
    public decimal Total { get; set; }
    public EstadoComprobante Estado { get; set; } = EstadoComprobante.Pendiente;
    public string FormaPago { get; set; } = "Efectivo";
    public string Observaciones { get; set; } = string.Empty;
    public DateTime? Vencimiento { get; set; }
    public LetraComprobante Letra { get; set; } = LetraComprobante.A;
    public string CondicionPago { get; set; } = "Contado";
    public MedioPago MedioPago { get; set; } = MedioPago.Efectivo;
    public EstadoElectronico Electronico { get; set; } = EstadoElectronico.NoRequerido;
    public List<FacturaItem> Items { get; set; } = new();
}

public sealed class FacturaItem : Entity
{
    public int FacturaId { get; set; }
    public int? ProductoId { get; set; }
    public string Codigo { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public decimal Cantidad { get; set; }
    public decimal PrecioUnitario { get; set; }
    public decimal Descuento { get; set; }
    public decimal AlicuotaIva { get; set; } = 21m;
    public decimal Subtotal { get; set; }
}

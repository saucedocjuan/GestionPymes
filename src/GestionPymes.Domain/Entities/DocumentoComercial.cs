using GestionPymes.Domain.Common;

namespace GestionPymes.Domain.Entities;

/// <summary>
/// Presupuesto, pedido o remito del ciclo de ventas. Los ítems viajan embebidos
/// porque nunca se consultan de forma independiente; en PostgreSQL se guardan
/// como JSON y en el snapshot local como una lista anidada.
/// </summary>
public sealed class DocumentoComercial : Entity
{
    public TipoDocumento Tipo { get; set; } = TipoDocumento.Presupuesto;
    public string Numero { get; set; } = string.Empty;
    public DateTime Fecha { get; set; } = DateTime.Today;
    public DateTime? Vencimiento { get; set; }
    public int ClienteId { get; set; }
    public string ClienteNombre { get; set; } = string.Empty;
    public EstadoDocumento Estado { get; set; } = EstadoDocumento.Vigente;
    /// <summary>Documento que originó éste (presupuesto → pedido).</summary>
    public int? OrigenId { get; set; }
    /// <summary>Factura generada por el pedido y que acompaña al remito.</summary>
    public int? FacturaId { get; set; }
    public decimal Subtotal { get; set; }
    public decimal Descuento { get; set; }
    public decimal TotalIva { get; set; }
    public decimal Total { get; set; }
    public string CondicionPago { get; set; } = "Contado";
    public string FormaPago { get; set; } = "Efectivo";
    public string Observaciones { get; set; } = string.Empty;
    public List<DocumentoItem> Items { get; set; } = new();
}

public sealed class DocumentoItem
{
    public int? ProductoId { get; set; }
    public string Codigo { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public decimal Cantidad { get; set; }
    public decimal PrecioUnitario { get; set; }
    public decimal Descuento { get; set; }
    public decimal AlicuotaIva { get; set; } = 21m;
    public decimal Subtotal { get; set; }
}

using GestionPymes.Domain.Common;

namespace GestionPymes.Domain.Entities;

public sealed class Producto : Entity
{
    public string Codigo { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public string Unidad { get; set; } = "un";
    public decimal PrecioCompra { get; set; }
    public decimal PrecioVenta { get; set; }
    public decimal Stock { get; set; }
    public decimal StockMinimo { get; set; }
    public decimal AlicuotaIva { get; set; } = 21m;
    public bool Activo { get; set; } = true;
}

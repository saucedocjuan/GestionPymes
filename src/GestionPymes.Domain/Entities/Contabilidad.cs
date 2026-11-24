using GestionPymes.Domain.Common;

namespace GestionPymes.Domain.Entities;

public sealed class Asiento : Entity
{
    public DateTime Fecha { get; set; } = DateTime.Today;
    public string Numero { get; set; } = string.Empty;
    public string Concepto { get; set; } = string.Empty;
    public string Origen { get; set; } = string.Empty;
    public int OrigenId { get; set; }
    public List<AsientoItem> Items { get; set; } = new();
    public bool Balanceado => Items.Count > 0
        && Math.Round(Items.Sum(i => i.Debito) - Items.Sum(i => i.Credito), 2) == 0;
}

public sealed class AsientoItem : Entity
{
    public int AsientoId { get; set; }
    public string Cuenta { get; set; } = string.Empty;
    public decimal Debito { get; set; }
    public decimal Credito { get; set; }
}

public sealed class AplicacionCuenta : Entity
{
    public int MovimientoId { get; set; }
    public string TipoComprobante { get; set; } = string.Empty;
    public int ComprobanteId { get; set; }
    public decimal Monto { get; set; }
    public DateTime Fecha { get; set; } = DateTime.Today;
}

using GestionPymes.Domain.Common;

namespace GestionPymes.Domain.Entities;

public sealed class MovimientoStock : Entity
{
    public int ProductoId { get; set; }
    public DateTime Fecha { get; set; } = DateTime.Now;
    public TipoMovimientoStock Tipo { get; set; }
    public decimal Cantidad { get; set; }
    public decimal StockAnterior { get; set; }
    public decimal StockPosterior { get; set; }
    public string Motivo { get; set; } = string.Empty;
    public string Documento { get; set; } = string.Empty;
    public int DepositoId { get; set; } = 1;
    public int? LoteId { get; set; }
    public int? UsuarioId { get; set; }
}

public sealed class MovimientoCuenta : Entity
{
    public TipoCuenta Tipo { get; set; }
    public int EntidadId { get; set; }
    public DateTime Fecha { get; set; } = DateTime.Today;
    public string Concepto { get; set; } = string.Empty;
    public decimal Debito { get; set; }
    public decimal Credito { get; set; }
    public decimal Saldo { get; set; }
    public string FormaPago { get; set; } = string.Empty;
    public string Comprobante { get; set; } = string.Empty;
    public string TipoComprobante { get; set; } = string.Empty;
    public int? ComprobanteId { get; set; }
    public DateTime? Vencimiento { get; set; }
    public MedioPago MedioPago { get; set; } = MedioPago.Efectivo;
    public decimal Aplicado { get; set; }
    public int? UsuarioId { get; set; }
}

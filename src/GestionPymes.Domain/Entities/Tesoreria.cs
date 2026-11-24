using GestionPymes.Domain.Common;

namespace GestionPymes.Domain.Entities;

public sealed class Caja : Entity
{
    public string Nombre { get; set; } = string.Empty;
    public decimal Saldo { get; set; }
    public bool Activo { get; set; } = true;
}

public sealed class MovimientoCaja : Entity
{
    public int CajaId { get; set; }
    public DateTime Fecha { get; set; } = DateTime.Today;
    public TipoMovimientoCaja Tipo { get; set; } = TipoMovimientoCaja.Ingreso;
    public decimal Monto { get; set; }
    public MedioPago Medio { get; set; } = MedioPago.Efectivo;
    public string Concepto { get; set; } = string.Empty;
    public string Comprobante { get; set; } = string.Empty;
    public int? UsuarioId { get; set; }
}

public sealed class ArqueoCaja : Entity
{
    public int CajaId { get; set; }
    public DateTime Fecha { get; set; } = DateTime.Today;
    public decimal SaldoSistema { get; set; }
    public decimal SaldoFisico { get; set; }
    public decimal Diferencia { get; set; }
    public string Observaciones { get; set; } = string.Empty;
    public int? UsuarioId { get; set; }
}

public sealed class CuentaBancaria : Entity
{
    public string Nombre { get; set; } = string.Empty;
    public string Banco { get; set; } = string.Empty;
    public string Numero { get; set; } = string.Empty;
    public decimal Saldo { get; set; }
    public bool Activo { get; set; } = true;
}

public sealed class Tarjeta : Entity
{
    public string Nombre { get; set; } = string.Empty;
    public string Marca { get; set; } = string.Empty;
    public MedioPago Medio { get; set; } = MedioPago.TarjetaCredito;
    public decimal Saldo { get; set; }
    public bool Activo { get; set; } = true;
}

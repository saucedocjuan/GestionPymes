using GestionPymes.Domain.Common;

namespace GestionPymes.Domain.Entities;

public sealed class Deposito : Entity
{
    public string Codigo { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public bool Activo { get; set; } = true;
}

public sealed class Lote : Entity
{
    public int ProductoId { get; set; }
    public int DepositoId { get; set; }
    public string Codigo { get; set; } = string.Empty;
    public DateTime? Vencimiento { get; set; }
    public decimal Cantidad { get; set; }
    public decimal Costo { get; set; }
}

public sealed class Sucursal : Entity
{
    public string Codigo { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public bool Activo { get; set; } = true;
    public DateTime? UltimaSincronizacion { get; set; }
}

public sealed class ConfiguracionBackup : Entity
{
    public bool Activo { get; set; }
    public int FrecuenciaHoras { get; set; } = 24;
    public string Destino { get; set; } = string.Empty;
    public int Retencion { get; set; } = 7;
    public DateTime? UltimoBackup { get; set; }
    public string? UltimoResultado { get; set; }
}

public sealed class ReporteGuardado : Entity
{
    public string Nombre { get; set; } = string.Empty;
    public Modulo Modulo { get; set; } = Modulo.Reportes;
    public string FiltrosJson { get; set; } = "{}";
    public int? UsuarioId { get; set; }
    public DateTime Creado { get; set; } = DateTime.Today;
}

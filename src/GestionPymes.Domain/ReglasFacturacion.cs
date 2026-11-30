namespace GestionPymes.Domain;

/// <summary>Condición de pago ofrecida en facturación. El código se persiste en la factura.</summary>
public sealed record CondicionPagoItem(string Codigo, string Descripcion, int Dias);

public static class CondicionesPago
{
    public static readonly IReadOnlyList<CondicionPagoItem> Todas = new[]
    {
        new CondicionPagoItem("Contado", "Contado", 0),
        new CondicionPagoItem("30 dias", "30 días", 30),
        new CondicionPagoItem("60 dias", "60 días", 60),
        new CondicionPagoItem("90 dias", "90 días", 90)
    };

    public static CondicionPagoItem Obtener(string? codigo) =>
        Todas.FirstOrDefault(c => string.Equals(c.Codigo, codigo, StringComparison.OrdinalIgnoreCase))
        ?? Todas[0];

    public static bool Existe(string? codigo) =>
        Todas.Any(c => string.Equals(c.Codigo, codigo, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Reglas fiscales de facturación. Centralizadas para que la UI, la API y los
/// servicios no discrepen sobre la letra ni sobre el vencimiento.
/// </summary>
public static class ReglasFacturacion
{
    /// <summary>
    /// A para responsable inscripto, B para monotributo/no inscripto/exento y
    /// C para consumidor final. El texto se normaliza porque viene de un campo
    /// libre del maestro de clientes.
    /// </summary>
    public static LetraComprobante LetraPara(string? condicionIva)
    {
        string texto = (condicionIva ?? string.Empty).Trim().ToLowerInvariant();
        if (texto.Contains("responsable inscripto", StringComparison.Ordinal)) return LetraComprobante.A;
        if (texto.Contains("monotribut", StringComparison.Ordinal)
            || texto.Contains("no inscripto", StringComparison.Ordinal)
            || texto.Contains("exento", StringComparison.Ordinal))
            return LetraComprobante.B;
        return LetraComprobante.C;
    }

    /// <summary>Códigos de comprobante de AFIP para facturas y notas A/B/C.</summary>
    public static int CodigoAfip(LetraComprobante letra, TipoComprobanteFE tipo)
    {
        int baseCodigo = tipo switch
        {
            TipoComprobanteFE.NotaDebito => 2,
            TipoComprobanteFE.NotaCredito => 3,
            _ => 1
        };
        int desplazamiento = letra switch
        {
            LetraComprobante.A => 0,
            LetraComprobante.B => 5,
            LetraComprobante.C => 10,
            _ => 0
        };
        return baseCodigo + desplazamiento;
    }

    /// <summary>
    /// Respeta una fecha explícita (histórica o acordada con el cliente). Si no
    /// hay fecha, la deriva de la condición de pago; contado vence el mismo día.
    /// </summary>
    public static DateTime CalcularVencimiento(DateTime fecha, string condicionPago, DateTime? explicita) =>
        explicita ?? fecha.AddDays(CondicionesPago.Obtener(condicionPago).Dias);
}

namespace GestionPymes.Domain;

/// <summary>Conceptos de retención admitidos en el pago de compras.</summary>
public enum ConceptoRetencion
{
    Ganancias,
    Iva,
    Iibb
}

/// <summary>Pedido de retención: la alícuota se puede ajustar por operación.</summary>
public sealed record SolicitudRetencion(ConceptoRetencion Concepto, decimal Porcentaje);

/// <summary>Retención ya calculada, lista para imputarse al pago.</summary>
public sealed record Retencion(ConceptoRetencion Concepto, string Nombre,
    decimal Porcentaje, decimal Base, decimal Monto);

/// <summary>
/// Reglas puras de retenciones. La base no es la misma para todos los conceptos:
/// IVA se calcula sobre el IVA de la compra, Ganancias sobre el total e IIBB sobre
/// el subtotal neto. Las alícuotas son configurables por operación.
/// </summary>
public static class ReglasRetenciones
{
    public static readonly IReadOnlyList<(ConceptoRetencion Concepto, string Nombre, decimal Porcentaje)> Catalogo =
        new[]
        {
            (ConceptoRetencion.Ganancias, "Ganancias", 6m),
            (ConceptoRetencion.Iva, "IVA", 3m),
            (ConceptoRetencion.Iibb, "IIBB", 3.5m)
        };

    public static string Nombre(ConceptoRetencion concepto) =>
        Catalogo.FirstOrDefault(c => c.Concepto == concepto).Nombre ?? concepto.ToString();

    public static Retencion Calcular(SolicitudRetencion solicitud,
        decimal subtotal, decimal totalIva, decimal total)
    {
        if (solicitud.Porcentaje < 0m || solicitud.Porcentaje > 100m)
            throw new InvalidOperationException("La alícuota de retención debe estar entre 0 y 100.");

        decimal @base = solicitud.Concepto switch
        {
            ConceptoRetencion.Iva => totalIva,
            ConceptoRetencion.Ganancias => total,
            ConceptoRetencion.Iibb => subtotal,
            _ => throw new InvalidOperationException("Concepto de retención desconocido.")
        };
        decimal monto = Math.Round(@base * solicitud.Porcentaje / 100m, 2, MidpointRounding.AwayFromZero);
        return new Retencion(solicitud.Concepto, Nombre(solicitud.Concepto),
            solicitud.Porcentaje, R2(@base), monto);
    }

    private static decimal R2(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);
}

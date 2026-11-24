using System.Globalization;
using System.Text.Json;
using GestionPymes.Application.Abstractions;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;

namespace GestionPymes.Infrastructure.Facturacion;

/// <summary>
/// Proveedor local de prueba. Genera un CAE ficticio con prefijo SIM y deja el
/// comprobante en estado Pendiente: nunca debe presentarse como un CAE de AFIP.
/// </summary>
public sealed class FacturadorSimulado : IFacturadorElectronico
{
    public Result Emitir(ComprobanteElectronico comprobante, EmpresaConfig empresa)
    {
        ArgumentNullException.ThrowIfNull(comprobante);

        string marcaTiempo = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
        comprobante.CAE = "SIM" + marcaTiempo + comprobante.Numero.ToString("D6", CultureInfo.InvariantCulture);
        comprobante.CAEFchVto = null;
        comprobante.Estado = EstadoElectronico.Pendiente;
        comprobante.QR = FacturacionElectronicaService.GenerarQr(comprobante);
        comprobante.ResponseJson = JsonSerializer.Serialize(new
        {
            proveedor = "Simulado",
            cae = comprobante.CAE,
            esCaeReal = false,
            estado = EstadoElectronico.Pendiente.ToString(),
            aviso = "CAE simulado generado localmente; no es un CAE válido emitido por AFIP."
        });

        return Result.Ok();
    }
}

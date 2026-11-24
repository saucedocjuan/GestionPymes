using GestionPymes.Domain.Entities;

namespace GestionPymes.Application.Abstractions;

/// <summary>Proveedor de comprobantes electrónicos (simulado o AFIP real).</summary>
public interface IFacturadorElectronico
{
    Result Emitir(ComprobanteElectronico comprobante, EmpresaConfig empresa);
}

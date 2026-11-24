using System.Globalization;
using System.Text;
using System.Text.Json;
using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

/// <summary>Emisión de facturas y notas electrónicas mediante un proveedor inyectado.</summary>
public sealed class FacturacionElectronicaService : ServicioBase
{
    private static readonly object CandadoNumeracion = new();
    private readonly IFacturadorElectronico _facturador;

    public FacturacionElectronicaService(
        IUnitOfWork uow,
        ICurrentUser usuario,
        IClock reloj,
        IFacturadorElectronico facturador) : base(uow, usuario, reloj)
    {
        _facturador = facturador ?? throw new ArgumentNullException(nameof(facturador));
    }

    public Result EmitirFactura(int facturaId)
    {
        var autorizacion = Autorizar(Modulo.Facturacion, Accion.Crear);
        if (!autorizacion) return autorizacion;

        var factura = UoW.Facturas.ObtenerBloqueado(facturaId);
        if (factura is null) return Result.Fallo("No se encontró la factura.");
        if (factura.Estado == EstadoComprobante.Anulada)
            return Result.Fallo("No se puede emitir electrónicamente una factura anulada.");
        if (YaTieneComprobante(facturaId, TipoComprobanteFE.Factura) || factura.Electronico != EstadoElectronico.NoRequerido)
            return Result.Fallo("La factura ya fue electronizada.");
        if (factura.Total <= 0)
            return Result.Fallo("La factura no tiene un total válido para facturar electrónicamente.");

        return Emitir(factura, TipoComprobanteFE.Factura, R2(factura.Total), R2(factura.TotalIva),
            string.Empty, Accion.Crear);
    }

    public Result EmitirNota(int facturaId, TipoComprobanteFE tipo, decimal importe, string motivo)
    {
        var autorizacion = Autorizar(Modulo.Facturacion, Accion.Editar);
        if (!autorizacion) return autorizacion;

        if (tipo is not (TipoComprobanteFE.NotaCredito or TipoComprobanteFE.NotaDebito))
            return Result.Fallo("El tipo debe ser NotaCredito o NotaDebito.");
        if (importe <= 0)
            return Result.Fallo("El importe de la nota debe ser mayor que cero.");
        if (string.IsNullOrWhiteSpace(motivo))
            return Result.Fallo("Debe indicar el motivo de la nota.");

        var factura = UoW.Facturas.ObtenerBloqueado(facturaId);
        if (factura is null) return Result.Fallo("No se encontró la factura.");
        if (factura.Estado == EstadoComprobante.Anulada)
            return Result.Fallo("No se puede emitir una nota electrónica de una factura anulada.");

        // ARQ-07: el IVA de la nota se deriva de la operación original.
        // El importe de la factura incluye el IVA, por eso se prorratea sobre
        // factura.Total y se limita al IVA ya declarado en ese comprobante.
        decimal iva = factura.Total > 0m
            ? R2(Math.Min(factura.TotalIva, factura.TotalIva * R2(importe) / factura.Total))
            : 0m;
        return Emitir(factura, tipo, R2(importe), iva, motivo.Trim(), Accion.Editar);
    }

    public IReadOnlyList<ComprobanteElectronico> Listar() => Autorizar(Modulo.Facturacion, Accion.Leer)
        ? UoW.ComprobantesFE.Listar().OrderByDescending(c => c.Fecha).ThenByDescending(c => c.Id).ToList()
        : Array.Empty<ComprobanteElectronico>();

    /// <summary>Normaliza un CUIT argentino; devuelve null si el documento no lo es.</summary>
    public static string? CuitValido(string? documento)
    {
        string digits = new((documento ?? string.Empty).Where(char.IsDigit).ToArray());
        if (digits.Length != 11) return null;

        int[] pesos = { 5, 4, 3, 2, 9, 8, 7, 6, 5, 4 };
        int suma = 0;
        for (int i = 0; i < pesos.Length; i++)
            suma += (digits[i] - '0') * pesos[i];

        int verificador = (11 - suma % 11) % 11;
        if (verificador == 10) verificador = 9; // regla especial de AFIP
        return digits[10] - '0' == verificador ? digits : null;
    }

    public static string GenerarQr(ComprobanteElectronico c)
    {
        ArgumentNullException.ThrowIfNull(c);

        var datos = new
        {
            ver = 1,
            fecha = c.Fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            cuit = c.CuitEmisor,
            puntoVta = c.PuntoVenta,
            tipo = CodigoAfip(c.Tipo),
            nro = c.Numero,
            importe = Math.Round(c.Importe, 2, MidpointRounding.AwayFromZero),
            cuitDoc = string.IsNullOrWhiteSpace(c.DocumentoCliente) ? c.CuitCliente : c.DocumentoCliente
        };

        string json = JsonSerializer.Serialize(datos);
        return "https://www.afip.gob.ar/fe/qr/?p=" + Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
    }

    private Result Emitir(Factura factura, TipoComprobanteFE tipo, decimal importe, decimal totalIva,
        string motivo, Accion accion)
    {
        var empresa = UoW.Empresa.Listar().FirstOrDefault() ?? new EmpresaConfig();
        int puntoVenta = empresa.PuntoVenta > 0 ? empresa.PuntoVenta : 1;
        UoW.BloquearNumeracion("fe-" + puntoVenta.ToString(CultureInfo.InvariantCulture));

        var cliente = UoW.Clientes.Obtener(factura.ClienteId);
        var comprobante = new ComprobanteElectronico
        {
            Tipo = tipo,
            FacturaId = factura.Id,
            PuntoVenta = puntoVenta,
            Numero = SiguienteNumero(puntoVenta),
            Fecha = Reloj.Hoy,
            CuitEmisor = string.IsNullOrWhiteSpace(empresa.CuitFacturador) ? empresa.Cuit : empresa.CuitFacturador,
            DocumentoCliente = cliente?.Documento ?? string.Empty,
            // ARQ-07: el documento del cliente puede ser DNI u otro tipo;
            // sólo se declara como CUIT si valida los 11 dígitos y el dígito verificador.
            CuitCliente = CuitValido(cliente?.Documento) ?? string.Empty,
            RazonSocialCliente = cliente is null ? factura.ClienteNombre : cliente.RazonSocial,
            Importe = importe,
            TotalIva = totalIva,
            Estado = EstadoElectronico.Pendiente,
            Motivo = motivo
        };

        if (tipo is TipoComprobanteFE.NotaCredito or TipoComprobanteFE.NotaDebito)
        {
            comprobante.ComprobanteOrigenId = UoW.ComprobantesFE.Listar()
                .Where(c => c.FacturaId == factura.Id && c.Tipo == TipoComprobanteFE.Factura)
                .OrderByDescending(c => c.Id)
                .Select(c => (int?)c.Id)
                .FirstOrDefault();
        }

        comprobante.RequestJson = JsonSerializer.Serialize(new
        {
            tipo = comprobante.Tipo.ToString(),
            puntoVenta = comprobante.PuntoVenta,
            numero = comprobante.Numero,
            fecha = comprobante.Fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            documento = comprobante.DocumentoCliente,
            cuit = comprobante.CuitCliente,
            razonSocial = comprobante.RazonSocialCliente,
            cuitEmisor = comprobante.CuitEmisor,
            importe = comprobante.Importe,
            totalIva = comprobante.TotalIva,
            motivo = comprobante.Motivo,
            comprobanteOrigenId = comprobante.ComprobanteOrigenId
        });

        try
        {
            var resultado = _facturador.Emitir(comprobante, empresa);
            if (!resultado.Exito)
                comprobante.Estado = EstadoElectronico.Rechazado;
            else
            {
                if (comprobante.Estado == EstadoElectronico.NoRequerido)
                    comprobante.Estado = EstadoElectronico.Pendiente;
                factura.Electronico = comprobante.Estado;
                UoW.Facturas.Actualizar(factura);
            }

            if (string.IsNullOrWhiteSpace(comprobante.ResponseJson))
            {
                comprobante.ResponseJson = JsonSerializer.Serialize(new
                {
                    exito = resultado.Exito,
                    error = resultado.Error,
                    estado = comprobante.Estado.ToString(),
                    cae = comprobante.CAE,
                    qr = comprobante.QR
                });
            }

            UoW.ComprobantesFE.Agregar(comprobante);
            Auditar(Modulo.Facturacion, accion, "ComprobanteElectronico", comprobante.Id,
                $"{comprobante.Tipo} N° {comprobante.Numero} · {comprobante.Importe.ToString("C2", CultureInfo.CurrentCulture)}");
            UoW.GuardarCambios();
            return resultado;
        }
        catch (Exception ex)
        {
            UoW.DescartarCambios();
            return Result.Fallo($"No se pudo completar la facturación electrónica: {ex.Message}");
        }
    }

    private bool YaTieneComprobante(int facturaId, TipoComprobanteFE tipo) => UoW.ComprobantesFE.Listar()
        .Any(c => c.FacturaId == facturaId && c.Tipo == tipo && c.Estado != EstadoElectronico.Rechazado);

    private long SiguienteNumero(int puntoVenta)
    {
        lock (CandadoNumeracion)
        {
            return UoW.ComprobantesFE.Listar()
                .Where(c => c.PuntoVenta == puntoVenta)
                .Select(c => c.Numero)
                .DefaultIfEmpty(0L)
                .Max() + 1;
        }
    }

    private static int CodigoAfip(TipoComprobanteFE tipo) => tipo switch
    {
        TipoComprobanteFE.Factura => 1,
        TipoComprobanteFE.NotaDebito => 2,
        TipoComprobanteFE.NotaCredito => 3,
        _ => 1
    };
}

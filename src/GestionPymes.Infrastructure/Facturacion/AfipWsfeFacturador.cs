using System.Globalization;
using System.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using GestionPymes.Application.Abstractions;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;

namespace GestionPymes.Infrastructure.Facturacion;

/// <summary>
/// Proveedor real AFIP: firma un LoginTicketRequest con el certificado X.509,
/// obtiene token/sign de WSAA y solicita el CAE mediante WSFEv1 (FECAESolicitar).
/// No genera CAE locales: si la solicitud no se completa, devuelve un error.
/// </summary>
public sealed class AfipWsfeFacturador : IFacturadorElectronico
{
    private const string WsaaUrl = "https://wsaa.afip.gov.ar/ws/services/LoginCms";
    private const string WsfeUrl = "https://servicios1.afip.gov.ar/wsfev1/service.asmx";
    private const string PrefijoError = "El proveedor AFIP real requiere certificado y no se pudo completar la solicitud: ";

    private static readonly HttpClient ClienteCompartido = new() { Timeout = TimeSpan.FromSeconds(20) };
    private readonly HttpClient _cliente;

    public AfipWsfeFacturador() : this(ClienteCompartido) { }

    public AfipWsfeFacturador(HttpClient cliente) =>
        _cliente = cliente ?? throw new ArgumentNullException(nameof(cliente));

    public Result Emitir(ComprobanteElectronico comprobante, EmpresaConfig empresa)
    {
        ArgumentNullException.ThrowIfNull(comprobante);
        ArgumentNullException.ThrowIfNull(empresa);

        try
        {
            return EmitirInterno(comprobante, empresa);
        }
        catch (Exception ex)
        {
            return Fallo("no se pudo completar la solicitud: " + ex.Message);
        }
    }

    private Result EmitirInterno(ComprobanteElectronico comprobante, EmpresaConfig empresa)
    {
        if (string.IsNullOrWhiteSpace(empresa.CertificadoPath))
            return Fallo("no se configuró la ruta del certificado X.509 (CertificadoPath).");
        if (!File.Exists(empresa.CertificadoPath))
            return Fallo($"no se encontró el certificado X.509 en '{empresa.CertificadoPath}'.");

        string? pin = Environment.GetEnvironmentVariable("GESTIONPYMES_AFIP_PIN");
        X509Certificate2 certificado;
        try
        {
            certificado = new X509Certificate2(
                empresa.CertificadoPath,
                string.IsNullOrEmpty(pin) ? null : pin,
                // SEC-10: la clave se usa para firmar en memoria; no se persiste
                // ni se marca como exportable.
                X509KeyStorageFlags.EphemeralKeySet);
        }
        catch (Exception ex)
        {
            return Fallo($"no se pudo cargar el certificado X.509: {ex.Message}");
        }

        using (certificado)
        {
            using RSA? clavePrivada = certificado.GetRSAPrivateKey();
            if (clavePrivada is null)
                return Fallo("el certificado no contiene una clave privada RSA válida para firmar el LoginTicketRequest.");

            string cuit = string.IsNullOrWhiteSpace(empresa.CuitFacturador) ? empresa.Cuit : empresa.CuitFacturador;
            if (string.IsNullOrWhiteSpace(cuit))
                return Fallo("no se configuró el CUIT del facturador (CuitFacturador o Cuit).");

            string cms = CrearLoginTicketCms(clavePrivada, certificado);
            var (token, sign) = ObtenerCredenciales(cms);
            string solicitud = CrearSolicitudCae(comprobante, token, sign);
            string respuesta = EnviarSoap(WsfeUrl, solicitud);
            AplicarRespuestaCae(respuesta, comprobante);
            return Result.Ok();
        }
    }

    private static Result Fallo(string detalle) => Result.Fallo(PrefijoError + detalle);

    private static string CrearLoginTicketCms(RSA clavePrivada, X509Certificate2 certificado)
    {
        long uniqueId = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string generacion = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        string expiracion = DateTime.UtcNow.AddMinutes(10).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

        string xml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
            "<loginTicketRequest version=\"1.0\">" +
            "<header>" +
            $"<uniqueId>{uniqueId.ToString(CultureInfo.InvariantCulture)}</uniqueId>" +
            $"<generationTime>{generacion}</generationTime>" +
            $"<expirationTime>{expiracion}</expirationTime>" +
            "</header>" +
            "<service>wsfe</service>" +
            "</loginTicketRequest>";

        var documento = new XmlDocument { PreserveWhitespace = true };
        documento.LoadXml(xml);

        var firmante = new SignedXml(documento) { SigningKey = clavePrivada };
        firmante.SignedInfo!.CanonicalizationMethod = SignedXml.XmlDsigC14NTransformUrl;
        firmante.SignedInfo.SignatureMethod = SignedXml.XmlDsigRSASHA1Url;

        var referencia = new Reference(string.Empty) { DigestMethod = SignedXml.XmlDsigSHA1Url };
        referencia.AddTransform(new XmlDsigEnvelopedSignatureTransform());
        referencia.AddTransform(new XmlDsigC14NTransform());
        firmante.AddReference(referencia);

        var infoClave = new KeyInfo();
        infoClave.AddClause(new KeyInfoX509Data(certificado));
        firmante.KeyInfo = infoClave;

        firmante.ComputeSignature();
        XmlElement firma = firmante.GetXml();
        documento.DocumentElement!.AppendChild(documento.ImportNode(firma, true));
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(documento.OuterXml));
    }

    private (string Token, string Sign) ObtenerCredenciales(string cms)
    {
        XNamespace wsaa = "http://wsaa.view.sua.dvadac.desein.afip.gov.ar";
        var solicitud = new XElement(wsaa + "loginCms",
            new XElement(wsaa + "in0", SecurityElement.Escape(cms)));

        string respuesta = EnviarSoap(WsaaUrl, solicitud.ToString(SaveOptions.DisableFormatting));
        var documento = XDocument.Parse(respuesta);
        string? token = ValorLocal(documento, "token");
        string? sign = ValorLocal(documento, "sign");

        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(sign))
            throw new InvalidOperationException("WSAA no devolvió token y sign. " + ResumenError(respuesta));

        return (token, sign);
    }

    private static string CrearSolicitudCae(ComprobanteElectronico comprobante, string token, string sign)
    {
        XNamespace ns = "http://service.wsfe.gob.ar/";
        decimal iva = Math.Min(Math.Max(0m, comprobante.TotalIva), comprobante.Importe);
        decimal neto = Math.Max(0m, comprobante.Importe - iva);
        string documento = SoloDigitos(string.IsNullOrWhiteSpace(comprobante.DocumentoCliente)
            ? comprobante.CuitCliente
            : comprobante.DocumentoCliente);
        int docTipo = documento.Length == 11 ? 80 : documento.Length > 0 ? 96 : 99;
        long docNro = long.TryParse(documento, NumberStyles.None, CultureInfo.InvariantCulture, out long numeroDoc)
            ? numeroDoc
            : 0L;

        var detalle = new XElement(ns + "FECAEDetRequest",
            new XElement(ns + "Concepto", "1"),
            new XElement(ns + "DocTipo", docTipo.ToString(CultureInfo.InvariantCulture)),
            new XElement(ns + "DocNro", docNro.ToString(CultureInfo.InvariantCulture)),
            new XElement(ns + "CbteDesde", comprobante.Numero.ToString(CultureInfo.InvariantCulture)),
            new XElement(ns + "CbteHasta", comprobante.Numero.ToString(CultureInfo.InvariantCulture)),
            new XElement(ns + "CbteFch", comprobante.Fecha.ToString("yyyyMMdd", CultureInfo.InvariantCulture)),
            new XElement(ns + "ImpTotal", Cadena(comprobante.Importe)),
            new XElement(ns + "ImpTotConc", "0.00"),
            new XElement(ns + "ImpNeto", Cadena(neto)),
            new XElement(ns + "ImpOpEx", "0.00"),
            new XElement(ns + "ImpIVA", Cadena(iva)),
            new XElement(ns + "ImpTrib", "0.00"),
            new XElement(ns + "MonId", "PES"),
            new XElement(ns + "MonCotiz", "1.00"));

        if (iva > 0m)
        {
            detalle.Add(new XElement(ns + "Iva",
                new XElement(ns + "AlicIva",
                    new XElement(ns + "Id", "5"),
                    new XElement(ns + "BaseImp", Cadena(neto)),
                    new XElement(ns + "Importe", Cadena(iva)))));
        }

        var solicitud = new XElement(ns + "FECAESolicitar",
            new XElement(ns + "auth",
                new XElement(ns + "token", token),
                new XElement(ns + "sign", sign)),
            new XElement(ns + "feCAEReq",
                new XElement(ns + "feCabReq",
                    new XElement(ns + "CantReg", "1"),
                    new XElement(ns + "PtoVenta", comprobante.PuntoVenta.ToString(CultureInfo.InvariantCulture)),
                    new XElement(ns + "CbteTipo", CodigoComprobante(comprobante.Tipo).ToString(CultureInfo.InvariantCulture))),
                new XElement(ns + "feDetReq", detalle)));

        return solicitud.ToString(SaveOptions.DisableFormatting);
    }

    private static void AplicarRespuestaCae(string xml, ComprobanteElectronico comprobante)
    {
        var documento = XDocument.Parse(xml);
        var errores = Mensajes(documento, "Err");
        if (errores.Count > 0)
            throw new InvalidOperationException("AFIP informó: " + string.Join(" | ", errores));

        var observaciones = Mensajes(documento, "Obs");
        string? resultado = ValorLocal(documento, "Resultado");
        if (!string.Equals(resultado, "A", StringComparison.OrdinalIgnoreCase))
        {
            string detalle = observaciones.Count > 0 ? string.Join(" | ", observaciones) : ResumenError(xml);
            throw new InvalidOperationException("AFIP rechazó la solicitud: " + detalle);
        }

        string? cae = ValorLocal(documento, "CAE");
        if (string.IsNullOrWhiteSpace(cae))
            throw new InvalidOperationException("AFIP no devolvió CAE. " + ResumenError(xml));

        comprobante.CAE = cae;
        string? vencimiento = ValorLocal(documento, "CAEFchVto");
        if (!string.IsNullOrWhiteSpace(vencimiento)
            && DateTime.TryParseExact(vencimiento, "yyyyMMdd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime fechaVto))
        {
            comprobante.CAEFchVto = fechaVto;
        }

        comprobante.Estado = EstadoElectronico.Aprobado;
        comprobante.QR = FacturacionElectronicaService.GenerarQr(comprobante);
        comprobante.ResponseJson = JsonSerializer.Serialize(new
        {
            proveedor = "AFIP WSFEv1",
            cae = comprobante.CAE,
            caeFchVto = comprobante.CAEFchVto?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            estado = comprobante.Estado.ToString(),
            soap = xml
        });
    }

    private string EnviarSoap(string url, string cuerpo)
    {
        string sobre = "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
            "<soapenv:Envelope xmlns:soapenv=\"http://schemas.xmlsoap.org/soap/envelope/\">" +
            "<soapenv:Body>" + cuerpo + "</soapenv:Body>" +
            "</soapenv:Envelope>";

        using var contenido = new StringContent(sobre, Encoding.UTF8, "text/xml");
        using var peticion = new HttpRequestMessage(HttpMethod.Post, url) { Content = contenido };
        peticion.Headers.TryAddWithoutValidation("SOAPAction", "\"\"");

        using var respuesta = _cliente.SendAsync(peticion).GetAwaiter().GetResult();
        string xml = respuesta.Content.ReadAsStringAsync().GetAwaiter().GetResult();

        if (!respuesta.IsSuccessStatusCode)
            throw new InvalidOperationException(
                $"HTTP {(int)respuesta.StatusCode} al invocar {url}. {ResumenError(xml)}");

        if (xml.Contains("faultstring", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("El servicio SOAP devolvió un fault. " + ResumenError(xml));

        return xml;
    }

    private static string Cadena(decimal valor) => valor.ToString("0.00", CultureInfo.InvariantCulture);

    private static string SoloDigitos(string valor) => new((valor ?? string.Empty).Where(char.IsDigit).ToArray());

    private static int CodigoComprobante(TipoComprobanteFE tipo) => tipo switch
    {
        TipoComprobanteFE.Factura => 1,
        TipoComprobanteFE.NotaDebito => 2,
        TipoComprobanteFE.NotaCredito => 3,
        _ => 1
    };

    private static string? ValorLocal(XContainer contenedor, string nombre) => contenedor.Descendants()
        .FirstOrDefault(e => string.Equals(e.Name.LocalName, nombre, StringComparison.Ordinal))?.Value.Trim();

    private static IReadOnlyList<string> Mensajes(XContainer contenedor, string nombre) => contenedor.Descendants()
        .Where(e => string.Equals(e.Name.LocalName, nombre, StringComparison.Ordinal))
        .Select(e => ValorLocal(e, "Msg") ?? e.Value.Trim())
        .Where(mensaje => mensaje.Length > 0)
        .Distinct(StringComparer.Ordinal)
        .ToArray();

    private static string ResumenError(string xml)
    {
        string texto = xml.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return texto.Length <= 500 ? texto : texto[..500] + "...";
    }
}

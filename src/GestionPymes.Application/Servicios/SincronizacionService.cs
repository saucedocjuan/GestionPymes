using System.Text;
using System.Text.Json;
using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Common;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

/// <summary>DTO mínimo de cliente para la sincronización entre sucursales.</summary>
public sealed class ClienteSyncDto
{
    public int Id { get; set; }
    public string RazonSocial { get; set; } = string.Empty;
    public string Documento { get; set; } = string.Empty;
    public string Telefono { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string CondicionIva { get; set; } = "Consumidor Final";
    public decimal LimiteCredito { get; set; }
    public bool Activo { get; set; } = true;
}

/// <summary>DTO mínimo de proveedor para la sincronización entre sucursales.</summary>
public sealed class ProveedorSyncDto
{
    public int Id { get; set; }
    public string RazonSocial { get; set; } = string.Empty;
    public string Documento { get; set; } = string.Empty;
    public string Telefono { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public bool Activo { get; set; } = true;
}

/// <summary>DTO mínimo de producto para la sincronización entre sucursales.</summary>
public sealed class ProductoSyncDto
{
    public int Id { get; set; }
    public string Codigo { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public string Descripcion { get; set; } = string.Empty;
    public string Unidad { get; set; } = "un";
    public decimal PrecioCompra { get; set; }
    public decimal PrecioVenta { get; set; }
    public decimal Stock { get; set; }
    public decimal StockMinimo { get; set; }
    public decimal AlicuotaIva { get; set; } = 21m;
    public bool Activo { get; set; } = true;
}

/// <summary>Bulto intercambiado por /api/sync/pull y /api/sync/push.</summary>
public sealed class SincronizacionPayload
{
    /// <summary>Partición destino (MULTI-01). 1 = empresa existente antes de esta versión.</summary>
    public int EmpresaId { get; set; } = ContextoEmpresa.Principal;
    public string Sucursal { get; set; } = string.Empty;
    public List<ClienteSyncDto> Clientes { get; set; } = new();
    public List<ProveedorSyncDto> Proveedores { get; set; } = new();
    public List<ProductoSyncDto> Productos { get; set; } = new();
}

/// <summary>
/// Sincronización con la API central. Usa X-Api-Key y upsert por clave natural para no duplicar filas.
/// Límite honesto: no resuelve conflictos de edición simultánea de la misma entidad.
/// AUD-16: las variantes Async aceptan cancelación y tienen timeout propio.
/// </summary>
public sealed class SincronizacionService : ServicioBase
{
    private static readonly TimeSpan EsperaMaxima = TimeSpan.FromSeconds(30);
    private static readonly HttpClient ClienteHttp = new();
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public SincronizacionService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj) : base(uow, usuario, reloj) { }

    /// <summary>Compatibilidad con llamadores síncronos; la UI usa las variantes Async.</summary>
    public Result Subir(string apiUrl, string apiKey, string sucursalCodigo) =>
        SubirAsync(apiUrl, apiKey, sucursalCodigo).GetAwaiter().GetResult();

    public Result Bajar(string apiUrl, string apiKey, string sucursalCodigo) =>
        BajarAsync(apiUrl, apiKey, sucursalCodigo).GetAwaiter().GetResult();

    public async Task<Result> SubirAsync(string apiUrl, string apiKey, string sucursalCodigo,
        CancellationToken cancelacion = default)
    {
        var autorizacion = Autorizar(Modulo.Sucursales, Accion.Editar);
        if (!autorizacion) return autorizacion;
        var validacion = Validar(apiUrl, apiKey, sucursalCodigo);
        if (!validacion) return validacion;

        var payload = new SincronizacionPayload
        {
            EmpresaId = Usuario.Autenticado ? Usuario.EmpresaId : ContextoEmpresa.Id,
            Sucursal = sucursalCodigo.Trim(),
            Clientes = UoW.Clientes.Listar().Select(c => new ClienteSyncDto
            {
                Id = c.Id, RazonSocial = c.RazonSocial, Documento = c.Documento,
                Telefono = c.Telefono, Email = c.Email, CondicionIva = c.CondicionIva,
                LimiteCredito = c.LimiteCredito, Activo = c.Activo
            }).ToList(),
            Proveedores = UoW.Proveedores.Listar().Select(p => new ProveedorSyncDto
            {
                Id = p.Id, RazonSocial = p.RazonSocial, Documento = p.Documento,
                Telefono = p.Telefono, Email = p.Email, Activo = p.Activo
            }).ToList(),
            Productos = UoW.Productos.Listar().Select(p => new ProductoSyncDto
            {
                Id = p.Id, Codigo = p.Codigo, Nombre = p.Nombre, Descripcion = p.Descripcion,
                Unidad = p.Unidad, PrecioCompra = p.PrecioCompra, PrecioVenta = p.PrecioVenta,
                Stock = p.Stock, StockMinimo = p.StockMinimo, AlicuotaIva = p.AlicuotaIva,
                Activo = p.Activo
            }).ToList()
        };

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancelacion);
            cts.CancelAfter(EsperaMaxima);
            using var solicitud = new HttpRequestMessage(HttpMethod.Post, Url(apiUrl, "/api/sync/push"));
            solicitud.Headers.Add("X-Api-Key", apiKey.Trim());
            solicitud.Content = new StringContent(JsonSerializer.Serialize(payload, Json), Encoding.UTF8, "application/json");
            using var respuesta = await ClienteHttp.SendAsync(solicitud, cts.Token).ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                return await FalloHttp(respuesta, cts.Token).ConfigureAwait(false);
            return RegistrarSincronizacion(sucursalCodigo,
                $"Subida: {payload.Clientes.Count} clientes, {payload.Proveedores.Count} proveedores, {payload.Productos.Count} productos.");
        }
        catch (OperationCanceledException) when (cancelacion.IsCancellationRequested)
        {
            UoW.DescartarCambios();
            return Result.Fallo("Sincronización cancelada por el usuario.");
        }
        catch (OperationCanceledException)
        {
            UoW.DescartarCambios();
            return Result.Fallo("Tiempo de espera agotado al contactar la API (30 s).");
        }
        catch (Exception ex) when (EsErrorDeSync(ex))
        {
            UoW.DescartarCambios();
            return Result.Fallo("No se pudo subir la sincronización: " + ex.Message);
        }
    }

    public async Task<Result> BajarAsync(string apiUrl, string apiKey, string sucursalCodigo,
        CancellationToken cancelacion = default)
    {
        var autorizacion = Autorizar(Modulo.Sucursales, Accion.Editar);
        if (!autorizacion) return autorizacion;
        var validacion = Validar(apiUrl, apiKey, sucursalCodigo);
        if (!validacion) return validacion;

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancelacion);
            cts.CancelAfter(EsperaMaxima);
            var consulta = "/api/sync/pull?sucursal=" + Uri.EscapeDataString(sucursalCodigo.Trim());
            using var solicitud = new HttpRequestMessage(HttpMethod.Get, Url(apiUrl, consulta));
            solicitud.Headers.Add("X-Api-Key", apiKey.Trim());
            using var respuesta = await ClienteHttp.SendAsync(solicitud, cts.Token).ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                return await FalloHttp(respuesta, cts.Token).ConfigureAwait(false);

            var cuerpo = await respuesta.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            var recibido = JsonSerializer.Deserialize<SincronizacionPayload>(cuerpo, Json)
                ?? throw new InvalidOperationException("La API devolvió un cuerpo vacío.");

            int clientes = SincronizacionUpserts.Clientes(UoW, recibido.Clientes ?? new());
            int proveedores = SincronizacionUpserts.Proveedores(UoW, recibido.Proveedores ?? new());
            int productos = SincronizacionUpserts.Productos(UoW, recibido.Productos ?? new());
            return RegistrarSincronizacion(sucursalCodigo,
                $"Bajada: {clientes} clientes, {proveedores} proveedores, {productos} productos.");
        }
        catch (OperationCanceledException) when (cancelacion.IsCancellationRequested)
        {
            UoW.DescartarCambios();
            return Result.Fallo("Sincronización cancelada por el usuario.");
        }
        catch (OperationCanceledException)
        {
            UoW.DescartarCambios();
            return Result.Fallo("Tiempo de espera agotado al contactar la API (30 s).");
        }
        catch (Exception ex) when (EsErrorDeSync(ex))
        {
            UoW.DescartarCambios();
            return Result.Fallo("No se pudo bajar la sincronización: " + ex.Message);
        }
    }

    private Result RegistrarSincronizacion(string sucursalCodigo, string detalle)
    {
        var codigo = sucursalCodigo.Trim();
        var sucursal = UoW.Sucursales.Listar()
            .FirstOrDefault(s => s.Codigo.Equals(codigo, StringComparison.OrdinalIgnoreCase));
        if (sucursal == null)
        {
            sucursal = new Sucursal { Codigo = codigo, Nombre = codigo, Activo = true };
            UoW.Sucursales.Agregar(sucursal);
        }
        sucursal.UltimaSincronizacion = Reloj.Ahora;
        UoW.Sucursales.Actualizar(sucursal);
        Auditar(Modulo.Sucursales, Accion.Editar, "Sucursal", sucursal.Id, detalle);
        UoW.GuardarCambios();
        return Result.Ok();
    }

    private static Result Validar(string apiUrl, string apiKey, string sucursalCodigo)
    {
        if (string.IsNullOrWhiteSpace(apiUrl)) return Result.Fallo("La URL de la API es obligatoria.");
        if (string.IsNullOrWhiteSpace(apiKey)) return Result.Fallo("La clave de API es obligatoria.");
        if (string.IsNullOrWhiteSpace(sucursalCodigo)) return Result.Fallo("El código de sucursal es obligatorio.");
        return Result.Ok();
    }

    /// <summary>Lectura de sucursales con permiso (AUD-10): la UI no toca el repositorio.</summary>
    public IReadOnlyList<Sucursal> ListarSucursales() => Autorizar(Modulo.Sucursales, Accion.Leer)
        ? UoW.Sucursales.Listar().OrderBy(s => s.Codigo).ToList() : Array.Empty<Sucursal>();

    public Sucursal? ObtenerSucursal(int id) => Autorizar(Modulo.Sucursales, Accion.Leer)
        ? UoW.Sucursales.Obtener(id) : null;

    private static string Url(string apiUrl, string ruta) =>
        apiUrl.Trim().TrimEnd('/') + (ruta.StartsWith('/') ? ruta : "/" + ruta);

    private static async Task<Result> FalloHttp(HttpResponseMessage respuesta, CancellationToken cancelacion)
    {
        var cuerpo = respuesta.Content == null ? string.Empty :
            await respuesta.Content.ReadAsStringAsync(cancelacion).ConfigureAwait(false);
        cuerpo = cuerpo.Trim();
        if (cuerpo.Length > 300) cuerpo = cuerpo[..300] + "…";
        var estado = (int)respuesta.StatusCode;
        var motivo = respuesta.ReasonPhrase ?? "sin motivo";
        return Result.Fallo($"HTTP {estado} ({motivo}): {cuerpo}");
    }

    private static bool EsErrorDeSync(Exception ex) =>
        ex is HttpRequestException or TaskCanceledException or JsonException
            or InvalidOperationException or ArgumentException or FormatException;
}

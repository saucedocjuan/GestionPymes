using System.Text;
using System.Text.Json;
using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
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
    public string Sucursal { get; set; } = string.Empty;
    public List<ClienteSyncDto> Clientes { get; set; } = new();
    public List<ProveedorSyncDto> Proveedores { get; set; } = new();
    public List<ProductoSyncDto> Productos { get; set; } = new();
}

/// <summary>
/// Sincronización con la API central. Usa X-Api-Key y upsert por Id para no duplicar filas.
/// Límite honesto: no resuelve conflictos de edición simultánea de la misma entidad.
/// </summary>
public sealed class SincronizacionService : ServicioBase
{
    private static readonly HttpClient ClienteHttp = new();
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public SincronizacionService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj) : base(uow, usuario, reloj) { }

    public Result Subir(string apiUrl, string apiKey, string sucursalCodigo)
    {
        var autorizacion = Autorizar(Modulo.Sucursales, Accion.Editar);
        if (!autorizacion) return autorizacion;
        var validacion = Validar(apiUrl, apiKey, sucursalCodigo);
        if (!validacion) return validacion;

        var payload = new SincronizacionPayload
        {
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
            using var solicitud = new HttpRequestMessage(HttpMethod.Post, Url(apiUrl, "/api/sync/push"));
            solicitud.Headers.Add("X-Api-Key", apiKey.Trim());
            solicitud.Content = new StringContent(JsonSerializer.Serialize(payload, Json), Encoding.UTF8, "application/json");
            using var respuesta = EnviarAsync(solicitud).GetAwaiter().GetResult();
            if (!respuesta.IsSuccessStatusCode) return FalloHttp(respuesta);
            return RegistrarSincronizacion(sucursalCodigo,
                $"Subida: {payload.Clientes.Count} clientes, {payload.Proveedores.Count} proveedores, {payload.Productos.Count} productos.");
        }
        catch (Exception ex) when (EsErrorDeSync(ex))
        {
            UoW.DescartarCambios();
            return Result.Fallo("No se pudo subir la sincronización: " + ex.Message);
        }
    }

    public Result Bajar(string apiUrl, string apiKey, string sucursalCodigo)
    {
        var autorizacion = Autorizar(Modulo.Sucursales, Accion.Editar);
        if (!autorizacion) return autorizacion;
        var validacion = Validar(apiUrl, apiKey, sucursalCodigo);
        if (!validacion) return validacion;

        try
        {
            var consulta = "/api/sync/pull?sucursal=" + Uri.EscapeDataString(sucursalCodigo.Trim());
            using var solicitud = new HttpRequestMessage(HttpMethod.Get, Url(apiUrl, consulta));
            solicitud.Headers.Add("X-Api-Key", apiKey.Trim());
            using var respuesta = EnviarAsync(solicitud).GetAwaiter().GetResult();
            if (!respuesta.IsSuccessStatusCode) return FalloHttp(respuesta);

            var cuerpo = respuesta.Content.ReadAsStringAsync().ConfigureAwait(false).GetAwaiter().GetResult();
            var recibido = JsonSerializer.Deserialize<SincronizacionPayload>(cuerpo, Json)
                ?? throw new InvalidOperationException("La API devolvió un cuerpo vacío.");

            int clientes = UpsertClientes(recibido.Clientes ?? new());
            int proveedores = UpsertProveedores(recibido.Proveedores ?? new());
            int productos = UpsertProductos(recibido.Productos ?? new());
            return RegistrarSincronizacion(sucursalCodigo,
                $"Bajada: {clientes} clientes, {proveedores} proveedores, {productos} productos.");
        }
        catch (Exception ex) when (EsErrorDeSync(ex))
        {
            UoW.DescartarCambios();
            return Result.Fallo("No se pudo bajar la sincronización: " + ex.Message);
        }
    }

    private int UpsertClientes(IEnumerable<ClienteSyncDto> dto)
    {
        int contador = 0;
        var vistos = new HashSet<int>();
        foreach (var item in dto)
        {
            if (item.Id > 0 && !vistos.Add(item.Id)) continue;
            var actual = UoW.Clientes.Obtener(item.Id);
            var entidad = actual ?? new Cliente { Id = item.Id };
            entidad.Id = item.Id;
            entidad.RazonSocial = item.RazonSocial ?? string.Empty;
            entidad.Documento = item.Documento ?? string.Empty;
            entidad.Telefono = item.Telefono ?? string.Empty;
            entidad.Email = item.Email ?? string.Empty;
            entidad.CondicionIva = string.IsNullOrWhiteSpace(item.CondicionIva) ? "Consumidor Final" : item.CondicionIva;
            entidad.LimiteCredito = R2(item.LimiteCredito);
            entidad.Activo = item.Activo;
            if (actual == null) UoW.Clientes.Agregar(entidad);
            else UoW.Clientes.Actualizar(entidad);
            contador++;
        }
        return contador;
    }

    private int UpsertProveedores(IEnumerable<ProveedorSyncDto> dto)
    {
        int contador = 0;
        var vistos = new HashSet<int>();
        foreach (var item in dto)
        {
            if (item.Id > 0 && !vistos.Add(item.Id)) continue;
            var actual = UoW.Proveedores.Obtener(item.Id);
            var entidad = actual ?? new Proveedor { Id = item.Id };
            entidad.Id = item.Id;
            entidad.RazonSocial = item.RazonSocial ?? string.Empty;
            entidad.Documento = item.Documento ?? string.Empty;
            entidad.Telefono = item.Telefono ?? string.Empty;
            entidad.Email = item.Email ?? string.Empty;
            entidad.Activo = item.Activo;
            if (actual == null) UoW.Proveedores.Agregar(entidad);
            else UoW.Proveedores.Actualizar(entidad);
            contador++;
        }
        return contador;
    }

    private int UpsertProductos(IEnumerable<ProductoSyncDto> dto)
    {
        int contador = 0;
        var vistos = new HashSet<int>();
        foreach (var item in dto)
        {
            if (item.Id > 0 && !vistos.Add(item.Id)) continue;
            var actual = UoW.Productos.Obtener(item.Id);
            var entidad = actual ?? new Producto { Id = item.Id };
            entidad.Id = item.Id;
            entidad.Codigo = item.Codigo ?? string.Empty;
            entidad.Nombre = item.Nombre ?? string.Empty;
            entidad.Descripcion = item.Descripcion ?? string.Empty;
            entidad.Unidad = string.IsNullOrWhiteSpace(item.Unidad) ? "un" : item.Unidad;
            entidad.PrecioCompra = R2(item.PrecioCompra);
            entidad.PrecioVenta = R2(item.PrecioVenta);
            entidad.Stock = R2(item.Stock);
            entidad.StockMinimo = R2(item.StockMinimo);
            entidad.AlicuotaIva = R2(item.AlicuotaIva);
            entidad.Activo = item.Activo;
            if (actual == null) UoW.Productos.Agregar(entidad);
            else UoW.Productos.Actualizar(entidad);
            contador++;
        }
        return contador;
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

    private static string Url(string apiUrl, string ruta) =>
        apiUrl.Trim().TrimEnd('/') + (ruta.StartsWith('/') ? ruta : "/" + ruta);

    private static async Task<HttpResponseMessage> EnviarAsync(HttpRequestMessage solicitud) =>
        await ClienteHttp.SendAsync(solicitud).ConfigureAwait(false);

    private static Result FalloHttp(HttpResponseMessage respuesta)
    {
        var cuerpo = respuesta.Content?.ReadAsStringAsync().ConfigureAwait(false).GetAwaiter().GetResult() ?? string.Empty;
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

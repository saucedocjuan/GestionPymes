using System.Globalization;
using System.Text.Json;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain.Common;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;
using GestionPymes.Infrastructure.Persistencia;

var builder = WebApplication.CreateBuilder(args);

// Contrato v3: la API central escucha en 5080 salvo que el host defina otra URL.
if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
    builder.WebHost.UseUrls("http://localhost:5080");

var opcionesJson = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true
};

var app = builder.Build();

var cadenaInicial = Environment.GetEnvironmentVariable("GESTIONPYMES_DB");
if (string.IsNullOrWhiteSpace(cadenaInicial))
{
    app.Logger.LogWarning("GESTIONPYMES_DB no está configurada; /api/sync responderá 503 hasta definirla.");
}
else
{
    try
    {
        var aplicadas = MigradorEsquema.Aplicar(cadenaInicial);
        app.Logger.LogInformation("Migraciones aplicadas: {Migraciones}",
            aplicadas.Count == 0 ? "(ninguna nueva)" : string.Join(", ", aplicadas));
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "No se pudieron aplicar las migraciones al arrancar. Revise GESTIONPYMES_DB.");
    }
}

app.Use(async (context, next) =>
{
    if (!context.Request.Path.StartsWithSegments("/api/sync"))
    {
        await next();
        return;
    }

    var clave = Environment.GetEnvironmentVariable("GESTIONPYMES_API_KEY");
    if (string.IsNullOrWhiteSpace(clave))
    {
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        await context.Response.WriteAsync(
            "GESTIONPYMES_API_KEY no está configurada en el servidor. Definala para habilitar /api/sync.");
        return;
    }

    var provista = context.Request.Headers["X-Api-Key"].ToString();
    if (!string.Equals(provista, clave, StringComparison.Ordinal))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsync("X-Api-Key inválida.");
        return;
    }

    await next();
});

app.MapGet("/api/sync/pull", (string? sucursal, string? desde, string? tipo) =>
{
    var cadena = Environment.GetEnvironmentVariable("GESTIONPYMES_DB");
    if (string.IsNullOrWhiteSpace(cadena)) return SinBase();

    DateTime? desdeFecha = null;
    if (!string.IsNullOrWhiteSpace(desde))
    {
        if (!DateOnly.TryParseExact(desde, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var fecha))
            return Results.BadRequest(new { error = "El parámetro desde debe tener formato YYYY-MM-DD." });
        desdeFecha = fecha.ToDateTime(TimeOnly.MinValue);
    }

    var tipoNormalizado = (tipo ?? string.Empty).Trim().ToLowerInvariant();
    if (tipoNormalizado.Length > 0 && tipoNormalizado is not ("clientes" or "proveedores" or "productos"))
        return Results.BadRequest(new { error = "tipo debe ser clientes, proveedores o productos." });

    try
    {
        using var uow = new PostgresUnitOfWork(cadena);
        object respuesta;
        switch (tipoNormalizado)
        {
            case "clientes":
                respuesta = FiltrarPorFecha(uow.Clientes.Listar(), desdeFecha).Select(MapClienteDto).ToList();
                break;
            case "proveedores":
                respuesta = FiltrarPorFecha(uow.Proveedores.Listar(), desdeFecha).Select(MapProveedorDto).ToList();
                break;
            case "productos":
                respuesta = FiltrarPorFecha(uow.Productos.Listar(), desdeFecha).Select(MapProductoDto).ToList();
                break;
            default:
                // Sin tipo se devuelven los tres bloques; así Bajar() hace una sola llamada.
                respuesta = new SincronizacionPayload
                {
                    Sucursal = sucursal ?? string.Empty,
                    Clientes = FiltrarPorFecha(uow.Clientes.Listar(), desdeFecha).Select(MapClienteDto).ToList(),
                    Proveedores = FiltrarPorFecha(uow.Proveedores.Listar(), desdeFecha).Select(MapProveedorDto).ToList(),
                    Productos = FiltrarPorFecha(uow.Productos.Listar(), desdeFecha).Select(MapProductoDto).ToList()
                };
                break;
        }
        return Results.Json(respuesta, opcionesJson);
    }
    catch (Exception ex)
    {
        return ErrorServidor("No se pudo leer la sincronización.", ex);
    }
});

app.MapPost("/api/sync/push", async (HttpContext context) =>
{
    var cadena = Environment.GetEnvironmentVariable("GESTIONPYMES_DB");
    if (string.IsNullOrWhiteSpace(cadena)) return SinBase();

    SincronizacionPayload? payload;
    try
    {
        using var lector = new StreamReader(context.Request.Body);
        var cuerpo = await lector.ReadToEndAsync();
        payload = JsonSerializer.Deserialize<SincronizacionPayload>(cuerpo, opcionesJson);
    }
    catch (JsonException ex)
    {
        return Results.BadRequest(new { error = "JSON inválido: " + ex.Message });
    }
    if (payload == null)
        return Results.BadRequest(new { error = "El cuerpo de la petición está vacío." });

    PostgresUnitOfWork? uow = null;
    try
    {
        uow = new PostgresUnitOfWork(cadena);
        int clientes = UpsertClientes(uow, payload.Clientes ?? new());
        int proveedores = UpsertProveedores(uow, payload.Proveedores ?? new());
        int productos = UpsertProductos(uow, payload.Productos ?? new());
        uow.GuardarCambios();
        return Results.Json(new
        {
            ok = true,
            sucursal = payload.Sucursal,
            clientes,
            proveedores,
            productos,
            aplicadoEn = DateTime.UtcNow
        }, opcionesJson);
    }
    catch (Exception ex)
    {
        uow?.DescartarCambios();
        return ErrorServidor("No se pudo aplicar la sincronización.", ex);
    }
    finally
    {
        uow?.Dispose();
    }
});

app.Run();

static IResult SinBase() => Results.Problem(
    statusCode: StatusCodes.Status503ServiceUnavailable,
    title: "Base de datos no configurada",
    detail: "Defina la variable de entorno GESTIONPYMES_DB con la cadena de conexión a PostgreSQL.");

static IResult ErrorServidor(string titulo, Exception ex) => Results.Problem(
    statusCode: StatusCodes.Status500InternalServerError,
    title: titulo,
    detail: ex.Message);

/// <summary>
/// Los tipos soportados (clientes, proveedores, productos) no tienen campo de fecha,
/// por lo que 'desde' no filtra esas listas. Si una entidad Incorpora Fecha/Creado/
/// UltimaSincronizacion, este helper sí aplica el filtro; si no, devuelve todo.
/// </summary>
static IReadOnlyList<T> FiltrarPorFecha<T>(IReadOnlyList<T> entidades, DateTime? desde) where T : Entity
{
    if (!desde.HasValue) return entidades;
    var propiedad = typeof(T).GetProperty("Fecha")
        ?? typeof(T).GetProperty("Creado")
        ?? typeof(T).GetProperty("UltimaSincronizacion");
    if (propiedad == null) return entidades;

    DateTime? LeerFecha(T entidad) => propiedad.GetValue(entidad) switch
    {
        DateTime fecha => fecha,
        DateOnly fecha => fecha.ToDateTime(TimeOnly.MinValue),
        DateTimeOffset fecha => fecha.DateTime,
        _ => null
    };

    return entidades.Where(e =>
    {
        var fecha = LeerFecha(e);
        return !fecha.HasValue || fecha.Value >= desde.Value;
    }).ToList();
}

static ClienteSyncDto MapClienteDto(Cliente c) => new()
{
    Id = c.Id, RazonSocial = c.RazonSocial, Documento = c.Documento,
    Telefono = c.Telefono, Email = c.Email, CondicionIva = c.CondicionIva,
    LimiteCredito = c.LimiteCredito, Activo = c.Activo
};

static ProveedorSyncDto MapProveedorDto(Proveedor p) => new()
{
    Id = p.Id, RazonSocial = p.RazonSocial, Documento = p.Documento,
    Telefono = p.Telefono, Email = p.Email, Activo = p.Activo
};

static ProductoSyncDto MapProductoDto(Producto p) => new()
{
    Id = p.Id, Codigo = p.Codigo, Nombre = p.Nombre, Descripcion = p.Descripcion,
    Unidad = p.Unidad, PrecioCompra = p.PrecioCompra, PrecioVenta = p.PrecioVenta,
    Stock = p.Stock, StockMinimo = p.StockMinimo, AlicuotaIva = p.AlicuotaIva, Activo = p.Activo
};

static int UpsertClientes(IUnitOfWork uow, IEnumerable<ClienteSyncDto> items)
{
    int contador = 0;
    var vistos = new HashSet<int>();
    foreach (var dto in items)
    {
        if (dto.Id > 0 && !vistos.Add(dto.Id)) continue;
        var actual = uow.Clientes.Obtener(dto.Id);
        var entidad = actual ?? new Cliente { Id = dto.Id };
        entidad.Id = dto.Id;
        entidad.RazonSocial = dto.RazonSocial ?? string.Empty;
        entidad.Documento = dto.Documento ?? string.Empty;
        entidad.Telefono = dto.Telefono ?? string.Empty;
        entidad.Email = dto.Email ?? string.Empty;
        entidad.CondicionIva = dto.CondicionIva ?? string.Empty;
        entidad.LimiteCredito = dto.LimiteCredito;
        entidad.Activo = dto.Activo;
        if (actual == null) uow.Clientes.Agregar(entidad);
        else uow.Clientes.Actualizar(entidad);
        contador++;
    }
    return contador;
}

static int UpsertProveedores(IUnitOfWork uow, IEnumerable<ProveedorSyncDto> items)
{
    int contador = 0;
    var vistos = new HashSet<int>();
    foreach (var dto in items)
    {
        if (dto.Id > 0 && !vistos.Add(dto.Id)) continue;
        var actual = uow.Proveedores.Obtener(dto.Id);
        var entidad = actual ?? new Proveedor { Id = dto.Id };
        entidad.Id = dto.Id;
        entidad.RazonSocial = dto.RazonSocial ?? string.Empty;
        entidad.Documento = dto.Documento ?? string.Empty;
        entidad.Telefono = dto.Telefono ?? string.Empty;
        entidad.Email = dto.Email ?? string.Empty;
        entidad.Activo = dto.Activo;
        if (actual == null) uow.Proveedores.Agregar(entidad);
        else uow.Proveedores.Actualizar(entidad);
        contador++;
    }
    return contador;
}

static int UpsertProductos(IUnitOfWork uow, IEnumerable<ProductoSyncDto> items)
{
    int contador = 0;
    var vistos = new HashSet<int>();
    foreach (var dto in items)
    {
        if (dto.Id > 0 && !vistos.Add(dto.Id)) continue;
        var actual = uow.Productos.Obtener(dto.Id);
        var entidad = actual ?? new Producto { Id = dto.Id };
        entidad.Id = dto.Id;
        entidad.Codigo = dto.Codigo ?? string.Empty;
        entidad.Nombre = dto.Nombre ?? string.Empty;
        entidad.Descripcion = dto.Descripcion ?? string.Empty;
        entidad.Unidad = dto.Unidad ?? string.Empty;
        entidad.PrecioCompra = dto.PrecioCompra;
        entidad.PrecioVenta = dto.PrecioVenta;
        entidad.Stock = dto.Stock;
        entidad.StockMinimo = dto.StockMinimo;
        entidad.AlicuotaIva = dto.AlicuotaIva;
        entidad.Activo = dto.Activo;
        if (actual == null) uow.Productos.Agregar(entidad);
        else uow.Productos.Actualizar(entidad);
        contador++;
    }
    return contador;
}

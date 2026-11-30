using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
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

// SEC-03: limitación de tasa por IP antes de cualquier validación de credenciales,
// para que los cortocircuitos 401/503 también se contabilicen.
builder.Services.AddRateLimiter(opciones =>
{
    opciones.OnRejected = (contexto, _) =>
    {
        contexto.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        return ValueTask.CompletedTask;
    };
    const int limiteSync = 30;
    opciones.AddPolicy("por-ip", contexto =>
    {
        bool esSync = contexto.Request.Path.StartsWithSegments("/api/sync");
        string ip = contexto.Connection.RemoteIpAddress?.ToString() ?? "anónima";
        return RateLimitPartition.GetFixedWindowLimiter(
            (esSync ? "sync:" : "general:") + ip,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = esSync ? limiteSync : 120,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            });
    });
});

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
        // Fail-fast: servir con un esquema viejo o inexistente produciría 500
        // confusos en /api/sync. La UI ya se detiene en este caso (P-02).
        app.Logger.LogCritical(ex, "No se pudieron aplicar las migraciones al arrancar. Revise GESTIONPYMES_DB.");
        throw;
    }
}

app.UseRateLimiter();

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

    // SEC-03: comparar hashes de longitud fija con FixedTimeEquals; la comparación
    // directa filtraba la longitud y el primer byte distinto de la clave.
    byte[] esperado = SHA256.HashData(Encoding.UTF8.GetBytes(clave));
    byte[] recibido = SHA256.HashData(Encoding.UTF8.GetBytes(context.Request.Headers["X-Api-Key"].ToString()));
    if (!CryptographicOperations.FixedTimeEquals(esperado, recibido))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsync("X-Api-Key inválida.");
        return;
    }

    await next();
});

app.MapGet("/api/sync/pull", (HttpContext solicitud, string? sucursal, string? desde, string? tipo) =>
{
    ContextoEmpresa.Id = EmpresaDeLaPeticion(solicitud, null);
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
        app.Logger.LogError(ex, "Error al leer la sincronización.");
        return ErrorServidor("No se pudo leer la sincronización.");
    }
}).RequireRateLimiting("por-ip");

// OLA-0: paginación en servidor. Nunca se devuelve la tabla completa.
app.MapGet("/api/productos", (HttpContext solicitud, int? pagina, int? tamano) =>
{
    ContextoEmpresa.Id = EmpresaDeLaPeticion(solicitud, null);
    var cadena = Environment.GetEnvironmentVariable("GESTIONPYMES_DB");
    if (string.IsNullOrWhiteSpace(cadena)) return SinBase();
    try
    {
        using var uow = new PostgresUnitOfWork(cadena);
        var resultado = uow.Productos.ListarPaginado(pagina ?? 1, tamano ?? 50);
        return Results.Json(new
        {
            pagina = resultado.NumeroPagina,
            tamano = resultado.TamanoPagina,
            total = resultado.Total,
            paginas = resultado.TotalPaginas,
            productos = resultado.Items.Select(MapProductoDto).ToList()
        }, opcionesJson);
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Error al paginar productos.");
        return ErrorServidor("No se pudieron leer los productos.");
    }
}).RequireRateLimiting("por-ip");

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
        app.Logger.LogWarning(ex, "Cuerpo JSON inválido en /api/sync/push.");
        return Results.BadRequest(new { error = "El cuerpo de la petición no es JSON válido." });
    }
    if (payload == null)
        return Results.BadRequest(new { error = "El cuerpo de la petición está vacío." });

    ContextoEmpresa.Id = payload.EmpresaId;
    PostgresUnitOfWork? uow = null;
    try
    {
        uow = new PostgresUnitOfWork(cadena);
        int clientes = SincronizacionUpserts.Clientes(uow, payload.Clientes ?? new());
        int proveedores = SincronizacionUpserts.Proveedores(uow, payload.Proveedores ?? new());
        int productos = SincronizacionUpserts.Productos(uow, payload.Productos ?? new());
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
        app.Logger.LogError(ex, "Error al aplicar la sincronización.");
        uow?.DescartarCambios();
        return ErrorServidor("No se pudo aplicar la sincronización.");
    }
    finally
    {
        uow?.Dispose();
    }
}).RequireRateLimiting("por-ip");

app.Run();

static IResult SinBase() => Results.Problem(
    statusCode: StatusCodes.Status503ServiceUnavailable,
    title: "Base de datos no configurada",
    detail: "Defina la variable de entorno GESTIONPYMES_DB con la cadena de conexión a PostgreSQL.");

// No exponer ex.Message: puede filtrar nombres de tablas o rutas internas (AUD-04).
static IResult ErrorServidor(string titulo) => Results.Problem(
    statusCode: StatusCodes.Status500InternalServerError,
    title: titulo,
    detail: "Error interno. Consulte los logs del servidor.");

/// <summary>MULTI-01: la API usa X-Empresa-Id (o ?empresa=) y por defecto la empresa 1.</summary>
static int EmpresaDeLaPeticion(HttpContext solicitud, int? cuerpo)
{
    if (cuerpo is > 0) return cuerpo.Value;
    string? crudo = solicitud.Request.Headers["X-Empresa-Id"].ToString();
    if (string.IsNullOrWhiteSpace(crudo)) crudo = solicitud.Request.Query["empresa"];
    return int.TryParse(crudo, out int id) && id > 0 ? id : ContextoEmpresa.Principal;
}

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



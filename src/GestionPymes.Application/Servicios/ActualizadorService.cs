using System.IO.Compression;
using System.Text.Json;
using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

/// <summary>Consulta releases de GitHub y prepara la actualización en un directorio temporal.</summary>
public sealed class ActualizadorService : ServicioBase
{
    private static readonly HttpClient Cliente = CrearCliente();

    public ActualizadorService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj) : base(uow, usuario, reloj) { }

    public static Version? VersionActual() => typeof(ActualizadorService).Assembly.GetName().Version;

    public async Task<Version?> VersionDisponible(string repositorio)
    {
        if (string.IsNullOrWhiteSpace(repositorio)) return null;
        try
        {
            using var respuesta = await Cliente.GetAsync($"https://api.github.com/repos/{repositorio.Trim('/')}/releases/latest")
                .ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode) return null;
            using var documento = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync().ConfigureAwait(false));
            string? etiqueta = documento.RootElement.TryGetProperty("tag_name", out var tag) ? tag.GetString() : null;
            if (string.IsNullOrWhiteSpace(etiqueta)) return null;
            etiqueta = etiqueta.TrimStart('v', 'V');
            return Version.TryParse(etiqueta, out var version) ? version : null;
        }
        catch (HttpRequestException) { return null; }
        catch (JsonException) { return null; }
    }

    public async Task<Result> Descargar(string repositorio, string directorio)
    {
        var autorizacion = Autorizar(Modulo.Actualizaciones, Accion.Editar);
        if (!autorizacion) return autorizacion;

        try
        {
            Directory.CreateDirectory(directorio);
            using var respuesta = await Cliente.GetAsync($"https://api.github.com/repos/{repositorio.Trim('/')}/releases/latest")
                .ConfigureAwait(false);
            if (!respuesta.IsSuccessStatusCode)
                return Result.Fallo($"GitHub devolvió {(int)respuesta.StatusCode} al buscar la última versión.");

            using var documento = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync().ConfigureAwait(false));
            if (!documento.RootElement.TryGetProperty("assets", out var activos))
                return Result.Fallo("El release no publica archivos descargables.");

            string? url = null;
            string? nombre = null;
            foreach (var activo in activos.EnumerateArray())
            {
                string? candidato = activo.TryGetProperty("name", out var n) ? n.GetString() : null;
                if (candidato == null) continue;
                if (candidato.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    || candidato.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    url = activo.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                    nombre = candidato;
                    break;
                }
            }
            if (url == null || nombre == null)
                return Result.Fallo("El release no tiene un ZIP o EXE para Windows.");

            string destino = Path.Combine(directorio, nombre);
            using var descarga = await Cliente.GetAsync(url).ConfigureAwait(false);
            descarga.EnsureSuccessStatusCode();
            await using (var archivo = File.Create(destino))
                await descarga.Content.CopyToAsync(archivo).ConfigureAwait(false);

            if (destino.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                string carpeta = Path.Combine(directorio, "pendiente");
                if (Directory.Exists(carpeta)) Directory.Delete(carpeta, recursive: true);
                ZipFile.ExtractToDirectory(destino, carpeta);
                Auditar(Modulo.Actualizaciones, Accion.Editar, "Actualizacion", 0,
                    $"Descargado {nombre}. Extraído en {carpeta}. Reinicie para aplicar.");
                UoW.GuardarCambios();
                return Result.Ok();
            }

            Auditar(Modulo.Actualizaciones, Accion.Editar, "Actualizacion", 0,
                $"Descargado {nombre}. Reemplace el EXE con la aplicación cerrada.");
            UoW.GuardarCambios();
            return Result.Ok();
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            return Result.Fallo("No se pudo descargar la actualización: " + ex.Message);
        }
    }

    private static HttpClient CrearCliente()
    {
        var cliente = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        cliente.DefaultRequestHeaders.Add("User-Agent", "GestionPymes-Actualizador");
        cliente.DefaultRequestHeaders.Add("Accept", "application/vnd.github+json");
        return cliente;
    }
}

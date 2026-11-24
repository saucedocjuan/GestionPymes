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
        if (!Autorizar(Modulo.Actualizaciones, Accion.Leer)) return null;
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
        catch (OperationCanceledException) { return null; }
        catch (JsonException) { return null; }
    }

    /// <summary>Contrato de ARQUITECTURA_V3.md: descarga el artefacto a una ruta concreta.</summary>
    public async Task<string?> Descargar(string repositorio, string destino)
    {
        if (!Autorizar(Modulo.Actualizaciones, Accion.Editar)) return null;
        if (string.IsNullOrWhiteSpace(destino)) return null;

        string ruta = Path.GetFullPath(destino);
        string directorio = Path.GetDirectoryName(ruta) ?? string.Empty;
        Directory.CreateDirectory(directorio);
        var resultado = await DescargarYPreparar(repositorio, directorio).ConfigureAwait(false);
        if (!resultado) return null;

        string? descargado = Directory.EnumerateFiles(directorio)
            .Where(f => f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                || f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(f => File.GetLastWriteTimeUtc(f))
            .FirstOrDefault();
        if (descargado == null) return null;
        if (!string.Equals(Path.GetFullPath(descargado), ruta, StringComparison.OrdinalIgnoreCase))
            File.Copy(descargado, ruta, overwrite: true);
        return ruta;
    }

    /// <summary>Descarga y prepara el ZIP/EXE del release en un directorio.</summary>
    public async Task<Result> DescargarYPreparar(string repositorio, string directorio)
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
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException
            or UnauthorizedAccessException or OperationCanceledException or JsonException or InvalidDataException)
        {
            // P-08: el timeout del HttpClient se manifiesta como OperationCanceledException;
            // sin este filtro escapaba del handler async void de la UI.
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

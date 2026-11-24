using System.Diagnostics;
using GestionPymes.Application.Abstractions;
using Npgsql;

namespace GestionPymes.Infrastructure.Backup;

/// <summary>
/// Respaldos y restauraciones con las herramientas oficiales de PostgreSQL.
/// NO implementa dump propio: un dump casero no es restaurable con garantías.
/// </summary>
public sealed class RespaldadorPostgres(string cadenaConexion, string? directorioBinarios = null) : IRespaldador
{
    private readonly NpgsqlConnectionStringBuilder _cadena = new(cadenaConexion);
    private readonly string _bin = directorioBinarios ?? EncontrarBinarios();

    public string ArchivoDump => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GestionPymes", "respaldos");

    /// <summary>Crea un backup binario (.dump). Devuelve la ruta generada.</summary>
    public string Crear(string? archivo = null, int timeoutSegundos = 120)
    {
        Directory.CreateDirectory(ArchivoDump);
        archivo ??= Path.Combine(ArchivoDump, $"gestionpymes-{DateTime.Now:yyyyMMdd-HHmmss}.dump");
        ValidarConexion();
        var args = new List<string>
        {
            "--host", _cadena.Host!,
            "--port", _cadena.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--username", _cadena.Username!,
            "--dbname", _cadena.Database!,
            "--format=custom",
            "--no-password",
            "--file", archivo
        };
        Ejecutar("pg_dump", args, timeoutSegundos);
        if (!File.Exists(archivo) || new FileInfo(archivo).Length == 0)
            throw new InvalidOperationException("pg_dump terminó pero no generó un archivo válido.");
        return archivo;
    }

    /// <summary>Verifica que el dump sea legible usando la herramienta oficial.</summary>
    public void Verificar(string archivo)
    {
        if (!File.Exists(archivo)) throw new FileNotFoundException("No se encontró el respaldo.", archivo);
        Ejecutar("pg_restore", new[] { "--list", archivo }, 60);
    }

    /// <summary>Restaura un backup. ADVERTENCIA: reemplaza los datos actuales.</summary>
    public void Restaurar(string archivo, int timeoutSegundos = 600)
    {
        if (!File.Exists(archivo)) throw new FileNotFoundException("No se encontró el respaldo.", archivo);
        ValidarConexion();
        var args = new List<string>
        {
            "--host", _cadena.Host!,
            "--port", _cadena.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--username", _cadena.Username!,
            "--dbname", _cadena.Database!,
            "--no-password",
            "--clean", "--if-exists", "--no-owner", "--no-privileges", "--exit-on-error",
            archivo
        };
        Ejecutar("pg_restore", args, timeoutSegundos);
    }

    private void Ejecutar(string herramienta, IReadOnlyList<string> argumentos, int timeoutSegundos)
    {
        string ejecutable = Path.Combine(_bin, herramienta + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
        if (!File.Exists(ejecutable))
            throw new FileNotFoundException(
                $"No se encontró {ejecutable}. Instale las herramientas de cliente de PostgreSQL " +
                "e indique la carpeta bin en GESTIONPYMES_PG_BIN.", ejecutable);

        var inicio = new ProcessStartInfo(ejecutable)
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        };
        foreach (string argumento in argumentos) inicio.ArgumentList.Add(argumento);
        if (!string.IsNullOrEmpty(_cadena.Password)) inicio.Environment["PGPASSWORD"] = _cadena.Password;

        using var proceso = Process.Start(inicio) ?? throw new InvalidOperationException("No se pudo iniciar " + herramienta);
        string error = proceso.StandardError.ReadToEnd();
        string salida = proceso.StandardOutput.ReadToEnd();
        if (!proceso.WaitForExit(timeoutSegundos * 1000))
        {
            try { proceso.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            throw new TimeoutException($"{herramienta} superó el límite de {timeoutSegundos} segundos y fue cancelado.");
        }
        if (proceso.ExitCode != 0)
            throw new InvalidOperationException($"{herramienta} falló ({proceso.ExitCode}): {error}{Environment.NewLine}{salida}");
    }

    private void ValidarConexion()
    {
        if (string.IsNullOrWhiteSpace(_cadena.Host)
            || string.IsNullOrWhiteSpace(_cadena.Username)
            || string.IsNullOrWhiteSpace(_cadena.Database))
            throw new InvalidOperationException("La cadena de conexión incompleta no permite hacer respaldos.");
    }

    private static string EncontrarBinarios()
    {
        string? configurado = Environment.GetEnvironmentVariable("GESTIONPYMES_PG_BIN");
        if (!string.IsNullOrWhiteSpace(configurado)) return configurado.Trim();

        if (OperatingSystem.IsWindows())
        {
            string families = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string? encontrado = Directory.Exists(families)
                ? Directory.GetDirectories(Path.Combine(families, "PostgreSQL"))
                    .Select(d => Path.Combine(d, "bin"))
                    .Where(Directory.Exists)
                    .OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault()
                : null;
            if (encontrado != null) return encontrado;
        }
        return "/usr/bin";
    }
}

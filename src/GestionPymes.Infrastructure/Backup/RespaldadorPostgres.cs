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
    private string? _bin;

    // P-05: resolver los binarios al usarlos, no al construir el compositor de la UI.
    private string Bin => _bin ??= directorioBinarios ?? EncontrarBinarios();

    public string ArchivoDump => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GestionPymes", "respaldos");

    /// <summary>Crea un backup binario (.dump). Devuelve la ruta generada.</summary>
    public string Crear(string? archivo = null, int timeoutSegundos = 120)
    {
        archivo ??= Path.Combine(ArchivoDump, $"gestionpymes-{DateTime.Now:yyyyMMdd-HHmmss}.dump");
        string directorio = Path.GetDirectoryName(Path.GetFullPath(archivo))!;
        Directory.CreateDirectory(directorio);
        ValidarConexion();

        // P-06: pg_dump escribe en .partial y sólo se promociona si terminó bien.
        string parcial = archivo + ".partial";
        var args = new List<string>
        {
            "--host", _cadena.Host!,
            "--port", _cadena.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--username", _cadena.Username!,
            "--dbname", _cadena.Database!,
            "--format=custom",
            "--no-password",
            "--file", parcial
        };
        try
        {
            Ejecutar("pg_dump", args, timeoutSegundos);
            if (!File.Exists(parcial) || new FileInfo(parcial).Length == 0)
                throw new InvalidOperationException("pg_dump terminó pero no generó un archivo válido.");
            Verificar(parcial);
            File.Move(parcial, archivo, overwrite: true);
        }
        catch
        {
            try { File.Delete(parcial); } catch (IOException) { }
            throw;
        }
        return archivo;
    }

    /// <summary>Verifica la cabecera del dump y su índice con la herramienta oficial.</summary>
    public void Verificar(string archivo)
    {
        if (!File.Exists(archivo)) throw new FileNotFoundException("No se encontró el respaldo.", archivo);
        using (var lectura = File.OpenRead(archivo))
        {
            Span<byte> cabecera = stackalloc byte[5];
            if (lectura.Read(cabecera) != 5 || System.Text.Encoding.ASCII.GetString(cabecera) != "PGDMP")
                throw new InvalidDataException("El archivo no es un dump binario de PostgreSQL.");
        }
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
        string ejecutable = Path.Combine(Bin, herramienta + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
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

        // P-04: ambas pipes se leen en paralelo; leer stderr primero puede
        // bloquear al hijo escribiendo stdout y hacer ineficaz el timeout.
        var tareaSalida = proceso.StandardOutput.ReadToEndAsync();
        var tareaError = proceso.StandardError.ReadToEndAsync();
        if (!proceso.WaitForExit(timeoutSegundos * 1000))
        {
            try { proceso.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            throw new TimeoutException($"{herramienta} superó el límite de {timeoutSegundos} segundos y fue cancelado.");
        }
        string salida = tareaSalida.GetAwaiter().GetResult();
        string error = tareaError.GetAwaiter().GetResult();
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

    /// <summary>
    /// P-05: prioriza GESTIONPYMES_PG_BIN, busca en PATH y luego en la carpeta
    /// estándar de PostgreSQL. Nunca lanza al construir el objeto.
    /// </summary>
    private static string EncontrarBinarios()
    {
        string? configurado = Environment.GetEnvironmentVariable("GESTIONPYMES_PG_BIN");
        if (!string.IsNullOrWhiteSpace(configurado) && Directory.Exists(configurado.Trim()))
            return configurado.Trim();

        string exe = OperatingSystem.IsWindows() ? "pg_dump.exe" : "pg_dump";
        string? enPath = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(dir => Path.Combine(dir, exe))
            .FirstOrDefault(File.Exists);
        if (enPath != null) return Path.GetDirectoryName(enPath)!;

        if (OperatingSystem.IsWindows())
        {
            string postgres = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PostgreSQL");
            if (Directory.Exists(postgres))
            {
                string? encontrado = Directory.GetDirectories(postgres)
                    .Select(d => Path.Combine(d, "bin"))
                    .Where(d => File.Exists(Path.Combine(d, exe)))
                    .OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault();
                if (encontrado != null) return encontrado;
            }
            return string.Empty;
        }
        return File.Exists("/usr/bin/" + exe) ? "/usr/bin" : string.Empty;
    }
}

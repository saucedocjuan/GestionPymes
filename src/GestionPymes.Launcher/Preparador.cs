using System.ComponentModel;
using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GestionPymes.Launcher;

/// <summary>
/// Prepara (o detiene) el PostgreSQL portátil del paquete sin depender de
/// PowerShell ni de scripts externos. Lo invoca el instalador con --preparar y
/// el desinstalador con --detener.
/// </summary>
internal static class Preparador
{
    private const string ArchivoLocal = "pgsql-local.json";
    private const string BaseDatos = "gestionpymes";
    private static readonly byte[] Entropia = Encoding.UTF8.GetBytes("GestionPymes.v0.2");

    private sealed class ConfiguracionLocal
    {
        public int Puerto { get; set; }
        public string Datos { get; set; } = string.Empty;
    }

    public static int Ejecutar(string baseDir)
    {
        string data = Environment.GetEnvironmentVariable("GESTIONPYMES_PG_DATA")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "GestionPymes", "pgdata");
        string configDir = Environment.GetEnvironmentVariable("GESTIONPYMES_CONFIG_DIR")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GestionPymes");
        string logDir = Path.GetDirectoryName(data) ?? data;
        string log = Path.Combine(logDir, "instalacion.log");
        string bin = Path.Combine(baseDir, "pgsql", "bin");

        try
        {
            Directory.CreateDirectory(logDir);
            EscribirLog(log, $"Preparando base local en '{data}'.");
            string pgCtl = Path.Combine(bin, "pg_ctl.exe");
            string initdb = Path.Combine(bin, "initdb.exe");
            string psql = Path.Combine(bin, "psql.exe");
            string createdb = Path.Combine(bin, "createdb.exe");
            if (!File.Exists(pgCtl) || !File.Exists(initdb) || !File.Exists(psql))
                throw new InvalidOperationException($"No se encontró PostgreSQL en '{bin}'.");

            bool existe = File.Exists(Path.Combine(data, "PG_VERSION"));
            int puerto = existe ? PuertoExistente(baseDir, data) : 0;
            if (puerto <= 0)
            {
                puerto = ElegirPuerto(5433);
                if (puerto <= 0) throw new InvalidOperationException("No hay un puerto libre para la base local.");
            }

            if (!existe)
            {
                EscribirLog(log, "Inicializando el clúster de PostgreSQL...");
                Directory.CreateDirectory(Path.GetDirectoryName(data) ?? data);
                EjecutarComando(initdb,
                    $"-D \"{data}\" -U postgres -A trust -E UTF8 --locale=C",
                    Path.Combine(logDir, "initdb.log"));
                if (!File.Exists(Path.Combine(data, "PG_VERSION")))
                    throw new InvalidOperationException("initdb falló. Revise instalacion.log.");

                File.AppendAllText(Path.Combine(data, "postgresql.conf"),
                    $"\n# Configuración del instalador de Gestión PYME\n" +
                    $"listen_addresses = '127.0.0.1'\nport = {puerto}\n", Encoding.ASCII);
                EscribirLog(log, $"Clúster inicializado en el puerto {puerto}.");
            }
            else
            {
                EscribirLog(log, $"Clúster existente; se reutiliza el puerto {puerto}.");
            }

            if (!Escuchando(puerto))
            {
                EscribirLog(log, "Iniciando PostgreSQL...");
                EjecutarComando(pgCtl,
                    $"-D \"{data}\" -o \"-p {puerto}\" -l \"{Path.Combine(data, "postgres.log")}\" -w -t 60 start",
                    Path.Combine(logDir, "pg_ctl.log"));
                if (!EsperarServidor(puerto, TimeSpan.FromSeconds(45)))
                    throw new InvalidOperationException("PostgreSQL no inició. Revise instalacion.log.");
            }
            EscribirLog(log, "PostgreSQL acepta conexiones.");

            if (!BaseExiste(psql, puerto))
            {
                EscribirLog(log, $"Creando la base {BaseDatos}...");
                EjecutarComando(createdb, $"-h 127.0.0.1 -p {puerto} -U postgres -E UTF8 {BaseDatos}",
                    Path.Combine(logDir, "createdb.log"));
                if (!BaseExiste(psql, puerto))
                    throw new InvalidOperationException($"No se pudo crear la base {BaseDatos}.");
            }

            string localJson = JsonSerializer.Serialize(
                new ConfiguracionLocal { Puerto = puerto, Datos = data },
                new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(Path.Combine(baseDir, ArchivoLocal), localJson, new UTF8Encoding(false));

            string cadena = $"Host=127.0.0.1;Port={puerto};Database={BaseDatos};Username=postgres;";
            string conexionJson = JsonSerializer.Serialize(new { CadenaCifrada = Proteger(cadena) });
            Directory.CreateDirectory(configDir);
            File.WriteAllText(Path.Combine(configDir, "conexion.config"), conexionJson, new UTF8Encoding(false));

            EscribirLog(log, "Instalación de la base local completada.");
            return 0;
        }
        catch (Exception ex)
        {
            EscribirLog(log, "ERROR: " + ex.Message);
            return 1;
        }
    }

    public static int Detener(string baseDir)
    {
        try
        {
            string archivo = Path.Combine(baseDir, ArchivoLocal);
            if (!File.Exists(archivo)) return 0;
            var local = JsonSerializer.Deserialize<ConfiguracionLocal>(File.ReadAllText(archivo),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (local is null || string.IsNullOrWhiteSpace(local.Datos)) return 0;
            string pgCtl = Path.Combine(baseDir, "pgsql", "bin", "pg_ctl.exe");
            if (!File.Exists(pgCtl) || !Directory.Exists(local.Datos)) return 0;
            EjecutarComando(pgCtl, $"-D \"{local.Datos}\" -m fast -w -t 30 stop",
                Path.Combine(Path.GetDirectoryName(local.Datos) ?? local.Datos, "pg_ctl-stop.log"));
            return 0;
        }
        catch
        {
            return 0;
        }
    }

    private static int PuertoExistente(string baseDir, string data)
    {
        try
        {
            string archivo = Path.Combine(baseDir, ArchivoLocal);
            if (File.Exists(archivo))
            {
                var local = JsonSerializer.Deserialize<ConfiguracionLocal>(File.ReadAllText(archivo),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (local?.Puerto > 0) return local.Puerto;
            }

            string conf = Path.Combine(data, "postgresql.conf");
            if (File.Exists(conf))
            {
                var coincidencias = Regex.Matches(File.ReadAllText(conf), @"(?m)^\s*port\s*=\s*(\d+)");
                if (coincidencias.Count > 0 &&
                    int.TryParse(coincidencias[^1].Groups[1].Value, out int puerto))
                    return puerto;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
        }
        return 0;
    }

    private static int ElegirPuerto(int inicial)
    {
        for (int puerto = inicial; puerto <= inicial + 20; puerto++)
            if (PuertoLibre(puerto)) return puerto;
        return 0;
    }

    private static bool PuertoLibre(int puerto)
    {
        TcpListener? listener = null;
        try
        {
            listener = new TcpListener(System.Net.IPAddress.Loopback, puerto);
            listener.Start();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
        finally
        {
            listener?.Stop();
        }
    }

    private static bool Escuchando(int puerto)
    {
        try
        {
            using var cliente = new TcpClient();
            var tarea = cliente.ConnectAsync("127.0.0.1", puerto);
            return tarea.Wait(TimeSpan.FromMilliseconds(500)) && cliente.Connected;
        }
        catch (Exception ex) when (ex is SocketException or AggregateException)
        {
            return false;
        }
    }

    private static bool EsperarServidor(int puerto, TimeSpan espera)
    {
        var limite = DateTime.UtcNow + espera;
        while (DateTime.UtcNow < limite)
        {
            if (Escuchando(puerto)) return true;
            Thread.Sleep(250);
        }
        return false;
    }

    private static bool BaseExiste(string psql, int puerto)
    {
        var (codigo, salida) = EjecutarCapturando(psql,
            new[] { "-h", "127.0.0.1", "-p", puerto.ToString(), "-U", "postgres", "-d", "postgres",
                "-tAc", $"SELECT 1 FROM pg_database WHERE datname = '{BaseDatos}'" });
        return codigo == 0 && salida.Trim() == "1";
    }

    /// <summary>
    /// Ejecuta una herramienta de PostgreSQL con la salida a un archivo. Usa cmd
    /// para evitar pipes: pg_ctl deja el servidor corriendo y un pipe quedaría
    /// abierto, colgando la espera.
    /// </summary>
    private static void EjecutarComando(string ejecutable, string argumentos, string log)
    {
        var inicio = new ProcessStartInfo("cmd.exe", $"/c \"\"{ejecutable}\" {argumentos} >> \"{log}\" 2>&1\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using var proceso = Process.Start(inicio)
            ?? throw new InvalidOperationException($"No se pudo ejecutar '{ejecutable}'.");
        if (!proceso.WaitForExit(180_000))
        {
            try { proceso.Kill(); } catch (InvalidOperationException) { }
        }
    }

    private static (int Codigo, string Salida) EjecutarCapturando(string ejecutable, string[] argumentos)
    {
        var inicio = new ProcessStartInfo(ejecutable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string argumento in argumentos) inicio.ArgumentList.Add(argumento);
        using var proceso = Process.Start(inicio)
            ?? throw new InvalidOperationException($"No se pudo ejecutar '{ejecutable}'.");
        string salida = proceso.StandardOutput.ReadToEnd();
        proceso.WaitForExit(60_000);
        return (proceso.HasExited ? proceso.ExitCode : -1, salida);
    }

    private static void EscribirLog(string archivo, string mensaje)
    {
        string linea = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {mensaje}{Environment.NewLine}";
        try
        {
            File.AppendAllText(archivo, linea, Encoding.UTF8);
        }
        catch (IOException)
        {
            // Si el archivo está tomado por otro proceso, no perder el error.
            try
            {
                File.AppendAllText(Path.Combine(Path.GetDirectoryName(archivo) ?? ".", "instalacion-error.log"),
                    linea, Encoding.UTF8);
            }
            catch (IOException)
            {
            }
        }
    }

    // DPAPI con la misma entropía que ConfiguracionConexion.Guardar.
    [StructLayout(LayoutKind.Sequential)]
    private struct Blob
    {
        public int Tamano;
        public IntPtr Datos;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(ref Blob entrada, string? descripcion,
        ref Blob entropia, IntPtr reservado, IntPtr prompt, int flags, out Blob salida);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memoria);

    private static string Proteger(string texto)
    {
        byte[] datos = Encoding.UTF8.GetBytes(texto);
        IntPtr punteroDatos = Marshal.AllocHGlobal(datos.Length);
        IntPtr punteroEntropia = Marshal.AllocHGlobal(Entropia.Length);
        try
        {
            Marshal.Copy(datos, 0, punteroDatos, datos.Length);
            Marshal.Copy(Entropia, 0, punteroEntropia, Entropia.Length);
            var entrada = new Blob { Tamano = datos.Length, Datos = punteroDatos };
            var entropia = new Blob { Tamano = Entropia.Length, Datos = punteroEntropia };

            if (!CryptProtectData(ref entrada, "GestionPymes", ref entropia,
                    IntPtr.Zero, IntPtr.Zero, 0, out Blob salida))
                throw new Win32Exception(Marshal.GetLastWin32Error());

            try
            {
                var cifrado = new byte[salida.Tamano];
                Marshal.Copy(salida.Datos, cifrado, 0, salida.Tamano);
                return Convert.ToBase64String(cifrado);
            }
            finally
            {
                LocalFree(salida.Datos);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(punteroDatos);
            Marshal.FreeHGlobal(punteroEntropia);
        }
    }
}

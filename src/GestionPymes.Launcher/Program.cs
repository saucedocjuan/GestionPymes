using System.Diagnostics;
using System.Net.Sockets;
using System.Text.Json;
using System.Windows.Forms;

namespace GestionPymes.Launcher;

/// <summary>
/// Arranca la aplicación de escritorio y, si hace falta, el PostgreSQL portátil
/// que instala el paquete. La base queda escuchando sólo en 127.0.0.1 y el
/// puerto/directorio se leen de pgsql-local.json (lo escribe el instalador).
/// </summary>
internal static class Program
{
    private sealed class ConfiguracionLocal
    {
        public int Puerto { get; set; }
        public string Datos { get; set; } = string.Empty;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        string baseDir = AppContext.BaseDirectory;
        if (args.Any(a => a.Equals("--preparar", StringComparison.OrdinalIgnoreCase)))
            return Preparador.Ejecutar(baseDir);
        if (args.Any(a => a.Equals("--detener", StringComparison.OrdinalIgnoreCase)))
            return Preparador.Detener(baseDir);

        try
        {
            string aplicacion = Path.Combine(baseDir, "GestionPymes.UI.exe");
            string archivoConfig = Path.Combine(baseDir, "pgsql-local.json");
            if (!File.Exists(aplicacion))
            {
                Error("La instalación está incompleta: no se encontró GestionPymes.UI.exe.");
                return 1;
            }
            if (!File.Exists(archivoConfig))
            {
                // Primera ejecución de una copia portable: se prepara la base local
                // igual que lo hace el instalador.
                if (Preparador.Ejecutar(baseDir) != 0 || !File.Exists(archivoConfig))
                {
                    Error("No se pudo preparar la base de datos local. Revise el archivo:\n" +
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                            "GestionPymes", "instalacion.log"));
                    return 1;
                }
            }

            var local = JsonSerializer.Deserialize<ConfiguracionLocal>(
                File.ReadAllText(archivoConfig),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (local is null || local.Puerto <= 0 || string.IsNullOrWhiteSpace(local.Datos))
            {
                Error("La configuración de la base local no es válida. Vuelva a ejecutar el instalador.");
                return 1;
            }

            if (!Escuchando(local.Puerto))
            {
                string pgCtl = Path.Combine(baseDir, "pgsql", "bin", "pg_ctl.exe");
                if (!File.Exists(pgCtl))
                {
                    Error("La instalación está incompleta: no se encontró PostgreSQL portátil.");
                    return 1;
                }

                IniciarPostgres(pgCtl, local);
                if (!EsperarServidor(local.Puerto, TimeSpan.FromSeconds(45)))
                {
                    string log = Path.Combine(local.Datos, "postgres.log");
                    Error("No se pudo iniciar la base de datos local.\n\n" +
                        "Revise el archivo:\n" + log);
                    return 1;
                }
            }

            // Los respaldos usan pg_dump: se lo señalamos a la aplicación.
            Environment.SetEnvironmentVariable("GESTIONPYMES_PG_BIN",
                Path.Combine(baseDir, "pgsql", "bin"));

            Process.Start(new ProcessStartInfo(aplicacion)
            {
                WorkingDirectory = baseDir,
                UseShellExecute = true
            });
            return 0;
        }
        catch (Exception ex)
        {
            Error("No se pudo iniciar Gestión PYME.\n\n" + ex.Message);
            return 1;
        }
    }

    private static void IniciarPostgres(string pgCtl, ConfiguracionLocal local)
    {
        Directory.CreateDirectory(local.Datos);
        string log = Path.Combine(local.Datos, "postgres.log");

        var inicio = new ProcessStartInfo(pgCtl)
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        inicio.ArgumentList.Add("-D");
        inicio.ArgumentList.Add(local.Datos);
        inicio.ArgumentList.Add("-o");
        inicio.ArgumentList.Add("-p " + local.Puerto);
        inicio.ArgumentList.Add("-l");
        inicio.ArgumentList.Add(log);
        inicio.ArgumentList.Add("-w");
        inicio.ArgumentList.Add("-t");
        inicio.ArgumentList.Add("60");
        inicio.ArgumentList.Add("start");

        using var proceso = Process.Start(inicio);
        proceso?.WaitForExit(70_000);
    }

    private static bool Escuchando(int puerto)
    {
        try
        {
            using var cliente = new TcpClient();
            var tarea = cliente.ConnectAsync("127.0.0.1", puerto);
            return tarea.Wait(TimeSpan.FromMilliseconds(400)) && cliente.Connected;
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

    private static void Error(string mensaje) =>
        MessageBox.Show(mensaje, "Gestión PYME", MessageBoxButtons.OK, MessageBoxIcon.Error);
}

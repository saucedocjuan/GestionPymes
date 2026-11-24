using GestionPymes.Application.Abstractions;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain.Repositories;
using GestionPymes.Infrastructure.Configuracion;
using GestionPymes.Infrastructure.Persistencia;
using GestionPymes.Infrastructure.Seguridad;
using GestionPymes.Infrastructure.Tiempo;

namespace GestionPymes.UI;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        string directorioLog = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GestionPymes");
        Directory.CreateDirectory(directorioLog);
        string archivoLog = Path.Combine(directorioLog, "errores.log");

        void Registrar(Exception ex)
        {
            try { File.AppendAllText(archivoLog, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n"); }
            catch (IOException) { }
        }

        System.Windows.Forms.Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        System.Windows.Forms.Application.ThreadException += (_, e) =>
        {
            Registrar(e.Exception);
            MessageBox.Show("Ocurrió un error inesperado. Detalle en errores.log.", "Gestión PYME",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Registrar(e.ExceptionObject as Exception
            ?? new Exception("Excepción no administrada sin detalles."));

        System.Windows.Forms.Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        ApplicationConfiguration.Initialize();

        IUnitOfWork uow;
        string? cadena;
        try
        {
            cadena = ConfiguracionConexion.ObtenerCadena();
        }
        catch (Exception ex)
        {
            Registrar(ex);
            MessageBox.Show("No se pudo leer la configuración de la base de datos. Elimine " +
                ConfiguracionConexion.Archivo + " y vuelva a configurarla desde Configuración.",
                "Gestión PYME", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        if (!string.IsNullOrWhiteSpace(cadena))
        {
            try
            {
                MigradorEsquema.Aplicar(cadena);
                uow = new PostgresUnitOfWork(cadena);
            }
            catch (Exception ex)
            {
                Registrar(ex);
                MessageBox.Show("No se pudo conectar a PostgreSQL. La aplicación no continuará con datos locales " +
                    "para evitar divergencias.\n\n" + ex.Message, "Gestión PYME", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
        }
        else
        {
            var local = new UnidadDeTrabajoMemoria();
            uow = local;
            if (!string.IsNullOrWhiteSpace(local.ErrorCarga))
                MessageBox.Show(local.ErrorCarga, "Datos locales", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        IClock reloj = new RelojSistema();
        IPasswordHasher hasher = new PasswordHasher();
        var sesion = new SesionActual();
        ServiciosApp servicios;
        try
        {
            servicios = new ServiciosApp(uow, sesion, reloj, hasher, cadena);
        }
        catch (Exception ex)
        {
            Registrar(ex);
            MessageBox.Show("No se pudieron inicializar los servicios: " + ex.Message, "Gestión PYME",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        System.Windows.Forms.Application.Run(new FormLogin(servicios));
    }
}

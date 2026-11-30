using GestionPymes.Application.Abstractions;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain;
using GestionPymes.Domain.Common;
using GestionPymes.Infrastructure.Backup;
using GestionPymes.Infrastructure.Persistencia;
using GestionPymes.Infrastructure.Tiempo;

/// <summary>
/// Job de backup programado. Se ejecuta desde el Programador de Windows, cron o
/// cualquier orquestador; NO depende de que la interfaz esté abierta y no usa Timer.
/// Uso: GestionPymes.Programador [--forzar]
/// La cadena de conexión se lee de GESTIONPYMES_DB (nunca se imprime).
/// </summary>
string cadena = Environment.GetEnvironmentVariable("GESTIONPYMES_DB") ?? string.Empty;
if (string.IsNullOrWhiteSpace(cadena))
{
    Console.Error.WriteLine("Defina GESTIONPYMES_DB antes de ejecutar el programador.");
    return 2;
}

bool forzar = args.Any(a => a.Equals("--forzar", StringComparison.OrdinalIgnoreCase));
IClock reloj = new RelojSistema();
var usuario = new UsuarioJob();

try
{
    using var uow = new PostgresUnitOfWork(cadena);
    var backup = new BackupService(uow, usuario, reloj, new RespaldadorPostgres(cadena));
    if (!forzar && !backup.DebeEjecutarAhora(reloj.Ahora))
    {
        Console.WriteLine("No corresponde ejecutar un respaldo en este momento.");
        return 0;
    }

    var resultado = backup.Ejecutar();
    if (!resultado)
    {
        Console.Error.WriteLine("Respaldo fallido: " + resultado.Error);
        return 1;
    }
    Console.WriteLine("Respaldo creado y verificado.");
    return 0;
}
catch (Exception)
{
    // No se exponen detalles: pueden incluir la cadena de conexión (AUD-04).
    Console.Error.WriteLine("No se pudo completar el respaldo. Revise los logs del servidor.");
    return 1;
}

/// <summary>Cuenta de sistema: sólo para el job, no es un usuario interactivo.</summary>
internal sealed class UsuarioJob : ICurrentUser
{
    public bool Autenticado => true;
    public int Id => 0;
    public string Nombre => "ProgramadorDeBackups";
    public Rol Rol => Rol.Administrador;
    public int EmpresaId => ContextoEmpresa.Principal;
    public bool DebeCambiarPassword => false;
}

using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

/// <summary>Backup programado: ejecuta, verifica y aplica retención.</summary>
public sealed class BackupService : ServicioBase
{
    private readonly IRespaldador? _respaldador;

    public BackupService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj, IRespaldador? respaldador = null)
        : base(uow, usuario, reloj) => _respaldador = respaldador;

    public IReadOnlyList<ConfiguracionBackup> Configuraciones() => UoW.ConfiguracionesBackup.Listar();

    public ConfiguracionBackup? Actual => UoW.ConfiguracionesBackup.Listar().OrderBy(c => c.Id).FirstOrDefault();

    public Result Configurar(bool activo, int frecuenciaHoras, string destino, int retencion)
    {
        var autorizacion = Autorizar(Modulo.Actualizaciones, Accion.Editar);
        if (!autorizacion) return autorizacion;
        if (frecuenciaHoras is < 1 or > 720) return Result.Fallo("La frecuencia debe estar entre 1 y 720 horas.");
        if (retencion is < 1 or > 365) return Result.Fallo("La retención debe estar entre 1 y 365 respaldos.");

        var config = Actual ?? new ConfiguracionBackup();
        config.Activo = activo;
        config.FrecuenciaHoras = frecuenciaHoras;
        config.Destino = string.IsNullOrWhiteSpace(destino)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GestionPymes", "respaldos")
            : destino.Trim();
        config.Retencion = retencion;
        if (config.Id == 0) UoW.ConfiguracionesBackup.Agregar(config);
        else UoW.ConfiguracionesBackup.Actualizar(config);
        Auditar(Modulo.Actualizaciones, Accion.Editar, "ConfiguracionBackup", config.Id,
            $"Activo={activo}; cada {frecuenciaHoras}h; retención {retencion}");
        UoW.GuardarCambios();
        return Result.Ok();
    }

    public bool DebeEjecutarAhora(DateTime ahora)
    {
        var config = Actual;
        if (config == null || !config.Activo) return false;
        if (!config.UltimoBackup.HasValue) return true;
        return ahora - config.UltimoBackup.Value >= TimeSpan.FromHours(config.FrecuenciaHoras);
    }

    public Result Ejecutar() => _respaldador == null
        ? Result.Fallo("No hay un respaldador configurado. Use PostgreSQL y pg_dump/pg_restore.")
        : Ejecutar(_respaldador);

    public Result Ejecutar(IRespaldador respaldador)
    {
        var autorizacion = Autorizar(Modulo.Actualizaciones, Accion.Crear);
        if (!autorizacion) return autorizacion;

        var config = Actual ?? new ConfiguracionBackup();
        string directorio = string.IsNullOrWhiteSpace(config.Destino)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GestionPymes", "respaldos")
            : config.Destino;
        try
        {
            Directory.CreateDirectory(directorio);
            string archivo = respaldador.Crear(Path.Combine(directorio, $"gestionpymes-{Reloj.Ahora:yyyyMMdd-HHmmss}.dump"));
            respaldador.Verificar(archivo);
            AplicarRetencion(directorio, config.Retencion);

            config.UltimoBackup = Reloj.Ahora;
            config.UltimoResultado = $"OK · {Path.GetFileName(archivo)}";
            if (config.Id == 0)
            {
                config.Activo = true;
                config.FrecuenciaHoras = 24;
                config.Retencion = Math.Max(config.Retencion, 1);
                UoW.ConfiguracionesBackup.Agregar(config);
            }
            else UoW.ConfiguracionesBackup.Actualizar(config);

            Auditar(Modulo.Actualizaciones, Accion.Crear, "Backup", config.Id, config.UltimoResultado);
            UoW.GuardarCambios();
            return Result.Ok();
        }
        catch (Exception ex)
        {
            config.UltimoResultado = "FALLÓ: " + ex.Message;
            Auditar(Modulo.Actualizaciones, Accion.Crear, "Backup", config.Id, config.UltimoResultado);
            UoW.GuardarCambios();
            return Result.Fallo(config.UltimoResultado);
        }
    }

    private static void AplicarRetencion(string directorio, int retencion)
    {
        foreach (var antiguo in Directory.GetFiles(directorio, "gestionpymes-*.dump")
                     .OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase)
                     .Skip(Math.Max(retencion, 1)))
            File.Delete(antiguo);
    }
}

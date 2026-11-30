using GestionPymes.Application.Abstractions;
using GestionPymes.Application.Authorization;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

public sealed class ConfiguracionService : ServicioBase
{
    public ConfiguracionService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj) : base(uow, usuario, reloj) { }

    /// <summary>Lectura pura: no siembra ni escribe sin permiso (SEC-05/ARQ-03).</summary>
    public EmpresaConfig Obtener()
    {
        if (!Autorizar(Modulo.Configuracion, Accion.Leer)) return new EmpresaConfig();
        return UoW.Empresa.Listar().FirstOrDefault() ?? new EmpresaConfig();
    }

    /// <summary>Lectura interna para aplicar la activación al iniciar, sin exigir permiso de configuración.</summary>
    public string LeerModulosActivos() =>
        UoW.Empresa.Listar().FirstOrDefault()?.ModulosActivos ?? string.Empty;

    public Result Guardar(EmpresaConfig config)
    {
        var autorizacion = Autorizar(Modulo.Configuracion, Accion.Editar);
        if (!autorizacion) return autorizacion;

        config.Nombre = (config.Nombre ?? string.Empty).Trim();
        if (config.Nombre.Length == 0) return Result.Fallo("El nombre de la empresa es obligatorio.");
        if (config.AlicuotaIva < 0 || config.AlicuotaIva > 100)
            return Result.Fallo("La alícuota debe estar entre 0 y 100.");

        var actual = UoW.Empresa.Listar().FirstOrDefault();
        if (actual == null) UoW.Empresa.Agregar(config);
        else
        {
            config.Id = actual.Id;
            UoW.Empresa.Actualizar(config);
        }
        Auditar(Modulo.Configuracion, Accion.Editar, "EmpresaConfig", config.Id, config.Nombre);
        UoW.GuardarCambios();
        Permisos.ConfigurarModulosActivos(config.ModulosActivos);
        return Result.Ok();
    }
}

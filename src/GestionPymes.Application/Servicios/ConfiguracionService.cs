using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

public sealed class ConfiguracionService : ServicioBase
{
    public ConfiguracionService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj) : base(uow, usuario, reloj) { }

    public EmpresaConfig Obtener()
    {
        var config = UoW.Empresa.Listar().FirstOrDefault();
        if (config != null) return config;
        config = new EmpresaConfig();
        UoW.Empresa.Agregar(config);
        UoW.GuardarCambios();
        return config;
    }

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
        return Result.Ok();
    }
}

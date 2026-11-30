using System.Text.Json;
using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Common;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

/// <summary>
/// MULTI-01: alta y selección de empresas. Una empresa nueva arranca con la
/// configuración, el depósito, la caja y los administradores de la empresa
/// activa; nunca hereda comprobantes ni movimientos de otra partición.
/// </summary>
public sealed class EmpresaService : ServicioBase
{
    private static readonly JsonSerializerOptions Copia = new();

    public EmpresaService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj) : base(uow, usuario, reloj) { }

    /// <summary>Lectura pública y mínima: el login necesita saber dónde entrar.</summary>
    public IReadOnlyList<Empresa> ListarActivas() => UoW.Empresas.Listar()
        .Where(e => e.Activa)
        .OrderBy(e => e.Nombre, StringComparer.OrdinalIgnoreCase)
        .ToList();

    public IReadOnlyList<Empresa> Listar() =>
        Autorizar(Modulo.Configuracion, Accion.Leer) ? ListarActivas() : Array.Empty<Empresa>();

    public Result Crear(string nombre)
    {
        var autorizacion = Autorizar(Modulo.Configuracion, Accion.Editar);
        if (!autorizacion) return autorizacion;

        nombre = (nombre ?? string.Empty).Trim();
        if (nombre.Length == 0) return Result.Fallo("El nombre de la empresa es obligatorio.");
        if (UoW.Empresas.Listar().Any(e => e.Nombre.Equals(nombre, StringComparison.OrdinalIgnoreCase)))
            return Result.Fallo("Ya existe una empresa con ese nombre.");

        // Se captura la plantilla antes de cambiar de partición.
        var config = Clonar(UoW.Empresa.Listar().FirstOrDefault() ?? new EmpresaConfig());
        var depositos = UoW.Depositos.Listar().Where(d => d.Activo).Select(Clonar).ToList();
        var cajas = UoW.Cajas.Listar().Where(c => c.Activo).Select(Clonar).ToList();
        var administradores = UoW.Usuarios.Listar()
            .Where(u => u.Rol == Rol.Administrador && u.Activo).Select(Clonar).ToList();

        int anterior = ContextoEmpresa.Id;
        try
        {
            var empresa = UoW.Empresas.Agregar(new Empresa { Nombre = nombre, Activa = true });
            ContextoEmpresa.Id = empresa.Id;

            config.Id = 0;
            config.Nombre = nombre;
            config.EmpresaId = empresa.Id;
            UoW.Empresa.Agregar(config);

            foreach (var deposito in depositos)
            {
                deposito.Id = 0;
                deposito.EmpresaId = empresa.Id;
                UoW.Depositos.Agregar(deposito);
            }
            foreach (var caja in cajas)
            {
                caja.Id = 0;
                caja.EmpresaId = empresa.Id;
                UoW.Cajas.Agregar(caja);
            }
            foreach (var admin in administradores)
            {
                admin.Id = 0;
                admin.EmpresaId = empresa.Id;
                UoW.Usuarios.Agregar(admin);
            }

            Auditar(Modulo.Configuracion, Accion.Crear, "Empresa", empresa.Id, "Alta de empresa " + nombre);
            UoW.GuardarCambios();
            return Result.Ok();
        }
        catch (InvalidOperationException ex)
        {
            UoW.DescartarCambios();
            ContextoEmpresa.Id = anterior;
            return Result.Fallo(ex.Message);
        }
        finally
        {
            ContextoEmpresa.Id = anterior;
        }
    }

    public Result Seleccionar(int id)
    {
        var autorizacion = Autorizar(Modulo.Configuracion, Accion.Editar);
        if (!autorizacion) return autorizacion;

        var empresa = UoW.Empresas.Obtener(id);
        if (empresa == null || !empresa.Activa) return Result.Fallo("La empresa no existe o está inactiva.");
        if (id == ContextoEmpresa.Id) return Result.Ok();

        ContextoEmpresa.Id = id;
        Auditar(Modulo.Configuracion, Accion.Editar, "Empresa", id,
            "Cambio de empresa activa a " + empresa.Nombre);
        UoW.GuardarCambios();
        return Result.Ok();
    }

    private static T Clonar<T>(T entidad) where T : Entity =>
        JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(entidad, Copia), Copia)
        ?? throw new InvalidOperationException("No se pudo copiar la configuración de la empresa.");
}

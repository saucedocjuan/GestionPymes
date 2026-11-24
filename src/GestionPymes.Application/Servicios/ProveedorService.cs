using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

public sealed class ProveedorService : ServicioBase
{
    public ProveedorService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj) : base(uow, usuario, reloj) { }

    public IReadOnlyList<Proveedor> Listar(string? filtro = null)
    {
        if (!Autorizar(Modulo.Proveedores, Accion.Leer)) return Array.Empty<Proveedor>();
        var texto = (filtro ?? string.Empty).Trim();
        return UoW.Proveedores.Listar()
            .Where(p => texto.Length == 0
                || p.RazonSocial.Contains(texto, StringComparison.OrdinalIgnoreCase)
                || p.Documento.Contains(texto, StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p.RazonSocial).ToList();
    }

    public Proveedor? Obtener(int id) => Autorizar(Modulo.Proveedores, Accion.Leer) ? UoW.Proveedores.Obtener(id) : null;

    public Result Guardar(Proveedor proveedor)
    {
        var autorizacion = Autorizar(Modulo.Proveedores, proveedor.Id == 0 ? Accion.Crear : Accion.Editar);
        if (!autorizacion) return autorizacion;

        proveedor.RazonSocial = (proveedor.RazonSocial ?? string.Empty).Trim();
        proveedor.Documento = (proveedor.Documento ?? string.Empty).Trim();
        if (proveedor.RazonSocial.Length == 0) return Result.Fallo("La razón social es obligatoria.");
        if (proveedor.Documento.Length > 0 && UoW.Proveedores.Listar().Any(p =>
                p.Id != proveedor.Id && p.Documento.Equals(proveedor.Documento, StringComparison.OrdinalIgnoreCase)))
            return Result.Fallo("Ya existe un proveedor con ese documento.");

        bool esNuevo = proveedor.Id == 0;
        if (esNuevo) UoW.Proveedores.Agregar(proveedor);
        else UoW.Proveedores.Actualizar(proveedor);
        Auditar(Modulo.Proveedores, esNuevo ? Accion.Crear : Accion.Editar, "Proveedor", proveedor.Id, proveedor.RazonSocial);
        UoW.GuardarCambios();
        return Result.Ok();
    }

    public Result Eliminar(int id)
    {
        var autorizacion = Autorizar(Modulo.Proveedores, Accion.Eliminar);
        if (!autorizacion) return autorizacion;
        if (UoW.Proveedores.Obtener(id) == null) return Result.Fallo("No se encontró el proveedor.");
        if (UoW.Compras.Listar().Any(c => c.ProveedorId == id))
            return Result.Fallo("El proveedor tiene compras registradas; no se puede eliminar.");

        UoW.Proveedores.Eliminar(id);
        Auditar(Modulo.Proveedores, Accion.Eliminar, "Proveedor", id, "Eliminado");
        UoW.GuardarCambios();
        return Result.Ok();
    }
}

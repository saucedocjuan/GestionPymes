using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

public sealed class ClienteService : ServicioBase
{
    public ClienteService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj) : base(uow, usuario, reloj) { }

    public IReadOnlyList<Cliente> Listar(string? filtro = null)
    {
        if (!Autorizar(Modulo.Clientes, Accion.Leer)) return Array.Empty<Cliente>();
        var texto = (filtro ?? string.Empty).Trim();
        return UoW.Clientes.Listar()
            .Where(c => texto.Length == 0
                || c.RazonSocial.Contains(texto, StringComparison.OrdinalIgnoreCase)
                || c.Documento.Contains(texto, StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => c.RazonSocial)
            .ToList();
    }

    public Cliente? Obtener(int id) => Autorizar(Modulo.Clientes, Accion.Leer) ? UoW.Clientes.Obtener(id) : null;

    public Result Guardar(Cliente cliente)
    {
        var autorizacion = Autorizar(Modulo.Clientes, cliente.Id == 0 ? Accion.Crear : Accion.Editar);
        if (!autorizacion) return autorizacion;

        cliente.RazonSocial = (cliente.RazonSocial ?? string.Empty).Trim();
        cliente.Documento = (cliente.Documento ?? string.Empty).Trim();
        if (cliente.RazonSocial.Length == 0) return Result.Fallo("La razón social es obligatoria.");

        bool duplicado = UoW.Clientes.Listar().Any(c =>
            c.Id != cliente.Id &&
            (c.Documento.Equals(cliente.Documento, StringComparison.OrdinalIgnoreCase) && cliente.Documento.Length > 0));
        if (duplicado) return Result.Fallo("Ya existe un cliente con ese documento.");

        bool esNuevo = cliente.Id == 0;
        if (esNuevo) UoW.Clientes.Agregar(cliente);
        else UoW.Clientes.Actualizar(cliente);
        Auditar(Modulo.Clientes, esNuevo ? Accion.Crear : Accion.Editar, "Cliente", cliente.Id, cliente.RazonSocial);
        UoW.GuardarCambios();
        return Result.Ok();
    }

    public Result Eliminar(int id)
    {
        var autorizacion = Autorizar(Modulo.Clientes, Accion.Eliminar);
        if (!autorizacion) return autorizacion;
        if (UoW.Clientes.Obtener(id) == null) return Result.Fallo("No se encontró el cliente.");

        bool conMovimientos = UoW.MovimientosCuenta.Listar()
            .Any(m => m.Tipo == TipoCuenta.Cliente && m.EntidadId == id)
            || UoW.Facturas.Listar().Any(f => f.ClienteId == id);
        if (conMovimientos) return Result.Fallo("El cliente tiene facturas o movimientos; no se puede eliminar.");

        UoW.Clientes.Eliminar(id);
        Auditar(Modulo.Clientes, Accion.Eliminar, "Cliente", id, "Eliminado");
        UoW.GuardarCambios();
        return Result.Ok();
    }
}

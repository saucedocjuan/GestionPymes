using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;

namespace GestionPymes.Application.Authorization;

/// <summary>
/// Matriz de permisos. Se comprueba en los servicios, nunca sólo en la interfaz.
/// `Aprobar` queda reservado a Administrador: anular un comprobante pagado
/// requiere una segunda autoridad además de quien puede anular.
/// </summary>
public static class Permisos
{
    private static readonly Dictionary<Rol, Dictionary<Modulo, Accion[]>> Matriz = new()
    {
        [Rol.Administrador] = Enum.GetValues<Modulo>().ToDictionary(m => m, _ => Enum.GetValues<Accion>()),
        [Rol.Vendedor] = new()
        {
            [Modulo.Clientes] = new[] { Accion.Leer, Accion.Crear, Accion.Editar },
            [Modulo.Facturacion] = new[] { Accion.Leer, Accion.Crear, Accion.Editar, Accion.Anular },
            [Modulo.Cuentas] = new[] { Accion.Leer, Accion.Crear, Accion.Editar },
            [Modulo.Productos] = new[] { Accion.Leer },
            [Modulo.Inicio] = new[] { Accion.Leer },
            [Modulo.Reportes] = new[] { Accion.Leer },
            [Modulo.Contabilidad] = new[] { Accion.Leer },
            [Modulo.Tesoreria] = new[] { Accion.Leer, Accion.Crear },
            [Modulo.Sucursales] = new[] { Accion.Leer },
            [Modulo.Actualizaciones] = new[] { Accion.Leer }
        },
        [Rol.Almacenero] = new()
        {
            [Modulo.Productos] = new[] { Accion.Leer, Accion.Crear, Accion.Editar },
            [Modulo.Inventario] = new[] { Accion.Leer, Accion.Crear, Accion.Editar },
            [Modulo.Proveedores] = new[] { Accion.Leer, Accion.Crear, Accion.Editar },
            [Modulo.Compras] = new[] { Accion.Leer, Accion.Crear, Accion.Editar, Accion.Anular },
            [Modulo.Inicio] = new[] { Accion.Leer },
            [Modulo.Reportes] = new[] { Accion.Leer },
            [Modulo.Contabilidad] = new[] { Accion.Leer },
            [Modulo.Tesoreria] = new[] { Accion.Leer },
            [Modulo.Sucursales] = new[] { Accion.Leer },
            [Modulo.Actualizaciones] = new[] { Accion.Leer }
        },
        [Rol.Consulta] = Enum.GetValues<Modulo>().ToDictionary(m => m, _ => new[] { Accion.Leer })
    };

    public static bool Puede(Rol rol, Modulo modulo, Accion accion) =>
        Matriz.TryGetValue(rol, out var modulos)
        && modulos.TryGetValue(modulo, out var acciones)
        && acciones.Contains(accion);

    public static Result Exigir(ICurrentUser usuario, Modulo modulo, Accion accion)
    {
        if (!usuario.Autenticado)
            return Result.Fallo("No hay una sesión activa.");
        return Puede(usuario.Rol, modulo, accion)
            ? Result.Ok()
            : Result.Fallo($"El rol {usuario.Rol} no puede {accion.ToString().ToLowerInvariant()} {modulo}.");
    }
}

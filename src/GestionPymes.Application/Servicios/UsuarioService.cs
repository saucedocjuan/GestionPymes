using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

public sealed class UsuarioService : ServicioBase
{
    private readonly IPasswordHasher _hasher;

    public UsuarioService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj, IPasswordHasher hasher)
        : base(uow, usuario, reloj) => _hasher = hasher;

    public IReadOnlyList<Usuario> Listar() => UoW.Usuarios.Listar().OrderBy(u => u.NombreUsuario).ToList();

    public Result Guardar(Usuario usuario, string password, string confirmacion)
    {
        var autorizacion = Autorizar(Modulo.Usuarios, usuario.Id == 0 ? Accion.Crear : Accion.Editar);
        if (!autorizacion) return autorizacion;

        usuario.NombreUsuario = (usuario.NombreUsuario ?? string.Empty).Trim();
        usuario.Nombre = (usuario.Nombre ?? string.Empty).Trim();
        if (usuario.NombreUsuario.Length == 0 || usuario.Nombre.Length == 0)
            return Result.Fallo("El usuario y el nombre son obligatorios.");
        if (UoW.Usuarios.Listar().Any(u => u.Id != usuario.Id &&
                u.NombreUsuario.Equals(usuario.NombreUsuario, StringComparison.OrdinalIgnoreCase)))
            return Result.Fallo("Ya existe ese nombre de usuario.");

        bool esNuevo = usuario.Id == 0;
        if (esNuevo)
        {
            if (password.Length == 0) return Result.Fallo("La contraseña es obligatoria.");
            if (password != confirmacion) return Result.Fallo("Las contraseñas no coinciden.");
            if (password.Length < 8) return Result.Fallo("La contraseña debe tener al menos 8 caracteres.");
            (usuario.Salt, usuario.PasswordHash) = _hasher.Crear(password);
            usuario.DebeCambiarPassword = false;
            UoW.Usuarios.Agregar(usuario);
        }
        else
        {
            var actual = UoW.Usuarios.Obtener(usuario.Id)!;
            usuario.Salt = actual.Salt;
            usuario.PasswordHash = actual.PasswordHash;
            usuario.UltimoAcceso = actual.UltimoAcceso;
            if (password.Length > 0)
            {
                if (password != confirmacion) return Result.Fallo("Las contraseñas no coinciden.");
                if (password.Length < 8) return Result.Fallo("La contraseña debe tener al menos 8 caracteres.");
                (usuario.Salt, usuario.PasswordHash) = _hasher.Crear(password);
            }
            UoW.Usuarios.Actualizar(usuario);
        }

        Auditar(Modulo.Usuarios, esNuevo ? Accion.Crear : Accion.Editar, "Usuario", usuario.Id, usuario.NombreUsuario);
        UoW.GuardarCambios();
        return Result.Ok();
    }

    /// <summary>Cambio de contraseña del propio usuario; válido incluso para el rol Consulta.</summary>
    public Result CambiarMiPassword(string actual, string nueva, string confirmacion)
    {
        if (!Usuario.Autenticado) return Result.Fallo("Debe iniciar sesión.");
        var usuario = UoW.Usuarios.Obtener(Usuario.Id);
        if (usuario == null) return Result.Fallo("No se encontró el usuario.");
        if (!_hasher.Verificar(actual ?? string.Empty, usuario.Salt, usuario.PasswordHash))
            return Result.Fallo("La contraseña actual es incorrecta.");
        if (nueva != confirmacion) return Result.Fallo("Las contraseñas nuevas no coinciden.");
        if (nueva.Length < 8) return Result.Fallo("La contraseña debe tener al menos 8 caracteres.");
        if (nueva == actual) return Result.Fallo("La contraseña nueva debe ser diferente de la actual.");

        (usuario.Salt, usuario.PasswordHash) = _hasher.Crear(nueva);
        usuario.DebeCambiarPassword = false;
        UoW.Usuarios.Actualizar(usuario);
        Auditar(Modulo.Usuarios, Accion.Editar, "Usuario", usuario.Id, "Cambio de contraseña");
        UoW.GuardarCambios();
        if (Usuario is SesionActual sesion) sesion.Iniciar(usuario);
        return Result.Ok();
    }

    public Result Eliminar(int id)
    {
        var autorizacion = Autorizar(Modulo.Usuarios, Accion.Eliminar);
        if (!autorizacion) return autorizacion;
        if (id == Usuario.Id) return Result.Fallo("No puede eliminar su propio usuario.");
        if (UoW.Usuarios.Obtener(id) == null) return Result.Fallo("No se encontró el usuario.");
        UoW.Usuarios.Eliminar(id);
        Auditar(Modulo.Usuarios, Accion.Eliminar, "Usuario", id, "Eliminado");
        UoW.GuardarCambios();
        return Result.Ok();
    }
}

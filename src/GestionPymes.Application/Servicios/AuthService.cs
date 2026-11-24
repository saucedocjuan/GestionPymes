using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

/// <summary>Autenticación local. Sin sesión, la capa de aplicación no permite escrituras.</summary>
public sealed class AuthService : ServicioBase
{
    private readonly IPasswordHasher _hasher;
    private readonly SesionActual _sesion;

    public AuthService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj,
        IPasswordHasher hasher, SesionActual sesion) : base(uow, usuario, reloj)
    {
        _hasher = hasher;
        _sesion = sesion;
    }

    public Result<Usuario> Iniciar(string nombreUsuario, string password)
    {
        var usuario = UoW.Usuarios.Listar().FirstOrDefault(u =>
            u.NombreUsuario.Equals(nombreUsuario.Trim(), StringComparison.OrdinalIgnoreCase));

        if (usuario == null || !usuario.Activo) return Result<Usuario>.Fallo("Usuario o contraseña incorrectos.");
        if (!_hasher.Verificar(password ?? string.Empty, usuario.Salt, usuario.PasswordHash))
            return Result<Usuario>.Fallo("Usuario o contraseña incorrectos.");

        usuario.UltimoAcceso = Reloj.Ahora;
        if (_hasher.RequiereMigracion(usuario.PasswordHash))
        {
            (usuario.Salt, usuario.PasswordHash) = _hasher.Crear(password ?? string.Empty);
        }
        UoW.Usuarios.Actualizar(usuario);
        UoW.Auditoria.Agregar(new Auditoria
        {
            Fecha = Reloj.Ahora, UsuarioId = usuario.Id, UsuarioNombre = usuario.Nombre,
            Modulo = Modulo.Inicio, Accion = Accion.Leer, Entidad = "Sesión",
            EntidadId = usuario.Id, Detalle = "Inicio de sesión"
        });
        UoW.GuardarCambios();

        _sesion.Iniciar(usuario);
        return Result<Usuario>.Ok(usuario);
    }

    public void Cerrar() => _sesion.Cerrar();
}

/// <summary>Estado de sesión compartido entre la capa de aplicación y la UI.</summary>
public sealed class SesionActual : ICurrentUser
{
    private Usuario? _usuario;

    public bool Autenticado => _usuario != null;
    public int Id => _usuario?.Id ?? 0;
    public string Nombre => _usuario?.Nombre ?? string.Empty;
    public Rol Rol => _usuario?.Rol ?? Rol.Consulta;
    public Usuario? Usuario => _usuario;

    public event EventHandler? Cambiado;

    public void Iniciar(Usuario usuario)
    {
        _usuario = usuario;
        Cambiado?.Invoke(this, EventArgs.Empty);
    }

    public void Cerrar()
    {
        _usuario = null;
        Cambiado?.Invoke(this, EventArgs.Empty);
    }
}

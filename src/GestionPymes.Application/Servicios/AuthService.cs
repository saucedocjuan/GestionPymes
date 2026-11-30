using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Common;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

/// <summary>Autenticación local. Sin sesión, la capa de aplicación no permite escrituras.</summary>
public sealed class AuthService : ServicioBase
{
    private const string MensajeGenerico = "Usuario o contraseña incorrectos.";
    public const int MaxIntentosFallidos = 5;
    public static readonly TimeSpan DuracionBloqueo = TimeSpan.FromMinutes(15);

    private readonly IPasswordHasher _hasher;
    private readonly SesionActual _sesion;

    public AuthService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj,
        IPasswordHasher hasher, SesionActual sesion) : base(uow, usuario, reloj)
    {
        _hasher = hasher;
        _sesion = sesion;
    }

    /// <summary>
    /// Devuelve un DTO sin secretos (SEC-05). El bloqueo temporal se aplica en el
    /// servicio, no en la UI, y el mensaje nunca revela si el usuario existe (SEC-02).
    /// </summary>
    public Result<UsuarioDto> Iniciar(string nombreUsuario, string password)
    {
        var usuario = UoW.Usuarios.Listar().FirstOrDefault(u =>
            u.NombreUsuario.Equals(nombreUsuario.Trim(), StringComparison.OrdinalIgnoreCase));

        if (usuario == null || !usuario.Activo) return Result<UsuarioDto>.Fallo(MensajeGenerico);

        // While blocked, don't even pay the PBKDF2 cost.
        if (usuario.BloqueadoHasta is { } hasta && hasta > Reloj.Ahora)
            return Result<UsuarioDto>.Fallo(MensajeGenerico);

        if (!_hasher.Verificar(password ?? string.Empty, usuario.Salt, usuario.PasswordHash))
            return RegistrarFallo(usuario);

        usuario.IntentosFallidos = 0;
        usuario.BloqueadoHasta = null;
        usuario.UltimoIntentoFallido = null;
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
        return Result<UsuarioDto>.Ok(UsuarioDto.Desde(usuario));
    }

    private Result<UsuarioDto> RegistrarFallo(Usuario usuario)
    {
        // A lock whose window already ended is a fresh streak.
        if (usuario.BloqueadoHasta.HasValue && usuario.BloqueadoHasta <= Reloj.Ahora)
        {
            usuario.IntentosFallidos = 0;
            usuario.BloqueadoHasta = null;
        }

        usuario.IntentosFallidos++;
        usuario.UltimoIntentoFallido = Reloj.Ahora;
        string detalle = "Inicio de sesión fallido";
        if (usuario.IntentosFallidos >= MaxIntentosFallidos)
        {
            usuario.BloqueadoHasta = Reloj.Ahora + DuracionBloqueo;
            detalle = "Inicio de sesión bloqueado temporalmente";
        }

        UoW.Usuarios.Actualizar(usuario);
        UoW.Auditoria.Agregar(new Auditoria
        {
            Fecha = Reloj.Ahora, UsuarioId = usuario.Id, UsuarioNombre = usuario.Nombre,
            Modulo = Modulo.Inicio, Accion = Accion.Leer, Entidad = "Sesión",
            EntidadId = usuario.Id, Detalle = detalle
        });
        UoW.GuardarCambios();
        return Result<UsuarioDto>.Fallo(MensajeGenerico);
    }

    public void Cerrar()
    {
        _sesion.Cerrar();
        ContextoEmpresa.Restablecer();
    }
}

/// <summary>Estado de sesión compartido entre la capa de aplicación y la UI.</summary>
public sealed class SesionActual : ICurrentUser
{
    private Usuario? _usuario;

    public bool Autenticado => _usuario != null;
    public int Id => _usuario?.Id ?? 0;
    public string Nombre => _usuario?.Nombre ?? string.Empty;
    public Rol Rol => _usuario?.Rol ?? Rol.Consulta;
    public int EmpresaId => ContextoEmpresa.Id;
    public bool DebeCambiarPassword => _usuario?.DebeCambiarPassword ?? false;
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

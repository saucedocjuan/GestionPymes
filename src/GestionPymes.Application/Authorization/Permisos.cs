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
    // Núcleo: no se puede desactivar sin dejar la instalación ingobernable.
    private static readonly HashSet<Modulo> ModulosNucleo = new HashSet<Modulo>(new[]
    {
        Modulo.Inicio, Modulo.Usuarios, Modulo.Configuracion, Modulo.Auditoria, Modulo.Actualizaciones
    });

    private static readonly Modulo[] Opcionales = Enum.GetValues<Modulo>()
        .Where(m => !ModulosNucleo.Contains(m)).ToArray();

    private static readonly Dictionary<Modulo, string> Etiquetas = new()
    {
        [Modulo.Inicio] = "Inicio",
        [Modulo.Clientes] = "Clientes",
        [Modulo.Proveedores] = "Proveedores",
        [Modulo.Productos] = "Productos",
        [Modulo.Inventario] = "Inventario",
        [Modulo.Facturacion] = "Facturación",
        [Modulo.Compras] = "Compras",
        [Modulo.Cuentas] = "Cuentas",
        [Modulo.Reportes] = "Reportes",
        [Modulo.Usuarios] = "Usuarios",
        [Modulo.Configuracion] = "Configuración",
        [Modulo.Electronica] = "Fact. electrónica",
        [Modulo.Contabilidad] = "Contabilidad",
        [Modulo.Tesoreria] = "Tesorería",
        [Modulo.Sucursales] = "Sucursales",
        [Modulo.ReportesAvanzados] = "Reportes avanzados",
        [Modulo.Actualizaciones] = "Actualizaciones",
        [Modulo.Auditoria] = "Auditoría"
    };

    // Lista separada por comas, persistida en EmpresaConfig. Vacía = todo activo
    // (comportamiento de instalaciones anteriores a esta versión).
    private static HashSet<Modulo> _activos = new(Enum.GetValues<Modulo>());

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
            [Modulo.Electronica] = new[] { Accion.Leer },
            [Modulo.ReportesAvanzados] = new[] { Accion.Leer },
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
            [Modulo.Electronica] = new[] { Accion.Leer },
            [Modulo.ReportesAvanzados] = new[] { Accion.Leer },
            [Modulo.Actualizaciones] = new[] { Accion.Leer }
        },
        [Rol.Consulta] = Enum.GetValues<Modulo>().ToDictionary(m => m, _ => new[] { Accion.Leer })
    };

    public static IReadOnlyList<Modulo> ModulosOpcionales => Opcionales;

    public static bool EsModuloOpcional(Modulo modulo) => Opcionales.Contains(modulo);

    public static string EtiquetaModulo(Modulo modulo) =>
        Etiquetas.TryGetValue(modulo, out var etiqueta) ? etiqueta : modulo.ToString();

    public static bool ModuloActivo(Modulo modulo) =>
        ModulosNucleo.Contains(modulo) || Volatile.Read(ref _activos).Contains(modulo);

    /// <summary>Configura la activación global. Cadena vacía o inválida = todo activo.</summary>
    public static void ConfigurarModulosActivos(string? csv)
    {
        var activos = new HashSet<Modulo>();
        if (!string.IsNullOrWhiteSpace(csv))
            foreach (string parte in csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (Enum.TryParse<Modulo>(parte, ignoreCase: true, out var modulo))
                    activos.Add(modulo);
        if (activos.Count == 0) activos = new HashSet<Modulo>(Enum.GetValues<Modulo>());
        Volatile.Write(ref _activos, activos);
    }

    public static bool Puede(Rol rol, Modulo modulo, Accion accion) =>
        ModuloActivo(modulo)
        && Matriz.TryGetValue(rol, out var modulos)
        && modulos.TryGetValue(modulo, out var acciones)
        && acciones.Contains(accion);

    public static Result Exigir(ICurrentUser usuario, Modulo modulo, Accion accion)
    {
        if (!usuario.Autenticado)
            return Result.Fallo("No hay una sesión activa.");
        if (!ModuloActivo(modulo))
            return Result.Fallo($"El módulo {EtiquetaModulo(modulo)} está desactivado en esta instalación.");
        return Puede(usuario.Rol, modulo, accion)
            ? Result.Ok()
            : Result.Fallo($"El rol {usuario.Rol} no puede {accion.ToString().ToLowerInvariant()} {modulo}.");
    }
}

using GestionPymes.Application.Abstractions;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;

namespace GestionPymes.Tests;

/// <summary>Regresiones del Sprint 2 (seguridad) del plan de remediación.</summary>
public class SeguridadP1Tests
{
    [Fact]
    public void Cinco_fallos_bloquean_la_cuenta_y_el_tiempo_la_desbloquea()
    {
        using var esc = new Escenario();
        esc.Sesion.Cerrar();

        for (int i = 0; i < AuthService.MaxIntentosFallidos; i++)
            Assert.False(esc.Auth.Iniciar("admin", "Mala12345!"));

        var bloqueado = esc.UoW.Usuarios.Obtener(1)!;
        Assert.Equal(AuthService.MaxIntentosFallidos, bloqueado.IntentosFallidos);
        Assert.NotNull(bloqueado.BloqueadoHasta);
        Assert.Contains(esc.UoW.Auditoria.Listar(),
            a => a.Modulo == Modulo.Inicio && a.Detalle.Contains("bloqueado", StringComparison.OrdinalIgnoreCase));

        // Con la cuenta bloqueada, incluso la clave correcta falla sin contar el intento.
        Assert.False(esc.Auth.Iniciar("admin", "Admin1234!"));
        Assert.Equal(AuthService.MaxIntentosFallidos, esc.UoW.Usuarios.Obtener(1)!.IntentosFallidos);

        esc.Reloj.Ahora = bloqueado.BloqueadoHasta!.Value.AddMinutes(1);
        Assert.True(esc.Auth.Iniciar("admin", "Admin1234!"));
        var rehabilitado = esc.UoW.Usuarios.Obtener(1)!;
        Assert.Equal(0, rehabilitado.IntentosFallidos);
        Assert.Null(rehabilitado.BloqueadoHasta);
        Assert.Null(rehabilitado.UltimoIntentoFallido);
    }

    [Fact]
    public void La_clave_temporal_bloquea_los_servicios_hasta_cambiarla()
    {
        using var esc = new Escenario();
        esc.Sesion.Usuario!.DebeCambiarPassword = true;

        var bloqueado = esc.Clientes.Guardar(new Cliente { RazonSocial = "Bloqueado" });
        Assert.False(bloqueado.Exito);
        Assert.Contains("contraseña", bloqueado.Error, StringComparison.OrdinalIgnoreCase);

        esc.Sesion.Usuario.DebeCambiarPassword = false;
        Assert.True(esc.Clientes.Guardar(new Cliente { RazonSocial = "Permitido" }));
    }

    [Fact]
    public void Login_no_devuelve_el_hash_y_listar_usuarios_exige_permiso()
    {
        using var esc = new Escenario();
        var dto = esc.Auth.Iniciar("admin", "Admin1234!");
        Assert.True(dto);
        Assert.Equal("admin", dto.Valor!.NombreUsuario);
        Assert.DoesNotContain(dto.Valor.GetType().GetProperties(),
            p => p.Name is "PasswordHash" or "Salt");

        var listado = esc.Usuarios.Listar();
        Assert.NotEmpty(listado);
        Assert.All(listado, u =>
            Assert.DoesNotContain(u.GetType().GetProperties(),
                p => p.Name is "PasswordHash" or "Salt"));

        esc.Iniciar(Rol.Vendedor); // sin módulo Usuarios
        Assert.Empty(esc.Usuarios.Listar());
    }

    [Fact]
    public void Las_lecturas_de_servicio_respetan_la_matriz_de_permisos()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var producto = esc.CrearProducto();
        esc.CrearFactura(cliente, producto);
        Assert.Single(esc.Facturas.Listar());

        esc.Iniciar(Rol.Almacenero); // sin Facturación/Leer
        Assert.Empty(esc.Facturas.Listar());
        Assert.Null(esc.Facturas.Obtener(1));
        Assert.NotEmpty(esc.Productos.Listar()); // sí tiene Productos/Leer
    }

    [Fact]
    public void Restaurar_pasa_por_el_servicio_y_solo_acepta_dumps_del_destino()
    {
        using var esc = new Escenario();
        string directorio = Path.Combine(Path.GetTempPath(), "gp-restore-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directorio);
        string archivo = Path.Combine(directorio, "gestionpymes-prueba.dump");
        File.WriteAllText(archivo, "dump de prueba");
        var respaldador = new RespaldadorFalso();
        var backup = new BackupService(esc.UoW, esc.Sesion, esc.Reloj, respaldador);
        try
        {
            Assert.True(backup.Configurar(true, 12, directorio, 3).Exito);
            esc.Iniciar(Rol.Consulta);
            Assert.False(backup.Restaurar(archivo).Exito);

            esc.Iniciar(Rol.Administrador);
            Assert.False(backup.Restaurar(Path.Combine(Path.GetTempPath(), "fuera.dump")).Exito);
            Assert.Equal(0, respaldador.Restaurados);

            Assert.True(backup.Restaurar(archivo).Exito);
            Assert.Equal(1, respaldador.Restaurados);
        }
        finally
        {
            Directory.Delete(directorio, recursive: true);
        }
    }

    [Fact]
    public void La_politica_de_claves_rechaza_contrasenas_debiles()
    {
        using var esc = new Escenario();
        var usuario = new Usuario { NombreUsuario = "debil", Nombre = "Prueba" };
        Assert.False(esc.Usuarios.Guardar(usuario, "abc", "abc").Exito);
        Assert.False(esc.Usuarios.Guardar(usuario, "abcdefgh", "abcdefgh").Exito);
        Assert.True(esc.Usuarios.Guardar(usuario, "ClaveSegura123!", "ClaveSegura123!").Exito);
    }

    private sealed class RespaldadorFalso : IRespaldador
    {
        public int Restaurados { get; private set; }
        public string Crear(string? archivo = null, int timeoutSegundos = 120) =>
            archivo ?? "respaldo.dump";
        public void Verificar(string archivo) { }
        public void Restaurar(string archivo, int timeoutSegundos = 600) => Restaurados++;
    }
}

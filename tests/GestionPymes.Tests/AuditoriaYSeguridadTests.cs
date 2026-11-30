using GestionPymes.Domain;
using GestionPymes.Infrastructure.Persistencia;

namespace GestionPymes.Tests;

public class AuditoriaYSeguridadTests
{
    [Fact]
    public void Cambiar_contraseña_valida_la_actual_y_quita_el_obligatorio()
    {
        using var esc = new Escenario();
        var admin = esc.UoW.Usuarios.Obtener(1)!;
        esc.Sesion.Iniciar(admin);
        Assert.True(admin.DebeCambiarPassword);

        Assert.False(esc.Usuarios.CambiarMiPassword("Incorrecta123!", "Nueva12345!", "Nueva12345!"));
        Assert.False(esc.Usuarios.CambiarMiPassword("Admin1234!", "Nueva12345!", "Distinta123!"));
        Assert.True(admin.DebeCambiarPassword);

        Assert.True(esc.Usuarios.CambiarMiPassword("Admin1234!", "Nueva12345!", "Nueva12345!"));
        Assert.False(esc.UoW.Usuarios.Obtener(1)!.DebeCambiarPassword);
        Assert.False(esc.Sesion.Usuario!.DebeCambiarPassword);
        Assert.True(esc.Auth.Iniciar("admin", "Nueva12345!"));
        Assert.False(esc.Auth.Iniciar("admin", "Admin1234!"));
    }

    [Fact]
    public void Cambiar_contraseña_exige_sesion_iniciada()
    {
        using var esc = new Escenario();
        esc.Sesion.Cerrar();
        var resultado = esc.Usuarios.CambiarMiPassword("Admin1234!", "Nueva12345!", "Nueva12345!");
        Assert.False(resultado);
        Assert.Contains("sesión", resultado.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Auditoria_registra_usuario_modulo_y_accion_y_sobrevive_al_reinicio()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var producto = esc.CrearProducto();
        var factura = esc.CrearFactura(cliente, producto);
        Assert.True(esc.Facturas.MarcarPagada(factura.Id, "Efectivo"));

        var auditorias = esc.UoW.Auditoria.Listar();
        Assert.Contains(auditorias, a => a.Entidad == "Cliente" && a.Accion == Accion.Crear && a.UsuarioNombre == "QA");
        Assert.Contains(auditorias, a => a.Entidad == "Factura" && a.Accion == Accion.Editar && a.EntidadId == factura.Id);
        Assert.NotEmpty(auditorias.Where(a => a.Fecha.Year == 2026));

        var otro = new UnidadDeTrabajoMemoria(esc.UoW.Archivo);
        Assert.True(otro.Auditoria.Listar().Count >= auditorias.Count);
    }

    [Fact]
    public void Auditoria_tambien_registra_el_ingreso_al_sistema()
    {
        using var esc = new Escenario();
        esc.Sesion.Cerrar();
        Assert.True(esc.Auth.Iniciar("admin", "Admin1234!"));
        Assert.Contains(esc.UoW.Auditoria.Listar(),
            a => a.Modulo == Modulo.Inicio && a.Entidad == "Sesión" && a.UsuarioNombre == "Administrador");
    }

    [Fact]
    public void Auditoria_no_admite_modificacion_ni_borrado_en_el_backend_local()
    {
        using var esc = new Escenario();
        esc.CrearCliente();
        var registros = esc.UoW.Auditoria.Listar();
        var registro = registros.First(a => a.Entidad == "Cliente");

        Assert.Throws<InvalidOperationException>(() => esc.UoW.Auditoria.Actualizar(registro));
        Assert.Throws<InvalidOperationException>(() => esc.UoW.Auditoria.Eliminar(registro.Id));
        Assert.Equal(registros.Count, esc.UoW.Auditoria.Listar().Count);
    }

    [Fact]
    public void Visor_de_auditoria_exige_su_propio_permiso_y_filtra()
    {
        using var esc = new Escenario();
        esc.CrearCliente();

        Assert.Contains(esc.Auditoria.Listar(modulo: Modulo.Clientes),
            a => a.Entidad == "Cliente" && a.Accion == Accion.Crear);
        Assert.NotEmpty(esc.Auditoria.Listar(texto: "Cliente QA"));

        esc.Iniciar(Rol.Consulta);
        Assert.True(esc.Auditoria.ExigirAcceso());
        esc.Iniciar(Rol.Vendedor);
        Assert.False(esc.Auditoria.ExigirAcceso());
        Assert.Empty(esc.Auditoria.Listar());
    }
}

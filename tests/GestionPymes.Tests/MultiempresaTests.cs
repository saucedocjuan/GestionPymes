using GestionPymes.Domain.Common;

namespace GestionPymes.Tests;

public class MultiempresaTests
{
    [Fact]
    public void Los_datos_de_una_empresa_no_son_visibles_en_otra()
    {
        using var esc = new Escenario();
        var clienteUno = esc.CrearCliente("20-11111111-1");
        Assert.Single(esc.Clientes.Listar());

        Assert.True(esc.Empresas.Crear("Sucursal Norte"));
        var empresa = esc.Empresas.ListarActivas().Single(e => e.Nombre == "Sucursal Norte");
        Assert.True(esc.Empresas.Seleccionar(empresa.Id));
        Assert.Equal(empresa.Id, esc.Sesion.EmpresaId);

        Assert.Empty(esc.Clientes.Listar());
        Assert.Empty(esc.Auditoria.Listar().Where(a => a.Entidad == "Cliente"));

        var clienteDos = esc.CrearCliente("20-11111111-1");
        Assert.NotEqual(clienteUno.Id, clienteDos.Id);

        ContextoEmpresa.Id = ContextoEmpresa.Principal;
        var listaUno = esc.Clientes.Listar();
        Assert.Single(listaUno);
        Assert.Equal("20-11111111-1", listaUno[0].Documento);
        Assert.DoesNotContain(listaUno, c => c.Id == clienteDos.Id);

        ContextoEmpresa.Id = empresa.Id;
        var listaDos = esc.Clientes.Listar();
        Assert.Single(listaDos);
        Assert.DoesNotContain(listaDos, c => c.Id == clienteUno.Id);
    }

    [Fact]
    public void Una_empresa_nueva_recibe_configuracion_caja_deposito_y_administrador()
    {
        using var esc = new Escenario();
        Assert.True(esc.Empresas.Crear("Talleres SRL"));
        var empresa = esc.Empresas.ListarActivas().Single(e => e.Nombre == "Talleres SRL");

        ContextoEmpresa.Id = empresa.Id;
        Assert.NotEmpty(esc.Configuracion.Obtener().Nombre);
        Assert.NotEmpty(esc.Tesoreria.Cajas());
        Assert.NotEmpty(esc.UoW.Depositos.Listar());
        Assert.Contains(esc.Usuarios.Listar(), u => u.Rol == GestionPymes.Domain.Rol.Administrador);
        Assert.Empty(esc.Productos.Listar());
        Assert.Empty(esc.Facturas.Listar());
    }

    [Fact]
    public void Un_id_de_otra_empresa_no_puede_obtenerse_ni_modificarse()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();

        Assert.True(esc.Empresas.Crear("Otra"));
        var empresa = esc.Empresas.ListarActivas().Single(e => e.Nombre == "Otra");
        ContextoEmpresa.Id = empresa.Id;

        Assert.Null(esc.UoW.Clientes.Obtener(cliente.Id));
        Assert.Throws<InvalidOperationException>(() =>
            esc.UoW.Clientes.Actualizar(new GestionPymes.Domain.Entities.Cliente
            {
                Id = cliente.Id, RazonSocial = "Intento de cruce", Documento = "20-33333333-3"
            }));
    }
}

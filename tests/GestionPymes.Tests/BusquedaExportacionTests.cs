using GestionPymes.Application.Authorization;
using GestionPymes.Domain;

namespace GestionPymes.Tests;

public class BusquedaExportacionTests
{
    [Fact]
    public void La_busqueda_global_encuentra_clientes_y_comprobantes()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente("20-22222222-2");
        var producto = esc.CrearProducto();
        var factura = esc.CrearFactura(cliente, producto);

        var clientes = esc.Busqueda.Buscar(cliente.RazonSocial);
        Assert.Contains(clientes, r => r.Tipo == "Cliente" && r.Id == cliente.Id);
        var facturas = esc.Busqueda.Buscar(factura.Numero);
        Assert.Contains(facturas, r => r.Tipo == "Factura" && r.Id == factura.Id);
        Assert.Empty(esc.Busqueda.Buscar("a"));
    }

    [Fact]
    public void La_busqueda_respeta_los_permisos_del_rol()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        esc.Iniciar(Rol.Vendedor);

        var resultados = esc.Busqueda.Buscar("QA");
        Assert.Contains(resultados, r => r.Tipo == "Cliente" && r.Id == cliente.Id);
        Assert.DoesNotContain(resultados, r => r.Tipo == "Usuario");
    }

    [Fact]
    public void La_exportacion_genera_tablas_y_respeta_modulos_desactivados()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var tabla = esc.Exportacion.Obtener(Modulo.Clientes);

        Assert.Equal("Clientes", tabla.Nombre);
        Assert.Contains("Documento", tabla.Columnas);
        Assert.Contains(tabla.Filas, fila => fila[0] is int id && id == cliente.Id);

        Permisos.ConfigurarModulosActivos("Clientes,Inicio,Usuarios,Configuracion,Auditoria,Actualizaciones");
        try
        {
            Assert.DoesNotContain(Modulo.Facturacion, esc.Exportacion.ModulosDisponibles());
            Assert.Empty(esc.Exportacion.Obtener(Modulo.Facturacion).Filas);
        }
        finally
        {
            Permisos.ConfigurarModulosActivos(null);
        }
    }
}

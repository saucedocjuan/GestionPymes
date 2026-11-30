using GestionPymes.Domain;

namespace GestionPymes.Tests;

public class ImportacionTests
{
    private static string EscribirCsv(string contenido)
    {
        string archivo = Path.Combine(Path.GetTempPath(), "gp-import-" + Guid.NewGuid().ToString("N") + ".csv");
        File.WriteAllText(archivo, contenido, System.Text.Encoding.UTF8);
        return archivo;
    }

    [Fact]
    public void Importa_clientes_desde_csv_con_encabezados_en_espanol()
    {
        using var esc = new Escenario();
        string archivo = EscribirCsv(
            "Razón social,Documento,Teléfono,Email,Condición IVA,Límite,Activo\n" +
            "Cliente Importado,20-44444444-4,555-1234,importado@ejemplo.com,Responsable Inscripto,1000,Sí\n");

        var informe = esc.Importacion.Importar(archivo, Modulo.Clientes);

        Assert.Equal(1, informe.Importadas);
        Assert.Empty(informe.Errores);
        var cliente = Assert.Single(esc.Clientes.Listar());
        Assert.Equal("Cliente Importado", cliente.RazonSocial);
        Assert.Equal("20-44444444-4", cliente.Documento);
        Assert.Equal(1000m, cliente.LimiteCredito);
        File.Delete(archivo);
    }

    [Fact]
    public void Importa_productos_y_registra_el_stock_inicial_como_movimiento()
    {
        using var esc = new Escenario();
        string archivo = EscribirCsv(
            "Código,Nombre,Precio compra,Precio venta,Stock,Mínimo,IVA,Activo\n" +
            "IMP-1,Producto importado,10,15,7,2,21,Sí\n");

        var informe = esc.Importacion.Importar(archivo, Modulo.Productos);

        Assert.Equal(1, informe.Importadas);
        var producto = Assert.Single(esc.Productos.Listar());
        Assert.Equal("IMP-1", producto.Codigo);
        Assert.Equal(15m, producto.PrecioVenta);
        Assert.Equal(7m, producto.Stock);
        Assert.Contains(esc.UoW.MovimientosStock.Listar(), m => m.ProductoId == producto.Id);
        File.Delete(archivo);
    }

    [Fact]
    public void Un_rol_sin_permiso_de_crear_no_puede_importar()
    {
        using var esc = new Escenario();
        string archivo = EscribirCsv("Razón social,Documento\nSin permiso,20-55555555-5\n");
        esc.Iniciar(Rol.Consulta);

        var informe = esc.Importacion.Importar(archivo, Modulo.Clientes);

        Assert.Equal(0, informe.Importadas);
        Assert.NotEmpty(informe.Errores);
        Assert.Empty(esc.Clientes.Listar());
        File.Delete(archivo);
    }
}

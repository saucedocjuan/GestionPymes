using GestionPymes.Application.Servicios;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using Xunit;

namespace GestionPymes.Tests;

public sealed class TomaInventarioTests
{
    [Fact]
    public void La_toma_fisica_ajusta_el_deposito_y_el_stock_global_por_la_diferencia()
    {
        using var esc = new Escenario();
        int depositoId = esc.UoW.Depositos.Listar().First(d => d.Codigo == "PRINCIPAL").Id;
        var producto = esc.CrearProducto(stock: 0m, precio: 100m);
        Assert.True(esc.Inventario.IngresarLote(producto.Id, depositoId, "L-QA-1", 10m, 50m, null));
        int movimientos = esc.UoW.MovimientosStock.Listar().Count;

        var faltante = esc.Inventario.TomarInventario(depositoId,
            new[] { new ConteoProducto(producto.Id, 7m) }, "INV-QA");
        Assert.True(faltante, faltante.Error);
        var ajuste = Assert.Single(faltante.Valor!.Ajustes);
        Assert.Equal("INV-QA", faltante.Valor.Documento);
        Assert.Equal(10m, ajuste.Anterior);
        Assert.Equal(7m, ajuste.Conteo);
        Assert.Equal(-3m, ajuste.Diferencia);
        Assert.Equal(7m, esc.Productos.Obtener(producto.Id)!.Stock);
        Assert.Equal(movimientos + 1, esc.UoW.MovimientosStock.Listar().Count);
        Assert.Equal(7m, esc.Inventario.StockPorDeposito(producto.Id)
            .Single(s => s.DepositoId == depositoId).Cantidad);

        var sobrante = esc.Inventario.TomarInventario(depositoId,
            new[] { new ConteoProducto(producto.Id, 9m) }, "INV-QA-2");
        Assert.True(sobrante, sobrante.Error);
        Assert.Equal(2m, Assert.Single(sobrante.Valor!.Ajustes).Diferencia);
        Assert.Equal(9m, esc.Productos.Obtener(producto.Id)!.Stock);
    }

    [Fact]
    public void Repetir_el_mismo_conteo_no_genera_movimientos_nuevos()
    {
        using var esc = new Escenario();
        int depositoId = esc.UoW.Depositos.Listar().First(d => d.Codigo == "PRINCIPAL").Id;
        var producto = esc.CrearProducto(stock: 0m, precio: 100m);
        Assert.True(esc.Inventario.IngresarLote(producto.Id, depositoId, "L-QA-2", 5m, 50m, null));

        Assert.True(esc.Inventario.TomarInventario(depositoId,
            new[] { new ConteoProducto(producto.Id, 5m) }, "INV-QA-3"));
        int movimientos = esc.UoW.MovimientosStock.Listar().Count;

        var repetido = esc.Inventario.TomarInventario(depositoId,
            new[] { new ConteoProducto(producto.Id, 5m) }, "INV-QA-3");
        Assert.True(repetido, repetido.Error);
        Assert.Equal(0m, Assert.Single(repetido.Valor!.Ajustes).Diferencia);
        Assert.Equal(movimientos, esc.UoW.MovimientosStock.Listar().Count);
    }

    [Fact]
    public void La_toma_valida_los_datos_y_respeta_permisos()
    {
        using var esc = new Escenario();
        int depositoId = esc.UoW.Depositos.Listar().First(d => d.Codigo == "PRINCIPAL").Id;
        var producto = esc.CrearProducto(stock: 0m, precio: 100m);
        Assert.True(esc.Inventario.IngresarLote(producto.Id, depositoId, "L-QA-3", 5m, 50m, null));

        Assert.False(esc.Inventario.TomarInventario(depositoId,
            Array.Empty<ConteoProducto>(), "INV-QA"));
        Assert.False(esc.Inventario.TomarInventario(depositoId,
            new[] { new ConteoProducto(producto.Id, -1m) }, "INV-QA"));
        Assert.False(esc.Inventario.TomarInventario(depositoId,
            new[] { new ConteoProducto(producto.Id, 1m), new ConteoProducto(producto.Id, 2m) }, "INV-QA"));

        esc.Iniciar(Rol.Consulta);
        Assert.False(esc.Inventario.TomarInventario(depositoId,
            new[] { new ConteoProducto(producto.Id, 4m) }, "INV-QA"));
        Assert.Equal(5m, esc.Productos.Obtener(producto.Id)!.Stock);
    }
}

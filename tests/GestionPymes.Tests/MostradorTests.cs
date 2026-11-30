using GestionPymes.Application.Servicios;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using Xunit;

namespace GestionPymes.Tests;

public sealed class MostradorTests
{
    [Fact]
    public void La_venta_de_mostrador_es_contado_descuenta_stock_y_no_deja_deuda()
    {
        using var esc = new Escenario();
        var producto = esc.CrearProducto(stock: 10m, precio: 100m);
        int movimientosIniciales = esc.UoW.MovimientosStock.Listar().Count;

        Assert.Equal(producto.Id, esc.Mostrador.BuscarPorCodigo(producto.Codigo.ToLowerInvariant())!.Id);
        Assert.Null(esc.Mostrador.BuscarPorCodigo("CODIGO-QUE-NO-EXISTE"));

        var resultado = esc.Mostrador.Vender(new[] { new MostradorService.ItemVenta(producto.Id, 2m) });
        Assert.True(resultado, resultado.Error);
        var factura = resultado.Valor!;

        Assert.Equal(LetraComprobante.C, factura.Letra);
        Assert.Equal("Contado", factura.CondicionPago);
        Assert.Equal(EstadoComprobante.Pagada, factura.Estado);
        Assert.Equal(242m, factura.Total); // 2 x 100 + 21%
        Assert.Equal(100m, factura.Items[0].PrecioUnitario); // precio del maestro, no de la UI
        Assert.Equal(8m, esc.Productos.Obtener(producto.Id)!.Stock);
        Assert.Equal(movimientosIniciales + 1, esc.UoW.MovimientosStock.Listar().Count);
        Assert.Equal(0m, esc.Cuentas.Saldo(TipoCuenta.Cliente, factura.ClienteId));
        Assert.Equal("Consumidor Final", esc.Clientes.Obtener(factura.ClienteId)!.RazonSocial);
    }

    [Fact]
    public void El_cliente_de_consumidor_final_se_da_de_alta_una_sola_vez()
    {
        using var esc = new Escenario();
        var producto = esc.CrearProducto(stock: 20m, precio: 50m);

        Assert.True(esc.Mostrador.Vender(new[] { new MostradorService.ItemVenta(producto.Id, 1m) }));
        Assert.True(esc.Mostrador.Vender(new[] { new MostradorService.ItemVenta(producto.Id, 1m) }));

        Assert.Single(esc.UoW.Clientes.Listar().Where(c =>
            c.Documento == MostradorService.DocumentoConsumidorFinal));
        Assert.Equal(2, esc.UoW.Facturas.Listar().Count);
        Assert.Equal(new[] { "2026-0001", "2026-0002" },
            esc.UoW.Facturas.Listar().Select(f => f.Numero).OrderBy(n => n));
    }

    [Fact]
    public void La_venta_se_rechaza_sin_producto_con_stock_suficiente()
    {
        using var esc = new Escenario();
        var producto = esc.CrearProducto(stock: 1m, precio: 100m);
        int movimientosIniciales = esc.UoW.MovimientosStock.Listar().Count;

        var sinStock = esc.Mostrador.Vender(new[] { new MostradorService.ItemVenta(producto.Id, 2m) });
        Assert.False(sinStock);
        Assert.Contains("Stock insuficiente", sinStock.Error, StringComparison.OrdinalIgnoreCase);

        producto.Activo = false;
        Assert.True(esc.Productos.Guardar(producto));
        var inactivo = esc.Mostrador.Vender(new[] { new MostradorService.ItemVenta(producto.Id, 1m) });
        Assert.False(inactivo);

        Assert.Empty(esc.UoW.Facturas.Listar());
        Assert.Equal(movimientosIniciales, esc.UoW.MovimientosStock.Listar().Count);
    }

    [Fact]
    public void El_mostrador_respeta_los_permisos_de_facturacion_y_productos()
    {
        using var esc = new Escenario();
        var producto = esc.CrearProducto(stock: 10m, precio: 100m);

        esc.Iniciar(Rol.Consulta);
        Assert.NotNull(esc.Mostrador.BuscarPorCodigo(producto.Codigo)); // Consulta sí puede leer
        var sinPermiso = esc.Mostrador.Vender(new[] { new MostradorService.ItemVenta(producto.Id, 1m) });
        Assert.False(sinPermiso);
        Assert.Empty(esc.UoW.Facturas.Listar());

        esc.Iniciar(Rol.Vendedor);
        Assert.NotNull(esc.Mostrador.BuscarPorCodigo(producto.Codigo));
        var permitido = esc.Mostrador.Vender(new[] { new MostradorService.ItemVenta(producto.Id, 1m) },
            "Tarjeta");
        Assert.True(permitido, permitido.Error);
        Assert.Equal("Tarjeta", permitido.Valor!.FormaPago);
        Assert.Equal(EstadoComprobante.Pagada, permitido.Valor.Estado);
    }

    [Fact]
    public void El_ticket_se_genera_con_los_datos_del_comprobante_y_cabe_en_80_mm()
    {
        using var esc = new Escenario();
        var producto = esc.CrearProducto(stock: 10m, precio: 100m);
        var cliente = esc.CrearCliente();
        var factura = esc.CrearFactura(cliente, producto, cantidad: 2m);

        var lineas = ReglasTicket.LineasPara(factura, "Mi Empresa");
        Assert.Contains(lineas, l => l.Contains("MI EMPRESA", StringComparison.Ordinal));
        Assert.Contains(lineas, l => l.Contains(factura.Numero, StringComparison.Ordinal));
        Assert.Contains(lineas, l => l.Contains("TOTAL", StringComparison.Ordinal)
            && l.Contains("242,00", StringComparison.Ordinal));
        Assert.All(lineas, l => Assert.True(l.Length <= ReglasTicket.Ancho));
    }
}

using GestionPymes.Domain;
using GestionPymes.Domain.Entities;

namespace GestionPymes.Tests;

public class DocumentosComercialesTests
{
    private static DocumentoComercial Presupuesto(int clienteId, string nombre, params Producto[] productos)
    {
        var documento = new DocumentoComercial
        {
            Tipo = TipoDocumento.Presupuesto, Fecha = new DateTime(2026, 11, 23),
            ClienteId = clienteId, ClienteNombre = nombre, CondicionPago = "30 dias"
        };
        foreach (var producto in productos)
            documento.Items.Add(new DocumentoItem
            {
                ProductoId = producto.Id, Codigo = producto.Codigo, Descripcion = producto.Nombre,
                Cantidad = 2m, PrecioUnitario = producto.PrecioVenta, AlicuotaIva = producto.AlicuotaIva
            });
        return documento;
    }

    [Fact]
    public void El_ciclo_presupuesto_pedido_factura_descuenta_stock_una_sola_vez()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var producto = esc.CrearProducto(stock: 10m, precio: 100m);
        int movimientosIniciales = esc.UoW.MovimientosStock.Listar().Count;

        var presupuesto = Presupuesto(cliente.Id, cliente.RazonSocial, producto);
        var alta = esc.Documentos.Crear(presupuesto, cliente.RazonSocial);
        Assert.True(alta.Exito, alta.Error);
        Assert.Equal("PRES-2026-0001", presupuesto.Numero);
        Assert.Equal(EstadoDocumento.Vigente, presupuesto.Estado);
        Assert.Equal(10m, esc.Productos.Obtener(producto.Id)!.Stock);
        Assert.Equal(movimientosIniciales, esc.UoW.MovimientosStock.Listar().Count);
        Assert.Empty(esc.UoW.MovimientosCuenta.Listar());
        Assert.Empty(esc.UoW.Facturas.Listar());

        var pedido = esc.Documentos.Aceptar(presupuesto.Id);
        Assert.True(pedido.Exito, pedido.Error);
        Assert.Equal(TipoDocumento.Pedido, pedido.Valor!.Tipo);
        Assert.Equal(EstadoDocumento.Pendiente, pedido.Valor.Estado);
        Assert.Equal("PED-2026-0001", pedido.Valor.Numero);
        Assert.Equal(EstadoDocumento.Aceptado, esc.UoW.Documentos.Obtener(presupuesto.Id)!.Estado);
        Assert.Equal(presupuesto.Id, pedido.Valor.OrigenId);
        Assert.Equal(presupuesto.Total, pedido.Valor.Total);
        Assert.Single(pedido.Valor.Items);
        Assert.Equal(10m, esc.Productos.Obtener(producto.Id)!.Stock);
        Assert.Equal(movimientosIniciales, esc.UoW.MovimientosStock.Listar().Count);

        var factura = esc.Documentos.Facturar(pedido.Valor.Id);
        Assert.True(factura.Exito, factura.Error);
        Assert.Equal("2026-0001", factura.Valor!.Numero);
        Assert.Equal(EstadoDocumento.Facturado, esc.UoW.Documentos.Obtener(pedido.Valor.Id)!.Estado);
        Assert.Equal(factura.Valor.Id, esc.UoW.Documentos.Obtener(pedido.Valor.Id)!.FacturaId);
        Assert.Equal(8m, esc.Productos.Obtener(producto.Id)!.Stock);
        Assert.Equal(movimientosIniciales + 1, esc.UoW.MovimientosStock.Listar().Count);
        Assert.Single(esc.UoW.MovimientosCuenta.Listar());
        Assert.Single(esc.UoW.Facturas.Listar());

        var duplicado = esc.Documentos.Facturar(pedido.Valor.Id);
        Assert.False(duplicado);
        Assert.Contains("ya fue facturado", duplicado.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Single(esc.UoW.Facturas.Listar());
        Assert.Equal(8m, esc.Productos.Obtener(producto.Id)!.Stock);
    }

    [Fact]
    public void El_remito_se_genera_desde_la_factura_y_no_mueve_stock()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var producto = esc.CrearProducto(stock: 10m, precio: 100m);
        int movimientosIniciales = esc.UoW.MovimientosStock.Listar().Count;
        var presupuesto = Presupuesto(cliente.Id, cliente.RazonSocial, producto);
        Assert.True(esc.Documentos.Crear(presupuesto, cliente.RazonSocial));
        var pedido = esc.Documentos.Aceptar(presupuesto.Id).Valor!;
        var factura = esc.Documentos.Facturar(pedido.Id).Valor!;

        var remito = esc.Documentos.GenerarRemito(factura.Id);
        Assert.True(remito.Exito, remito.Error);
        Assert.Equal(TipoDocumento.Remito, remito.Valor!.Tipo);
        Assert.Equal("REM-2026-0001", remito.Valor.Numero);
        Assert.Equal(factura.Id, remito.Valor.FacturaId);
        Assert.Equal(esc.UoW.Documentos.Obtener(pedido.Id)!.FacturaId, remito.Valor.FacturaId);
        Assert.Equal(pedido.Total, remito.Valor.Total);
        Assert.Equal(factura.Items.Count, remito.Valor.Items.Count);
        Assert.Equal(8m, esc.Productos.Obtener(producto.Id)!.Stock);
        Assert.Equal(movimientosIniciales + 1, esc.UoW.MovimientosStock.Listar().Count);

        var repetido = esc.Documentos.GenerarRemito(factura.Id);
        Assert.True(repetido);
        Assert.Equal(remito.Valor.Id, repetido.Valor!.Id);
        Assert.Single(esc.Documentos.Listar(TipoDocumento.Remito));
    }

    [Fact]
    public void No_se_genera_remito_de_una_factura_anulada()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var producto = esc.CrearProducto(stock: 5m, precio: 10m);
        var factura = new Factura
        {
            ClienteId = cliente.Id, ClienteNombre = cliente.RazonSocial, Fecha = esc.Reloj.Hoy
        };
        factura.Items.Add(new FacturaItem
        {
            ProductoId = producto.Id, Cantidad = 1m, PrecioUnitario = 10m
        });
        Assert.True(esc.Facturas.Crear(factura, cliente.RazonSocial));
        Assert.True(esc.Facturas.Anular(factura.Id));

        var remito = esc.Documentos.GenerarRemito(factura.Id);
        Assert.False(remito);
        Assert.Contains("anulada", remito.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(esc.Documentos.Listar(TipoDocumento.Remito));
    }

    [Fact]
    public void Los_documentos_respetan_permisos_estados_y_numeracion_independiente()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var producto = esc.CrearProducto(stock: 20m, precio: 50m);

        var primero = Presupuesto(cliente.Id, cliente.RazonSocial, producto);
        Assert.True(esc.Documentos.Crear(primero, cliente.RazonSocial));
        var segundo = Presupuesto(cliente.Id, cliente.RazonSocial, producto);
        Assert.True(esc.Documentos.Crear(segundo, cliente.RazonSocial));
        Assert.Equal("PRES-2026-0002", segundo.Numero);

        Assert.True(esc.Documentos.Rechazar(segundo.Id));
        var sobreRechazado = esc.Documentos.Aceptar(segundo.Id);
        Assert.False(sobreRechazado);
        Assert.Contains("ya fue aceptado, rechazado", sobreRechazado.Error, StringComparison.OrdinalIgnoreCase);

        esc.Iniciar(Rol.Consulta);
        Assert.Equal(2, esc.Documentos.Listar().Count); // Consulta sí puede leer
        var sinPermiso = esc.Documentos.Crear(Presupuesto(cliente.Id, cliente.RazonSocial, producto),
            cliente.RazonSocial);
        Assert.False(sinPermiso);
        Assert.Contains("no puede crear", sinPermiso.Error, StringComparison.OrdinalIgnoreCase);

        esc.Iniciar(Rol.Administrador);
        Assert.True(esc.Documentos.Anular(segundo.Id));
        Assert.Equal(EstadoDocumento.Anulado, esc.UoW.Documentos.Obtener(segundo.Id)!.Estado);

        var pedido = esc.Documentos.Aceptar(primero.Id);
        Assert.True(pedido.Exito, pedido.Error);
        Assert.True(esc.Documentos.Facturar(pedido.Valor!.Id));

        var pedidoDirecto = new DocumentoComercial
        {
            Tipo = TipoDocumento.Pedido, Fecha = esc.Reloj.Hoy, ClienteId = cliente.Id,
            ClienteNombre = cliente.RazonSocial
        };
        pedidoDirecto.Items.Add(new DocumentoItem
        {
            ProductoId = producto.Id, Cantidad = 1m, PrecioUnitario = 25m
        });
        Assert.True(esc.Documentos.Crear(pedidoDirecto, cliente.RazonSocial));
        Assert.Equal("PED-2026-0002", pedidoDirecto.Numero);
        Assert.True(esc.Documentos.Facturar(pedidoDirecto.Id));
        Assert.Equal("2026-0002", esc.UoW.Facturas.Listar().OrderBy(f => f.Id).Last().Numero);

        var remito = esc.Documentos.GenerarRemito(
            esc.UoW.Facturas.Listar().OrderBy(f => f.Id).Last().Id);
        Assert.True(remito.Exito, remito.Error);
        Assert.Equal("REM-2026-0001", remito.Valor!.Numero);
    }
}

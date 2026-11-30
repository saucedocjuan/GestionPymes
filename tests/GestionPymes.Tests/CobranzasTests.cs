using GestionPymes.Application.Servicios;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using Xunit;

namespace GestionPymes.Tests;

public sealed class CobranzasTests
{
    [Fact]
    public void El_limite_de_credito_bloquea_nuevas_facturas_hasta_cobrar()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        cliente.LimiteCredito = 150m; // 0 = sin límite; > 0 = tope configurable
        Assert.True(esc.Clientes.Guardar(cliente));
        var producto = esc.CrearProducto(stock: 10m, precio: 100m);

        var primera = FacturaDe(esc, cliente, producto); // 121 con IVA
        Assert.True(esc.Facturas.Crear(primera, cliente.RazonSocial));
        Assert.Equal(121m, primera.Total);

        var segunda = FacturaDe(esc, cliente, producto);
        var rechazo = esc.Facturas.Crear(segunda, cliente.RazonSocial);
        Assert.False(rechazo);
        Assert.Contains("Límite de crédito", rechazo.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Single(esc.UoW.Facturas.Listar());

        Assert.True(esc.Facturas.MarcarPagada(primera.Id, "Efectivo"));
        Assert.Equal(0m, esc.Cuentas.Saldo(TipoCuenta.Cliente, cliente.Id));

        var tercera = FacturaDe(esc, cliente, producto);
        Assert.True(esc.Facturas.Crear(tercera, cliente.RazonSocial));
        Assert.Equal(2, esc.UoW.Facturas.Listar().Count);
    }

    [Fact]
    public void Un_cliente_sin_limite_no_se_bloquea_y_el_mostrador_tampoco()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var producto = esc.CrearProducto(stock: 10m, precio: 100m);

        Assert.True(esc.Facturas.Crear(FacturaDe(esc, cliente, producto), cliente.RazonSocial));
        Assert.True(esc.Facturas.Crear(FacturaDe(esc, cliente, producto), cliente.RazonSocial));

        var ticket = esc.Mostrador.Vender(new[] { new MostradorService.ItemVenta(producto.Id, 1m) });
        Assert.True(ticket, ticket.Error); // consumidor final sin límite
        Assert.Equal(3, esc.UoW.Facturas.Listar().Count);
    }

    [Fact]
    public void La_antiguedad_separa_la_deuda_en_buckets_y_respeta_permisos()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var producto = esc.CrearProducto(stock: 10m, precio: 10m);

        foreach (int dias in new[] { 0, 10, 40, 100 })
        {
            var factura = FacturaDe(esc, cliente, producto);
            factura.Fecha = esc.Reloj.Hoy.AddDays(-dias);
            factura.Vencimiento = factura.Fecha; // contado: vence el mismo día
            Assert.True(esc.Facturas.Crear(factura, cliente.RazonSocial));
        }

        var antiguedad = Assert.Single(esc.Cuentas.Antiguedad(TipoCuenta.Cliente));
        Assert.Equal(cliente.Id, antiguedad.EntidadId);
        Assert.Equal(12.10m, antiguedad.Corriente);
        Assert.Equal(12.10m, antiguedad.Hasta30);
        Assert.Equal(12.10m, antiguedad.Hasta60);
        Assert.Equal(0m, antiguedad.Hasta90);
        Assert.Equal(12.10m, antiguedad.Mas90);
        Assert.Equal(48.40m, antiguedad.Total);

        esc.Iniciar(Rol.Consulta);
        Assert.Single(esc.Cuentas.Antiguedad(TipoCuenta.Cliente)); // Consulta sí puede leer
    }

    private static Factura FacturaDe(Escenario esc, Cliente cliente, Producto producto)
    {
        var factura = new Factura
        {
            ClienteId = cliente.Id, ClienteNombre = cliente.RazonSocial,
            Fecha = esc.Reloj.Hoy, CondicionPago = "Contado"
        };
        factura.Items.Add(new FacturaItem
        {
            ProductoId = producto.Id, Codigo = producto.Codigo, Descripcion = producto.Nombre,
            Cantidad = 1m, PrecioUnitario = producto.PrecioVenta, AlicuotaIva = producto.AlicuotaIva
        });
        return factura;
    }
}

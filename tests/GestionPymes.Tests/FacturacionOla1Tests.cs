using System.Text;
using System.Text.Json;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;

namespace GestionPymes.Tests;

public class FacturacionOla1Tests
{
    [Theory]
    [InlineData("Responsable Inscripto", LetraComprobante.A)]
    [InlineData("Monotributo", LetraComprobante.B)]
    [InlineData("Responsable No Inscripto", LetraComprobante.B)]
    [InlineData("Consumidor Final", LetraComprobante.C)]
    public void La_letra_se_determina_por_la_condicion_fiscal_del_cliente(
        string condicionIva, LetraComprobante esperada)
    {
        using var esc = new Escenario();
        var cliente = new Cliente
        {
            RazonSocial = "Cliente " + condicionIva,
            Documento = "20-" + Guid.NewGuid().ToString("N")[..8] + "-1",
            CondicionIva = condicionIva
        };
        Assert.True(esc.Clientes.Guardar(cliente));

        var factura = esc.CrearFactura(cliente, esc.CrearProducto());

        Assert.Equal(esperada, factura.Letra);
        // La numeración histórica no se reescribe al incorporar la letra.
        Assert.Equal("2026-0001", factura.Numero);
    }

    [Fact]
    public void La_condicion_de_pago_calcula_vencimiento_y_respeta_una_fecha_explicita()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var producto = esc.CrearProducto();

        var factura = new Factura
        {
            ClienteId = cliente.Id, ClienteNombre = cliente.RazonSocial, Fecha = esc.Reloj.Hoy,
            CondicionPago = "30 dias"
        };
        factura.Items.Add(new FacturaItem
        {
            ProductoId = producto.Id, Codigo = producto.Codigo, Descripcion = producto.Nombre,
            Cantidad = 1m, PrecioUnitario = 100m, AlicuotaIva = 21m
        });
        Assert.True(esc.Facturas.Crear(factura, cliente.RazonSocial));
        Assert.Equal(esc.Reloj.Hoy.AddDays(30), factura.Vencimiento);

        var vencimientoAcordado = esc.Reloj.Hoy.AddDays(45);
        var otra = new Factura
        {
            ClienteId = cliente.Id, ClienteNombre = cliente.RazonSocial, Fecha = esc.Reloj.Hoy,
            CondicionPago = "Contado", Vencimiento = vencimientoAcordado
        };
        otra.Items.Add(new FacturaItem
        {
            ProductoId = producto.Id, Codigo = producto.Codigo, Descripcion = producto.Nombre,
            Cantidad = 1m, PrecioUnitario = 50m, AlicuotaIva = 21m
        });
        Assert.True(esc.Facturas.Crear(otra, cliente.RazonSocial));
        Assert.Equal(vencimientoAcordado, otra.Vencimiento);

        var invalida = new Factura
        {
            ClienteId = cliente.Id, ClienteNombre = cliente.RazonSocial, Fecha = esc.Reloj.Hoy,
            CondicionPago = "45 dias"
        };
        invalida.Items.Add(new FacturaItem { Cantidad = 1m, PrecioUnitario = 10m });
        var resultado = esc.Facturas.Crear(invalida, cliente.RazonSocial);
        Assert.False(resultado);
        Assert.Contains("condición de pago", resultado.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void El_qr_electronico_incluye_el_codigo_de_comprobante_segun_la_letra()
    {
        Assert.Equal(1, ReglasFacturacion.CodigoAfip(LetraComprobante.A, TipoComprobanteFE.Factura));
        Assert.Equal(6, ReglasFacturacion.CodigoAfip(LetraComprobante.B, TipoComprobanteFE.Factura));
        Assert.Equal(11, ReglasFacturacion.CodigoAfip(LetraComprobante.C, TipoComprobanteFE.Factura));
        Assert.Equal(13, ReglasFacturacion.CodigoAfip(LetraComprobante.C, TipoComprobanteFE.NotaCredito));

        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var factura = esc.CrearFactura(cliente, esc.CrearProducto());
        Assert.Equal(LetraComprobante.C, factura.Letra);

        Assert.True(esc.Electronica.EmitirFactura(factura.Id));
        var comprobante = Assert.Single(esc.Electronica.Listar());
        Assert.Equal(LetraComprobante.C, comprobante.Letra);
        Assert.False(string.IsNullOrWhiteSpace(comprobante.QR));

        string base64 = comprobante.QR!.Split("?p=")[1];
        using var json = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(base64)));
        Assert.Equal(11, json.RootElement.GetProperty("tipo").GetInt32());
    }
}

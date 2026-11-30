using GestionPymes.Application.Servicios;
using GestionPymes.Domain;
using Xunit;

namespace GestionPymes.Tests;

public sealed class RecibosTests
{
    [Fact]
    public void Las_lineas_del_recibo_respetan_el_papel_de_80_mm()
    {
        var lineas = ReglasRecibo.LineasPara("Empresa con un nombre bastante largo de prueba",
            "Recibo de cobro", "RC-2026-0001", new DateTime(2026, 11, 30),
            "Cliente con razon social extensa", "Cobro de factura 2026-0001",
            1234.56m, "Transferencia", 0m);

        Assert.Equal(12, lineas.Count);
        Assert.All(lineas, linea => Assert.True(linea.Length <= ReglasRecibo.Ancho, linea));
        Assert.Contains(lineas, l => l.Contains("IMPORTE", StringComparison.Ordinal));
        Assert.Contains(lineas, l => l.Contains("30/11/2026", StringComparison.Ordinal));
    }

    [Fact]
    public void El_recibo_se_arma_desde_un_cobro_ya_registrado_y_respeta_permisos()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        Assert.True(esc.Cuentas.Registrar(TipoCuenta.Cliente, cliente.Id, 50m,
            "Cobro de prueba", "Efectivo", esCredito: true));

        var movimiento = Assert.Single(esc.UoW.MovimientosCuenta.Listar());
        var recibo = esc.Cuentas.Recibo(movimiento.Id);
        Assert.True(recibo, recibo.Error);
        Assert.Equal("Recibo de cobro", recibo.Valor!.Tipo);
        Assert.Equal(50m, recibo.Valor.Importe);
        Assert.Equal(cliente.RazonSocial, recibo.Valor.EntidadNombre);
        Assert.Equal("Efectivo", recibo.Valor.FormaPago);
        Assert.All(recibo.Valor.Lineas, l => Assert.True(l.Length <= ReglasRecibo.Ancho, l));

        esc.Iniciar(Rol.Almacenero); // sin permiso de Cuentas
        Assert.False(esc.Cuentas.Recibo(movimiento.Id));
    }

    [Fact]
    public void No_se_puede_imprimir_recibo_de_una_deuda_o_de_un_movimiento_inexistente()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var producto = esc.CrearProducto();
        esc.CrearFactura(cliente, producto);
        var deuda = Assert.Single(esc.UoW.MovimientosCuenta.Listar());

        Assert.False(esc.Cuentas.Recibo(deuda.Id));
        Assert.False(esc.Cuentas.Recibo(999999));
    }
}

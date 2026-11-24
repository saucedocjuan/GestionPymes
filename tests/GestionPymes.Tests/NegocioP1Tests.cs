using GestionPymes.Application.Servicios;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;

namespace GestionPymes.Tests;

/// <summary>Regresiones de negocio del plan de remediación (ARQ-05/07, AUD-06).</summary>
public class NegocioP1Tests
{
    [Fact]
    public void El_arqueo_ajusta_el_saldo_y_se_contabiliza_como_egreso_o_ingreso()
    {
        using var esc = new Escenario();
        var caja = esc.UoW.Cajas.Listar().First();
        Assert.True(esc.Tesoreria.Ingresar(caja.Id, 100m, MedioPago.Efectivo, "Venta").Exito);

        var faltante = esc.Tesoreria.RegistrarArqueo(caja.Id, 95m, "Faltan cinco");
        Assert.True(faltante.Exito, faltante.Error);
        Assert.Equal(95m, esc.UoW.Cajas.Obtener(caja.Id)!.Saldo);

        var movimiento = Assert.Single(esc.UoW.MovimientosCaja.Listar()
            .Where(m => m.Tipo == TipoMovimientoCaja.Arqueo));
        Assert.Equal(-5m, movimiento.Monto);

        var asientos = esc.Contabilidad.GenerarAsientos(esc.Reloj.Hoy, esc.Reloj.Hoy);
        Assert.True(asientos.Exito, asientos.Error);
        Assert.Contains(esc.UoW.Asientos.Listar(),
            a => a.Origen == "Caja" && a.OrigenId == movimiento.Id && a.Balanceado);

        var sobrante = esc.Tesoreria.RegistrarArqueo(caja.Id, 100m, "Sobra cinco");
        Assert.True(sobrante.Exito, sobrante.Error);
        Assert.Equal(100m, esc.UoW.Cajas.Obtener(caja.Id)!.Saldo);
        Assert.Contains(esc.UoW.MovimientosCaja.Listar(),
            m => m.Tipo == TipoMovimientoCaja.Arqueo && m.Monto == 5m);
    }

    [Fact]
    public void Las_notas_derivan_el_iva_y_solo_se_declara_cuit_cuando_es_valido()
    {
        Assert.Equal("20111111111", FacturacionElectronicaService.CuitValido("20-11111111-1"));
        Assert.Null(FacturacionElectronicaService.CuitValido("12345678"));
        Assert.Null(FacturacionElectronicaService.CuitValido("20-11111111-2"));

        using var esc = new Escenario();
        var factura = esc.CrearFactura(esc.CrearCliente(), esc.CrearProducto());
        Assert.True(esc.Electronica.EmitirFactura(factura.Id).Exito);
        var emitida = esc.Electronica.Listar().First(c => c.Tipo == TipoComprobanteFE.Factura);
        Assert.Equal("20111111111", emitida.CuitCliente);

        var nota = esc.Electronica.EmitirNota(factura.Id, TipoComprobanteFE.NotaCredito, 10m, "Devolución");
        Assert.True(nota.Exito, nota.Error);
        var credito = esc.Electronica.Listar().First(c => c.Tipo == TipoComprobanteFE.NotaCredito);
        Assert.Equal(1.74m, credito.TotalIva);
        Assert.Equal(emitida.Id, credito.ComprobanteOrigenId);
    }

    [Fact]
    public async Task La_cancelacion_de_la_sync_devuelve_un_mensaje_explicito()
    {
        using var esc = new Escenario();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var resultado = await esc.Sincronizacion.SubirAsync(
            "http://127.0.0.1:1", "clave", "SUC", cts.Token);

        Assert.False(resultado.Exito);
        Assert.Contains("cancelada", resultado.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void La_morosidad_respeta_la_fecha_de_corte_y_no_oculta_deuda_por_saldos_futuros()
    {
        using var esc = new Escenario();
        esc.Reloj.Ahora = new DateTime(2026, 11, 1, 10, 0, 0);
        var cliente = esc.CrearCliente();
        var factura = esc.CrearFactura(cliente, esc.CrearProducto());
        factura.Vencimiento = new DateTime(2026, 11, 2);
        esc.UoW.Facturas.Actualizar(factura);
        esc.UoW.GuardarCambios();

        DateTime corte = new(2026, 11, 4);
        var antes = esc.Reportes.Kpis(new DateTime(2026, 11, 1), corte);
        Assert.Contains(antes, k => k.Nombre == "Morosidad" && k.Valor == factura.Total);

        // La factura vence antes del corte, pero el cobro es posterior: no debe
        // descontarse al mirar el período anterior (AUD-06).
        esc.Reloj.Ahora = new DateTime(2026, 11, 5, 10, 0, 0);
        var cobro = esc.Cuentas.RegistrarCobro(cliente.Id, factura.Total, MedioPago.Transferencia,
            "Cobro tardío", new[] { (factura.Id, factura.Total) });
        Assert.True(cobro.Exito, cobro.Error);

        Assert.Contains(esc.Reportes.Kpis(new DateTime(2026, 11, 1), corte),
            k => k.Nombre == "Morosidad" && k.Valor == factura.Total);
        Assert.Contains(esc.Reportes.Kpis(new DateTime(2026, 11, 1), new DateTime(2026, 11, 5)),
            k => k.Nombre == "Morosidad" && k.Valor == 0m);
    }
}

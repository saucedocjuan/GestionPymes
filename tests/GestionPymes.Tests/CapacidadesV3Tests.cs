using System.Text;
using System.Text.Json;
using GestionPymes.Application.Abstractions;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;

namespace GestionPymes.Tests;

public class CapacidadesV3Tests
{
    private const string PrefijoQr = "https://www.afip.gob.ar/fe/qr/?p=";

    [Fact]
    public void Electronica_emite_cae_simulado_qr_con_cuit_emisor_y_rechaza_duplicados()
    {
        using var esc = new Escenario();
        var empresa = esc.UoW.Empresa.Listar().FirstOrDefault() ?? new EmpresaConfig();
        empresa.Nombre = "QA";
        empresa.Cuit = "20-11111111-1";
        empresa.CuitFacturador = "20111111111";
        empresa.PuntoVenta = 7;
        if (empresa.Id == 0) esc.UoW.Empresa.Agregar(empresa);
        else esc.UoW.Empresa.Actualizar(empresa);
        esc.UoW.GuardarCambios();

        var cliente = esc.CrearCliente();
        var factura = esc.CrearFactura(cliente, esc.CrearProducto());

        var resultado = esc.Electronica.EmitirFactura(factura.Id);
        Assert.True(resultado.Exito, resultado.Error);

        var comprobante = Assert.Single(esc.Electronica.Listar());
        Assert.Equal(TipoComprobanteFE.Factura, comprobante.Tipo);
        Assert.Equal(7, comprobante.PuntoVenta);
        Assert.Equal(1L, comprobante.Numero);
        Assert.StartsWith("SIM", comprobante.CAE);
        Assert.Contains("\"esCaeReal\":false", comprobante.ResponseJson);
        Assert.StartsWith(PrefijoQr, comprobante.QR);

        string base64 = comprobante.QR![PrefijoQr.Length..];
        using var qr = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(base64)));
        Assert.Equal("20111111111", qr.RootElement.GetProperty("cuit").GetString());
        Assert.Equal("20-11111111-1", qr.RootElement.GetProperty("cuitDoc").GetString());
        Assert.Equal(7, qr.RootElement.GetProperty("puntoVta").GetInt32());
        Assert.Equal(1, qr.RootElement.GetProperty("ver").GetInt32());

        Assert.False(esc.Electronica.EmitirFactura(factura.Id).Exito);

        var nota = esc.Electronica.EmitirNota(factura.Id, TipoComprobanteFE.NotaCredito, 10m, "Devolución");
        Assert.True(nota.Exito, nota.Error);
        var credito = Assert.Single(esc.Electronica.Listar().Where(c => c.Tipo == TipoComprobanteFE.NotaCredito));
        Assert.Equal(comprobante.Id, credito.ComprobanteOrigenId);
    }

    [Fact]
    public void Electronica_no_marca_la_factura_cuando_el_proveedor_rechaza()
    {
        using var esc = new Escenario();
        var factura = esc.CrearFactura(esc.CrearCliente(), esc.CrearProducto());
        var electronica = new FacturacionElectronicaService(esc.UoW, esc.Sesion, esc.Reloj,
            new FacturadorRechazado());

        var resultado = electronica.EmitirFactura(factura.Id);
        Assert.False(resultado.Exito);
        Assert.Contains("AFIP", resultado.Error, StringComparison.OrdinalIgnoreCase);

        var comprobante = Assert.Single(electronica.Listar());
        Assert.Equal(EstadoElectronico.Rechazado, comprobante.Estado);
        Assert.Equal(EstadoElectronico.NoRequerido, esc.UoW.Facturas.Obtener(factura.Id)!.Electronico);
    }

    [Fact]
    public void Electronica_respeta_permisos_de_aplicacion()
    {
        using var esc = new Escenario();
        var factura = esc.CrearFactura(esc.CrearCliente(), esc.CrearProducto());
        esc.Iniciar(Rol.Consulta);

        var resultado = esc.Electronica.EmitirFactura(factura.Id);
        Assert.False(resultado.Exito);
        Assert.Contains("no puede", resultado.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(esc.Electronica.Listar());
    }

    [Fact]
    public void Contabilidad_genera_asientos_balanceados_idempotentes_y_libro_de_iva()
    {
        using var esc = new Escenario();
        var factura = esc.CrearFactura(esc.CrearCliente(), esc.CrearProducto());
        DateTime desde = esc.Reloj.Hoy.AddDays(-1);
        DateTime hasta = esc.Reloj.Hoy.AddDays(1);

        Assert.True(esc.Contabilidad.GenerarAsientos(desde, hasta).Exito,
            esc.Contabilidad.GenerarAsientos(desde, hasta).Error);

        var asiento = Assert.Single(esc.Contabilidad.Listar());
        Assert.Equal("AS-" + esc.Reloj.Hoy.ToString("yyyyMM") + "-0001", asiento.Numero);
        Assert.Equal("Factura", asiento.Origen);
        Assert.Equal(factura.Id, asiento.OrigenId);
        Assert.Equal(3, asiento.Items.Count);
        Assert.Equal(asiento.Items.Sum(i => i.Debito), asiento.Items.Sum(i => i.Credito));
        Assert.Equal(factura.Total, asiento.Items.Sum(i => i.Debito));

        Assert.True(esc.Contabilidad.GenerarAsientos(desde, hasta).Exito);
        Assert.Single(esc.Contabilidad.Listar());

        var fila = Assert.Single(esc.Contabilidad.LibroIvaVentas(desde, hasta));
        Assert.Equal(factura.Total, fila.Total);
        Assert.Equal(factura.TotalIva, fila.Iva);
    }

    [Fact]
    public void Cuentas_imputan_cobro_cierran_factura_y_calculan_morosidad()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var factura = esc.CrearFactura(cliente, esc.CrearProducto());
        factura.Vencimiento = esc.Reloj.Hoy.AddDays(-5);
        esc.UoW.Facturas.Actualizar(factura);
        esc.UoW.GuardarCambios();

        Assert.Single(esc.Cuentas.Vencimientos(TipoCuenta.Cliente));
        Assert.Single(esc.Cuentas.Morosidad());

        var cobro = esc.Cuentas.RegistrarCobro(cliente.Id, factura.Total, MedioPago.Transferencia,
            "Cobro total", new[] { (factura.Id, factura.Total) });
        Assert.True(cobro.Exito, cobro.Error);

        Assert.Equal(EstadoComprobante.Pagada, esc.UoW.Facturas.Obtener(factura.Id)!.Estado);
        Assert.Single(esc.UoW.AplicacionesCuenta.Listar());
        Assert.Empty(esc.Cuentas.Vencimientos(TipoCuenta.Cliente));
        Assert.Empty(esc.Cuentas.Morosidad());

        var exceso = esc.Cuentas.RegistrarCobro(cliente.Id, factura.Total, MedioPago.Efectivo,
            "Aplicación duplicada", new[] { (factura.Id, factura.Total) });
        Assert.False(exceso.Exito);
    }

    [Fact]
    public void Tesoreria_registra_movimientos_y_diferencia_de_arqueo()
    {
        using var esc = new Escenario();
        var caja = esc.UoW.Cajas.Listar().First();

        Assert.True(esc.Tesoreria.Ingresar(caja.Id, 100m, MedioPago.Efectivo, "Venta").Exito);
        Assert.True(esc.Tesoreria.Egresar(caja.Id, 30m, MedioPago.Efectivo, "Compra").Exito);
        Assert.Equal(70m, esc.UoW.Cajas.Obtener(caja.Id)!.Saldo);
        Assert.False(esc.Tesoreria.Egresar(caja.Id, 1000m, MedioPago.Efectivo, "Sin fondos").Exito);
        Assert.Equal(70m, esc.UoW.Cajas.Obtener(caja.Id)!.Saldo);

        Assert.True(esc.Tesoreria.RegistrarArqueo(caja.Id, 65m, "Faltan cinco").Exito);
        Assert.Equal(-5m, Assert.Single(esc.Tesoreria.Arqueos(caja.Id)).Diferencia);
    }

    [Fact]
    public void Inventario_transfiere_entre_depositos_sin_alterar_stock_global_y_registra_lotes()
    {
        using var esc = new Escenario();
        var producto = esc.CrearProducto(stock: 10m);
        int principal = esc.UoW.Depositos.Listar().First(d => d.Codigo == "PRINCIPAL").Id;
        var secundario = new Deposito { Codigo = "QA2", Nombre = "Depósito QA 2" };
        esc.UoW.Depositos.Agregar(secundario);
        esc.UoW.GuardarCambios();

        var lote = esc.Inventario.IngresarLote(producto.Id, principal, "LOTE-1", 5m, 50m,
            esc.Reloj.Hoy.AddDays(30));
        Assert.True(lote.Exito, lote.Error);
        Assert.Equal(15m, esc.UoW.Productos.Obtener(producto.Id)!.Stock);
        Assert.Single(esc.Inventario.Lotes(producto.Id));

        var traslado = esc.Inventario.Transferir(producto.Id, principal, secundario.Id, 3m, "Traslado QA");
        Assert.True(traslado.Exito, traslado.Error);
        Assert.Equal(15m, esc.UoW.Productos.Obtener(producto.Id)!.Stock);
        Assert.Contains(esc.Inventario.StockPorDeposito(producto.Id),
            s => s.DepositoId == secundario.Id && s.Cantidad == 3m);
        Assert.Contains(esc.Inventario.ListarMovimientos(producto.Id),
            m => m.DepositoId == secundario.Id && m.Motivo == "Transferencia entrada");
    }

    [Fact]
    public void Reportes_avanzados_calculan_kpis_y_guardan_reportes_con_permisos()
    {
        using var esc = new Escenario();
        esc.CrearFactura(esc.CrearCliente(), esc.CrearProducto());

        var kpis = esc.Reportes.Kpis(esc.Reloj.Hoy.AddDays(-1), esc.Reloj.Hoy.AddDays(1));
        Assert.Contains(kpis, k => k.Nombre == "Ventas netas" && k.Valor > 0m);
        Assert.Contains(kpis, k => k.Nombre == "Ticket promedio" && k.Valor > 0m);
        Assert.Single(esc.Reportes.VentasPorProducto(esc.Reloj.Hoy.AddDays(-1), esc.Reloj.Hoy.AddDays(1)));

        Assert.True(esc.Reportes.GuardarReporte("Ventas mensuales", Modulo.Reportes, "{\"mes\":11}").Exito);
        Assert.Single(esc.Reportes.ReportesGuardados());

        esc.Iniciar(Rol.Consulta);
        Assert.False(esc.Reportes.GuardarReporte("Prohibido", Modulo.Reportes, "{}").Exito);
    }

    [Fact]
    public void Backup_programado_verifica_respaldo_actualiza_configuracion_y_respeta_permisos()
    {
        using var esc = new Escenario();
        var respaldador = new RespaldadorFalso();
        var backup = new BackupService(esc.UoW, esc.Sesion, esc.Reloj, respaldador);

        Assert.True(backup.Configurar(true, 12, Path.Combine(Path.GetTempPath(), "gp-v3-backups"), 3).Exito);
        Assert.True(backup.DebeEjecutarAhora(esc.Reloj.Ahora));
        Assert.True(backup.Ejecutar().Exito);

        Assert.Equal(1, respaldador.Creados);
        Assert.Equal(1, respaldador.Verificados);
        Assert.Equal(esc.Reloj.Ahora, backup.Actual!.UltimoBackup);
        Assert.StartsWith("OK", backup.Actual.UltimoResultado);
        Assert.False(backup.DebeEjecutarAhora(esc.Reloj.Ahora));

        esc.Iniciar(Rol.Consulta);
        Assert.False(backup.Ejecutar().Exito);
    }

    private sealed class FacturadorRechazado : IFacturadorElectronico
    {
        public Result Emitir(ComprobanteElectronico comprobante, EmpresaConfig empresa) =>
            Result.Fallo("AFIP rechazó el comprobante de prueba.");
    }

    private sealed class RespaldadorFalso : IRespaldador
    {
        public int Creados { get; private set; }
        public int Verificados { get; private set; }
        public int Restaurados { get; private set; }

        public string Crear(string? archivo = null, int timeoutSegundos = 120)
        {
            Creados++;
            return archivo ?? "respaldo.dump";
        }

        public void Verificar(string archivo) => Verificados++;

        public void Restaurar(string archivo, int timeoutSegundos = 600) => Restaurados++;
    }
}

using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using Xunit;

namespace GestionPymes.Tests;

public sealed class RetencionesTests
{
    private static readonly SolicitudRetencion[] Todas =
    {
        new(ConceptoRetencion.Iva, 3m),
        new(ConceptoRetencion.Ganancias, 6m),
        new(ConceptoRetencion.Iibb, 3.5m)
    };

    [Fact]
    public void Cada_concepto_usa_su_base_y_su_aliquota()
    {
        var iva = ReglasRetenciones.Calcular(Todas[0], 100m, 21m, 121m);
        Assert.Equal("IVA", iva.Nombre);
        Assert.Equal(21m, iva.Base);
        Assert.Equal(0.63m, iva.Monto);

        var ganancias = ReglasRetenciones.Calcular(Todas[1], 100m, 21m, 121m);
        Assert.Equal(121m, ganancias.Base);
        Assert.Equal(7.26m, ganancias.Monto);

        var iibb = ReglasRetenciones.Calcular(Todas[2], 100m, 21m, 121m);
        Assert.Equal(100m, iibb.Base);
        Assert.Equal(3.50m, iibb.Monto);
        Assert.Throws<InvalidOperationException>(() =>
            ReglasRetenciones.Calcular(new(ConceptoRetencion.Iva, 101m), 100m, 21m, 121m));
    }

    [Fact]
    public void Pagar_con_retenciones_cierra_el_saldo_y_deja_asientos_auditables()
    {
        using var esc = new Escenario();
        var compra = CrearCompra(esc, out int proveedorId);

        var pago = esc.Compras.Pagar(compra.Id, Todas);
        Assert.True(pago, pago.Error);
        Assert.Equal(EstadoComprobante.Pagada, esc.Compras.Obtener(compra.Id)!.Estado);
        Assert.Equal(0m, esc.Cuentas.Saldo(TipoCuenta.Proveedor, proveedorId));

        var movimientos = esc.UoW.MovimientosCuenta.Listar()
            .Where(m => m.Tipo == TipoCuenta.Proveedor && m.EntidadId == proveedorId).ToList();
        var neto = Assert.Single(movimientos.Where(m => m.Comprobante == compra.Numero && m.Debito > 0));
        Assert.Equal(109.61m, neto.Debito);
        Assert.Equal("Efectivo", neto.FormaPago);

        var retenidos = movimientos.Where(m => m.Comprobante == compra.Numero + "-RET").ToList();
        Assert.Equal(3, retenidos.Count);
        Assert.Equal(11.39m, retenidos.Sum(m => m.Debito));
        Assert.All(retenidos, m => Assert.Equal("Retención", m.FormaPago));
        Assert.Contains(retenidos, m => m.Concepto.Contains("IVA", StringComparison.Ordinal));
        Assert.Contains(esc.UoW.Auditoria.Listar(),
            a => a.Detalle.Contains("retenciones", StringComparison.OrdinalIgnoreCase)
              && (a.Detalle.Contains("11,39", StringComparison.Ordinal)
                || a.Detalle.Contains("11.39", StringComparison.Ordinal)));

        // Anular una compra pagada requiere Aprobar y revierte también las retenciones.
        esc.Iniciar(Rol.Vendedor);
        Assert.False(esc.Compras.Anular(compra.Id));
        esc.Iniciar(Rol.Administrador);
        Assert.True(esc.Compras.Anular(compra.Id));
        Assert.Equal(0m, esc.Cuentas.Saldo(TipoCuenta.Proveedor, proveedorId));
        Assert.Contains(esc.UoW.MovimientosCuenta.Listar(),
            m => m.Comprobante == compra.Numero + "-RET-ANU" && m.Credito == 3.50m);
    }

    [Fact]
    public void El_pago_rechaza_retenciones_invalidas_y_respeta_permisos()
    {
        using var esc = new Escenario();
        var compra = CrearCompra(esc, out _);

        Assert.False(esc.Compras.Pagar(compra.Id, new[] { new SolicitudRetencion(ConceptoRetencion.Iva, 200m) }));
        Assert.False(esc.Compras.Pagar(compra.Id,
            new[] { new SolicitudRetencion(ConceptoRetencion.Iva, 3m), new SolicitudRetencion(ConceptoRetencion.Iva, 6m) }));
        // 100% del total + otra retención excede el pendiente.
        Assert.False(esc.Compras.Pagar(compra.Id,
            new[] { new SolicitudRetencion(ConceptoRetencion.Ganancias, 100m), new SolicitudRetencion(ConceptoRetencion.Iva, 3m) }));
        Assert.Equal(EstadoComprobante.Pendiente, esc.Compras.Obtener(compra.Id)!.Estado);

        esc.Iniciar(Rol.Consulta);
        Assert.False(esc.Compras.Pagar(compra.Id, Todas));
    }

    [Fact]
    public void Pagar_sin_retenciones_mantiene_el_comportamiento_historico()
    {
        using var esc = new Escenario();
        var compra = CrearCompra(esc, out int proveedorId);

        Assert.True(esc.Compras.MarcarPagada(compra.Id));
        Assert.Equal(0m, esc.Cuentas.Saldo(TipoCuenta.Proveedor, proveedorId));
        Assert.DoesNotContain(esc.UoW.MovimientosCuenta.Listar(),
            m => m.Comprobante.EndsWith("-RET", StringComparison.Ordinal));
    }

    private static Compra CrearCompra(Escenario esc, out int proveedorId)
    {
        var proveedor = new Proveedor { RazonSocial = "Proveedor QA", Documento = "30-11111111-1" };
        Assert.True(esc.Proveedores.Guardar(proveedor));
        proveedorId = proveedor.Id;
        var producto = esc.CrearProducto(stock: 0m, precio: 100m);
        var compra = new Compra { ProveedorId = proveedor.Id, ProveedorNombre = proveedor.RazonSocial, Fecha = esc.Reloj.Hoy };
        compra.Items.Add(new CompraItem
        {
            ProductoId = producto.Id, Codigo = producto.Codigo, Descripcion = producto.Nombre,
            Cantidad = 1m, PrecioUnitario = producto.PrecioVenta
        });
        Assert.True(esc.Compras.Crear(compra, proveedor.RazonSocial));
        return compra;
    }
}

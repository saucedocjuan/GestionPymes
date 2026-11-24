using GestionPymes.Application.Servicios;
using GestionPymes.Domain.Entities;

namespace GestionPymes.Tests;

/// <summary>Regresiones de los defectos P0 corregidos tras la auditoría.</summary>
public class CorreccionesP0Tests
{
    [Fact]
    public void Descuento_no_se_resta_dos_veces_en_kpis_ni_en_libro_iva()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var producto = esc.CrearProducto();

        var factura = new Factura { ClienteId = cliente.Id, Fecha = esc.Reloj.Hoy, FormaPago = "Efectivo" };
        factura.Items.Add(new FacturaItem
        {
            ProductoId = producto.Id, Codigo = producto.Codigo, Descripcion = producto.Nombre,
            Cantidad = 2m, PrecioUnitario = 100m, Descuento = 20m, AlicuotaIva = 21m
        });
        Assert.True(esc.Facturas.Crear(factura, cliente.RazonSocial));
        Assert.Equal(180m, factura.Subtotal); // 2 * 100 - 20

        var kpis = esc.Reportes.Kpis(esc.Reloj.Hoy.AddDays(-1), esc.Reloj.Hoy.AddDays(1));
        Assert.Contains(kpis, k => k.Nombre == "Ventas netas" && k.Valor == 180m);

        var libro = esc.Contabilidad.LibroIvaVentas(esc.Reloj.Hoy.AddDays(-1), esc.Reloj.Hoy.AddDays(1));
        var fila = Assert.Single(libro);
        Assert.Equal(180m, fila.Neto);
        Assert.Equal(factura.Total, fila.Total);
    }

    [Fact]
    public void Sync_upsert_es_idempotente_por_clave_natural_y_no_impone_el_id()
    {
        using var esc = new Escenario();

        var lote = new[]
        {
            new ClienteSyncDto { Id = 99, RazonSocial = "Sucursal A", Documento = " 20-11111111-1 " },
            new ClienteSyncDto { Id = 99, RazonSocial = "Sucursal B", Documento = "20-22222222-2" }
        };

        Assert.Equal(2, SincronizacionUpserts.Clientes(esc.UoW, lote));
        Assert.Equal(2, esc.UoW.Clientes.Listar().Count);
        Assert.All(esc.UoW.Clientes.Listar(), c => Assert.True(c.Id > 0));

        // Reintentar el mismo lote no crea duplicados aunque el Id remoto sea el mismo.
        Assert.Equal(2, SincronizacionUpserts.Clientes(esc.UoW, lote));
        Assert.Equal(2, esc.UoW.Clientes.Listar().Count);

        // La misma clave natural con otro Id actualiza la fila existente.
        Assert.Equal(1, SincronizacionUpserts.Clientes(esc.UoW, new[]
        {
            new ClienteSyncDto { Id = 777, RazonSocial = "Renombrado", Documento = "20-11111111-1" }
        }));
        Assert.Equal(2, esc.UoW.Clientes.Listar().Count);
        Assert.Contains(esc.UoW.Clientes.Listar(), c => c.RazonSocial == "Renombrado" && c.Id != 777);

        // Productos: el código normalizado manda, no el Id entrante.
        var productos = new[]
        {
            new ProductoSyncDto { Id = 5, Codigo = "SK-01", Nombre = "Uno", PrecioVenta = 10m },
            new ProductoSyncDto { Id = 6, Codigo = " sk-01 ", Nombre = "Dos", PrecioVenta = 20m }
        };
        Assert.Equal(1, SincronizacionUpserts.Productos(esc.UoW, productos));
        var producto = Assert.Single(esc.UoW.Productos.Listar());
        Assert.Equal("Uno", producto.Nombre); // el segundo se descarta por clave duplicada

        Assert.Equal(1, SincronizacionUpserts.Productos(esc.UoW, new[]
        {
            new ProductoSyncDto { Id = 999, Codigo = "SK-01", Nombre = "Actualizado", PrecioVenta = 30m }
        }));
        producto = Assert.Single(esc.UoW.Productos.Listar());
        Assert.Equal("Actualizado", producto.Nombre);
        Assert.Equal(30m, producto.PrecioVenta);
        Assert.NotEqual(999, producto.Id);
    }

    [Fact]
    public void Sync_upsert_omite_filas_sin_identidad()
    {
        using var esc = new Escenario();

        Assert.Equal(0, SincronizacionUpserts.Clientes(esc.UoW, new[]
        {
            new ClienteSyncDto { Id = 0, Documento = string.Empty, RazonSocial = "Sin identidad" }
        }));
        Assert.Empty(esc.UoW.Clientes.Listar());
    }
}

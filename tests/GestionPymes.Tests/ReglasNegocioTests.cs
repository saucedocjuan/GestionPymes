using GestionPymes.Application.Authorization;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Infrastructure.Persistencia;

namespace GestionPymes.Tests;

public class ReglasNegocioTests
{
    [Fact]
    public void Cliente_requiere_razon_social_y_rechaza_documento_duplicado()
    {
        using var esc = new Escenario();
        Assert.False(esc.Clientes.Guardar(new Cliente { Documento = "X" }));
        esc.CrearCliente();
        Assert.False(esc.Clientes.Guardar(new Cliente { RazonSocial = "Otro", Documento = "20-11111111-1" }));
        Assert.True(esc.Clientes.Guardar(new Cliente { RazonSocial = "Sin documento" }));
    }

    [Fact]
    public void Rol_consulta_no_puede_modificar_desde_la_capo_de_aplicacion()
    {
        using var esc = new Escenario();
        esc.Iniciar(Rol.Consulta);
        var resultado = esc.Clientes.Guardar(new Cliente { RazonSocial = "Prohibido" });
        Assert.False(resultado);
        Assert.Contains("no puede", resultado.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(esc.Clientes.Listar());
    }

    [Fact]
    public void Vendedor_puede_facturar_pero_no_eliminar_clientes()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var producto = esc.CrearProducto();
        esc.Iniciar(Rol.Vendedor);
        var factura = new Factura { ClienteId = cliente.Id, Fecha = esc.Reloj.Hoy };
        factura.Items.Add(new FacturaItem { ProductoId = producto.Id, Cantidad = 1m, PrecioUnitario = 10m });
        Assert.True(esc.Facturas.Crear(factura, cliente.RazonSocial));
        Assert.False(esc.Clientes.Eliminar(cliente.Id));
        Assert.False(Permisos.Puede(Rol.Vendedor, Modulo.Productos, Accion.Crear));
    }

    [Fact]
    public void Anular_es_una_accion_propia_y_no_se_disfraza_de_eliminar()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var producto = esc.CrearProducto();

        Assert.True(Permisos.Puede(Rol.Administrador, Modulo.Facturacion, Accion.Anular));
        Assert.True(Permisos.Puede(Rol.Vendedor, Modulo.Facturacion, Accion.Anular));
        Assert.False(Permisos.Puede(Rol.Consulta, Modulo.Facturacion, Accion.Anular));
        Assert.False(Permisos.Puede(Rol.Consulta, Modulo.Facturacion, Accion.Eliminar));

        var sinPermiso = esc.CrearFactura(cliente, producto);
        esc.Iniciar(Rol.Consulta);
        var rechazo = esc.Facturas.Anular(sinPermiso.Id);
        Assert.False(rechazo);
        Assert.Contains("anular", rechazo.Error, StringComparison.OrdinalIgnoreCase);

        esc.Iniciar(Rol.Vendedor);
        var permitida = esc.CrearFactura(cliente, producto);
        Assert.True(esc.Facturas.Anular(permitida.Id));
        Assert.Contains(esc.UoW.Auditoria.Listar(), a => a.Entidad == "Factura" && a.EntidadId == permitida.Id
            && a.Accion == Accion.Anular);
    }

    [Fact]
    public void Anular_un_comprobante_pagado_requiere_aprobacion_del_administrador()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var producto = esc.CrearProducto();
        var factura = esc.CrearFactura(cliente, producto);
        Assert.True(esc.Facturas.MarcarPagada(factura.Id, "Efectivo"));

        esc.Iniciar(Rol.Vendedor);
        var rechazo = esc.Facturas.Anular(factura.Id);
        Assert.False(rechazo);
        Assert.Contains("aprobar", rechazo.Error, StringComparison.OrdinalIgnoreCase);

        esc.Iniciar(Rol.Administrador);
        Assert.True(esc.Facturas.Anular(factura.Id));
        var auditorias = esc.UoW.Auditoria.Listar().Where(a => a.EntidadId == factura.Id).ToList();
        Assert.Contains(auditorias, a => a.Accion == Accion.Aprobar);
        Assert.Contains(auditorias, a => a.Accion == Accion.Anular);
    }

    [Fact]
    public void Anular_un_comprobante_contabilizado_crea_contraasiento_balanceado()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var producto = esc.CrearProducto();
        var factura = esc.CrearFactura(cliente, producto);
        Assert.True(esc.Contabilidad.GenerarAsientos(esc.Reloj.Hoy, esc.Reloj.Hoy));

        var original = esc.Contabilidad.Listar()
            .Single(a => a.Origen == "Factura" && a.OrigenId == factura.Id);
        Assert.True(esc.Facturas.Anular(factura.Id));

        var contra = esc.Contabilidad.Listar()
            .Single(a => a.Origen == "Anulación Factura" && a.OrigenId == factura.Id);
        Assert.True(contra.Balanceado);
        Assert.Equal(original.Items.Sum(i => i.Debito), contra.Items.Sum(i => i.Credito));
        Assert.Equal(original.Items.Sum(i => i.Credito), contra.Items.Sum(i => i.Debito));

        Assert.True(esc.Contabilidad.RevertirFactura(factura.Id, factura.Numero));
        Assert.Single(esc.Contabilidad.Listar().Where(a => a.Origen == "Anulación Factura"
            && a.OrigenId == factura.Id));
    }

    [Fact]
    public void Anular_compra_contabilizada_tambien_revierte_el_asiento()
    {
        using var esc = new Escenario();
        var proveedor = new Proveedor { RazonSocial = "Proveedor QA", Documento = "20-22222222-2" };
        Assert.True(esc.Proveedores.Guardar(proveedor));
        var producto = esc.CrearProducto();
        var compra = new Compra { ProveedorId = proveedor.Id, Fecha = esc.Reloj.Hoy };
        compra.Items.Add(new CompraItem
        {
            ProductoId = producto.Id, Cantidad = 2m, PrecioUnitario = 50m
        });
        Assert.True(esc.Compras.Crear(compra, proveedor.RazonSocial));
        Assert.True(esc.Contabilidad.GenerarAsientos(esc.Reloj.Hoy, esc.Reloj.Hoy));
        Assert.True(esc.Compras.Anular(compra.Id));

        var contra = esc.Contabilidad.Listar()
            .Single(a => a.Origen == "Anulación Compra" && a.OrigenId == compra.Id);
        Assert.True(contra.Balanceado);
    }

    [Fact]
    public void Editar_producto_nunca_sobrescribe_el_stock()
    {
        using var esc = new Escenario();
        var producto = esc.CrearProducto(10m);
        Assert.Equal(10m, esc.Productos.Obtener(producto.Id)!.Stock);

        producto.Stock = 999m;
        producto.Nombre = "Nombre editado";
        Assert.True(esc.Productos.Guardar(producto));

        Assert.Equal(10m, esc.Productos.Obtener(producto.Id)!.Stock);
        Assert.Equal("Nombre editado", esc.Productos.Obtener(producto.Id)!.Nombre);
        Assert.Single(esc.UoW.MovimientosStock.Listar());
    }

    [Fact]
    public void Stock_insuficiente_se_rechaza_sin_mutar_estado()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var producto = esc.CrearProducto(1m);
        var factura = new Factura { ClienteId = cliente.Id, Fecha = esc.Reloj.Hoy };
        factura.Items.Add(new FacturaItem { ProductoId = producto.Id, Cantidad = 5m, PrecioUnitario = 10m });

        var resultado = esc.Facturas.Crear(factura, cliente.RazonSocial);
        Assert.False(resultado);
        Assert.Contains("Stock insuficiente", resultado.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1m, esc.Productos.Obtener(producto.Id)!.Stock);
        Assert.Empty(esc.Facturas.Listar());
        Assert.Empty(esc.UoW.MovimientosCuenta.Listar());
    }

    [Fact]
    public void Factura_genera_deuda_descuenta_stock_y_numera()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var producto = esc.CrearProducto(10m, 100m, 21m);
        var factura = esc.CrearFactura(cliente, producto);

        Assert.Equal("2026-0001", factura.Numero);
        Assert.Equal(242m, factura.Total);
        Assert.Equal(8m, esc.Productos.Obtener(producto.Id)!.Stock);
        Assert.Equal(242m, esc.Cuentas.Saldo(TipoCuenta.Cliente, cliente.Id));
        Assert.Equal(2m, esc.UoW.MovimientosStock.Listar().Single(m => m.Tipo == TipoMovimientoStock.Salida).Cantidad);
    }

    [Fact]
    public void Marcar_pagada_acredita_solo_la_diferencia()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var factura = esc.CrearFactura(cliente, esc.CrearProducto());

        Assert.True(esc.Cuentas.Registrar(TipoCuenta.Cliente, cliente.Id, 100m, "Cobro parcial", "Efectivo", true, factura.Numero));
        Assert.Equal(142m, esc.Cuentas.Saldo(TipoCuenta.Cliente, cliente.Id));

        Assert.True(esc.Facturas.MarcarPagada(factura.Id, "Transferencia"));
        Assert.Equal(0m, esc.Cuentas.Saldo(TipoCuenta.Cliente, cliente.Id));
        Assert.Equal(242m, esc.UoW.MovimientosCuenta.Listar().Sum(m => m.Credito));
        Assert.Equal(EstadoComprobante.Pagada, esc.Facturas.Obtener(factura.Id)!.Estado);
    }

    [Fact]
    public void Anular_factura_pagada_deja_neto_cero_y_devuelve_stock()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var producto = esc.CrearProducto(10m);
        var factura = esc.CrearFactura(cliente, producto);
        Assert.True(esc.Facturas.MarcarPagada(factura.Id, "Efectivo"));
        Assert.Equal(0m, esc.Cuentas.Saldo(TipoCuenta.Cliente, cliente.Id));

        Assert.True(esc.Facturas.Anular(factura.Id));

        Assert.Equal(0m, esc.Cuentas.Saldo(TipoCuenta.Cliente, cliente.Id));
        Assert.Equal(10m, esc.Productos.Obtener(producto.Id)!.Stock);
        Assert.Equal(EstadoComprobante.Anulada, esc.Facturas.Obtener(factura.Id)!.Estado);
        Assert.Contains(esc.UoW.MovimientosCuenta.Listar(), m => m.Comprobante.EndsWith("-ANU", StringComparison.Ordinal));
    }

    [Fact]
    public void Anular_compra_revierte_deuda_y_stock()
    {
        using var esc = new Escenario();
        var proveedor = new Proveedor { RazonSocial = "Proveedor QA", Documento = "30-11111111-1" };
        Assert.True(esc.Proveedores.Guardar(proveedor));
        var producto = esc.CrearProducto(0m, 50m);
        var compra = new Compra { ProveedorId = proveedor.Id, Fecha = esc.Reloj.Hoy };
        compra.Items.Add(new CompraItem { ProductoId = producto.Id, Cantidad = 3m, PrecioUnitario = 50m });
        Assert.True(esc.Compras.Crear(compra, proveedor.RazonSocial));
        Assert.Equal(3m, esc.Productos.Obtener(producto.Id)!.Stock);
        Assert.Equal(-181.5m, esc.Cuentas.Saldo(TipoCuenta.Proveedor, proveedor.Id));

        Assert.True(esc.Compras.Anular(compra.Id));

        Assert.Equal(0m, esc.Productos.Obtener(producto.Id)!.Stock);
        Assert.Equal(0m, esc.Cuentas.Saldo(TipoCuenta.Proveedor, proveedor.Id));
    }

    [Fact]
    public void Reportes_excluyen_comprobantes_anulados()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var producto = esc.CrearProducto(20m);
        var factura = esc.CrearFactura(cliente, producto);
        Assert.True(esc.Facturas.Anular(factura.Id));

        var resumen = esc.Reportes.ResumenPeriodo(new DateTime(2026, 1, 1), new DateTime(2026, 12, 31));
        Assert.Equal(0m, resumen.Ventas);
        Assert.Equal(0, resumen.Facturas);
    }

    [Fact]
    public void Usuario_no_puede_eliminarse_a_si_mismo()
    {
        using var esc = new Escenario();
        Assert.False(esc.Usuarios.Eliminar(1));
        Assert.Contains(esc.Usuarios.Listar(), u => u.Id == 1);
    }

    [Fact]
    public void Los_datos_sobreviven_a_un_reinicio_incluidos_items_y_saldos()
    {
        using var esc = new Escenario();
        var cliente = esc.CrearCliente();
        var producto = esc.CrearProducto(10m);
        var factura = esc.CrearFactura(cliente, producto);
        string archivo = esc.UoW.Archivo;

        var otro = new UnidadDeTrabajoMemoria(archivo);
        var recargada = otro.Facturas.Obtener(factura.Id)!;
        Assert.Equal(factura.Numero, recargada.Numero);
        Assert.Single(recargada.Items);
        Assert.Equal(8m, otro.Productos.Obtener(producto.Id)!.Stock);
        Assert.Equal(242m, otro.MovimientosCuenta.Listar().Sum(m => m.Debito - m.Credito));
    }

    [Fact]
    public void Password_hash_es_versionado_y_migra_el_formato_legacy()
    {
        using var esc = new Escenario();
        var (salt, hash) = esc.Hasher.Crear("ClaveSegura123!");
        Assert.StartsWith("pbkdf2$600000$", hash);
        Assert.True(esc.Hasher.Verificar("ClaveSegura123!", salt, hash));
        Assert.False(esc.Hasher.Verificar("ClaveIncorrecta", salt, hash));
        Assert.False(esc.Hasher.RequiereMigracion(hash));

        var usuario = new Usuario
        {
            NombreUsuario = "legacy", Nombre = "Legacy", Rol = Rol.Vendedor,
            Salt = salt, PasswordHash = Escenario.HashLegacy("ClaveSegura123!", salt)
        };
        esc.UoW.Usuarios.Agregar(usuario);
        Assert.True(esc.Hasher.RequiereMigracion(usuario.PasswordHash));

        var resultado = esc.Auth.Iniciar("legacy", "ClaveSegura123!");
        Assert.True(resultado);
        Assert.StartsWith("pbkdf2$600000$", esc.UoW.Usuarios.Obtener(usuario.Id)!.PasswordHash);
        Assert.True(esc.Sesion.Autenticado);
        Assert.Equal(Rol.Vendedor, esc.Sesion.Rol);
    }

    [Fact]
    public void Ajuste_de_inventario_fija_el_stock_y_rechaza_negativo()
    {
        using var esc = new Escenario();
        var producto = esc.CrearProducto(10m);
        Assert.True(esc.Inventario.Registrar(producto.Id, TipoMovimientoStock.Ajuste, 4m, "Conteo físico", "AJ-1"));
        Assert.Equal(4m, esc.Productos.Obtener(producto.Id)!.Stock);

        esc.Iniciar(Rol.Almacenero);
        Assert.True(esc.Inventario.Registrar(producto.Id, TipoMovimientoStock.Salida, 2m, "Mermas", "AJ-2"));
        Assert.Equal(2m, esc.Productos.Obtener(producto.Id)!.Stock);
        Assert.False(esc.Inventario.Registrar(producto.Id, TipoMovimientoStock.Salida, 5m, "Exceso", "AJ-3"));
        Assert.Equal(2m, esc.Productos.Obtener(producto.Id)!.Stock);
        Assert.Equal(3, esc.UoW.MovimientosStock.Listar().Count);
    }
}

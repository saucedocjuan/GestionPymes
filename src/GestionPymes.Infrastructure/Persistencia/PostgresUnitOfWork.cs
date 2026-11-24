using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;
using Npgsql;

namespace GestionPymes.Infrastructure.Persistencia;

/// <summary>
/// Unidad de trabajo PostgreSQL. Una conexión y una transacción por instancia:
/// las escrituras son atómicas hasta GuardarCambios y visibles para la propia transacción.
/// </summary>
public sealed class PostgresUnitOfWork : IUnitOfWork, IDisposable
{
    private readonly NpgsqlConnection _conexion;
    private NpgsqlTransaction _transaccion;
    private bool _dispuesto;

    public PostgresUnitOfWork(string cadenaConexion)
    {
        _conexion = new NpgsqlConnection(cadenaConexion);
        _conexion.Open();
        _transaccion = _conexion.BeginTransaction();

        NpgsqlTransaction Tx() => _transaccion ?? throw new InvalidOperationException("La transacción ya fue cerrada.");

        Clientes = new RepositorioSql<Cliente>(_conexion, Tx, "clientes",
            new[] { "razon_social", "documento", "telefono", "email", "condicion_iva", "limite_credito", "activo" },
            l => new Cliente
            {
                Id = l.Entero("id"), RazonSocial = l.Texto("razon_social"), Documento = l.Texto("documento"),
                Telefono = l.Texto("telefono"), Email = l.Texto("email"), CondicionIva = l.Texto("condicion_iva"),
                LimiteCredito = l.Numero("limite_credito"), Activo = l.Booleano("activo")
            },
            (c, e) =>
            {
                c.Parameters.AddWithValue("@razon_social", e.RazonSocial);
                c.Parameters.AddWithValue("@documento", e.Documento);
                c.Parameters.AddWithValue("@telefono", e.Telefono);
                c.Parameters.AddWithValue("@email", e.Email);
                c.Parameters.AddWithValue("@condicion_iva", e.CondicionIva);
                c.Parameters.AddWithValue("@limite_credito", e.LimiteCredito);
                c.Parameters.AddWithValue("@activo", e.Activo);
            });

        Proveedores = new RepositorioSql<Proveedor>(_conexion, Tx, "proveedores",
            new[] { "razon_social", "documento", "telefono", "email", "activo" },
            l => new Proveedor
            {
                Id = l.Entero("id"), RazonSocial = l.Texto("razon_social"), Documento = l.Texto("documento"),
                Telefono = l.Texto("telefono"), Email = l.Texto("email"), Activo = l.Booleano("activo")
            },
            (c, e) =>
            {
                c.Parameters.AddWithValue("@razon_social", e.RazonSocial);
                c.Parameters.AddWithValue("@documento", e.Documento);
                c.Parameters.AddWithValue("@telefono", e.Telefono);
                c.Parameters.AddWithValue("@email", e.Email);
                c.Parameters.AddWithValue("@activo", e.Activo);
            });

        Productos = new RepositorioSql<Producto>(_conexion, Tx, "productos",
            new[] { "codigo", "nombre", "descripcion", "unidad", "precio_compra", "precio_venta", "stock",
                "stock_minimo", "alicuota_iva", "activo" },
            l => new Producto
            {
                Id = l.Entero("id"), Codigo = l.Texto("codigo"), Nombre = l.Texto("nombre"),
                Descripcion = l.Texto("descripcion"), Unidad = l.Texto("unidad"),
                PrecioCompra = l.Numero("precio_compra"), PrecioVenta = l.Numero("precio_venta"),
                Stock = l.Numero("stock"), StockMinimo = l.Numero("stock_minimo"),
                AlicuotaIva = l.Numero("alicuota_iva"), Activo = l.Booleano("activo")
            },
            (c, e) =>
            {
                c.Parameters.AddWithValue("@codigo", e.Codigo);
                c.Parameters.AddWithValue("@nombre", e.Nombre);
                c.Parameters.AddWithValue("@descripcion", e.Descripcion);
                c.Parameters.AddWithValue("@unidad", e.Unidad);
                c.Parameters.AddWithValue("@precio_compra", e.PrecioCompra);
                c.Parameters.AddWithValue("@precio_venta", e.PrecioVenta);
                c.Parameters.AddWithValue("@stock", e.Stock);
                c.Parameters.AddWithValue("@stock_minimo", e.StockMinimo);
                c.Parameters.AddWithValue("@alicuota_iva", e.AlicuotaIva);
                c.Parameters.AddWithValue("@activo", e.Activo);
            });

        Facturas = new RepositorioSql<Factura>(_conexion, Tx, "facturas",
            new[] { "numero", "fecha", "cliente_id", "cliente_nombre", "subtotal", "descuento", "total_iva",
                "total", "estado", "forma_pago", "observaciones" },
            LeerFactura,
            EscribirFactura,
            SincronizarItemsFactura,
            CargarItemsFactura);

        Compras = new RepositorioSql<Compra>(_conexion, Tx, "compras",
            new[] { "numero", "fecha", "proveedor_id", "proveedor_nombre", "subtotal", "total_iva",
                "total", "estado", "observaciones" },
            LeerCompra,
            EscribirCompra,
            SincronizarItemsCompra,
            CargarItemsCompra);

        MovimientosStock = new RepositorioSql<MovimientoStock>(_conexion, Tx, "movimientos_stock",
            new[] { "producto_id", "fecha", "tipo", "cantidad", "stock_anterior", "stock_posterior",
                "motivo", "documento", "usuario_id" },
            l => new MovimientoStock
            {
                Id = l.Entero("id"), ProductoId = l.Entero("producto_id"), Fecha = l.Fecha("fecha"),
                Tipo = Enum.Parse<TipoMovimientoStock>(l.Texto("tipo")), Cantidad = l.Numero("cantidad"),
                StockAnterior = l.Numero("stock_anterior"), StockPosterior = l.Numero("stock_posterior"),
                Motivo = l.Texto("motivo"), Documento = l.Texto("documento"), UsuarioId = l.EnteroNulo("usuario_id")
            },
            (c, e) =>
            {
                c.Parameters.AddWithValue("@producto_id", e.ProductoId);
                c.Parameters.AddWithValue("@fecha", e.Fecha);
                c.Parameters.AddWithValue("@tipo", e.Tipo.ToString());
                c.Parameters.AddWithValue("@cantidad", e.Cantidad);
                c.Parameters.AddWithValue("@stock_anterior", e.StockAnterior);
                c.Parameters.AddWithValue("@stock_posterior", e.StockPosterior);
                c.Parameters.AddWithValue("@motivo", e.Motivo);
                c.Parameters.AddWithValue("@documento", e.Documento);
                c.Parameters.AddWithValue("@usuario_id", (object?)e.UsuarioId ?? DBNull.Value);
            });

        MovimientosCuenta = new RepositorioSql<MovimientoCuenta>(_conexion, Tx, "movimientos_cuenta",
            new[] { "tipo", "entidad_id", "fecha", "concepto", "debito", "credito", "saldo",
                "forma_pago", "comprobante", "usuario_id" },
            l => new MovimientoCuenta
            {
                Id = l.Entero("id"), Tipo = Enum.Parse<TipoCuenta>(l.Texto("tipo")),
                EntidadId = l.Entero("entidad_id"), Fecha = l.Fecha("fecha"), Concepto = l.Texto("concepto"),
                Debito = l.Numero("debito"), Credito = l.Numero("credito"), Saldo = l.Numero("saldo"),
                FormaPago = l.Texto("forma_pago"), Comprobante = l.Texto("comprobante"),
                UsuarioId = l.EnteroNulo("usuario_id")
            },
            (c, e) =>
            {
                c.Parameters.AddWithValue("@tipo", e.Tipo.ToString());
                c.Parameters.AddWithValue("@entidad_id", e.EntidadId);
                c.Parameters.AddWithValue("@fecha", e.Fecha);
                c.Parameters.AddWithValue("@concepto", e.Concepto);
                c.Parameters.AddWithValue("@debito", e.Debito);
                c.Parameters.AddWithValue("@credito", e.Credito);
                c.Parameters.AddWithValue("@saldo", e.Saldo);
                c.Parameters.AddWithValue("@forma_pago", e.FormaPago);
                c.Parameters.AddWithValue("@comprobante", e.Comprobante);
                c.Parameters.AddWithValue("@usuario_id", (object?)e.UsuarioId ?? DBNull.Value);
            });

        Usuarios = new RepositorioSql<Usuario>(_conexion, Tx, "usuarios",
            new[] { "nombre_usuario", "nombre", "rol", "password_hash", "salt", "activo",
                "debe_cambiar_password", "ultimo_acceso" },
            l => new Usuario
            {
                Id = l.Entero("id"), NombreUsuario = l.Texto("nombre_usuario"), Nombre = l.Texto("nombre"),
                Rol = Enum.Parse<Rol>(l.Texto("rol")), PasswordHash = l.Texto("password_hash"), Salt = l.Texto("salt"),
                Activo = l.Booleano("activo"), DebeCambiarPassword = l.Booleano("debe_cambiar_password"),
                UltimoAcceso = l.FechaNula("ultimo_acceso")
            },
            (c, e) =>
            {
                c.Parameters.AddWithValue("@nombre_usuario", e.NombreUsuario);
                c.Parameters.AddWithValue("@nombre", e.Nombre);
                c.Parameters.AddWithValue("@rol", e.Rol.ToString());
                c.Parameters.AddWithValue("@password_hash", e.PasswordHash);
                c.Parameters.AddWithValue("@salt", e.Salt);
                c.Parameters.AddWithValue("@activo", e.Activo);
                c.Parameters.AddWithValue("@debe_cambiar_password", e.DebeCambiarPassword);
                c.Parameters.AddWithValue("@ultimo_acceso", (object?)e.UltimoAcceso ?? DBNull.Value);
            });

        Empresa = new RepositorioSql<EmpresaConfig>(_conexion, Tx, "empresa_config",
            new[] { "nombre", "cuit", "direccion", "telefono", "email", "simbolo_moneda", "alicuota_iva" },
            l => new EmpresaConfig
            {
                Id = l.Entero("id"), Nombre = l.Texto("nombre"), Cuit = l.Texto("cuit"),
                Direccion = l.Texto("direccion"), Telefono = l.Texto("telefono"), Email = l.Texto("email"),
                SimboloMoneda = l.Texto("simbolo_moneda"), AlicuotaIva = l.Numero("alicuota_iva")
            },
            (c, e) =>
            {
                c.Parameters.AddWithValue("@nombre", e.Nombre);
                c.Parameters.AddWithValue("@cuit", e.Cuit);
                c.Parameters.AddWithValue("@direccion", e.Direccion);
                c.Parameters.AddWithValue("@telefono", e.Telefono);
                c.Parameters.AddWithValue("@email", e.Email);
                c.Parameters.AddWithValue("@simbolo_moneda", e.SimboloMoneda);
                c.Parameters.AddWithValue("@alicuota_iva", e.AlicuotaIva);
            });

        Auditoria = new RepositorioSql<Auditoria>(_conexion, Tx, "auditoria",
            new[] { "fecha", "usuario_id", "usuario_nombre", "modulo", "accion", "entidad", "entidad_id", "detalle" },
            l => new Auditoria
            {
                Id = l.Entero("id"), Fecha = l.Fecha("fecha"), UsuarioId = l.EnteroNulo("usuario_id"),
                UsuarioNombre = l.Texto("usuario_nombre"), Modulo = Enum.Parse<Modulo>(l.Texto("modulo")),
                Accion = Enum.Parse<Accion>(l.Texto("accion")), Entidad = l.Texto("entidad"),
                EntidadId = l.Entero("entidad_id"), Detalle = l.Texto("detalle")
            },
            (c, e) =>
            {
                c.Parameters.AddWithValue("@fecha", e.Fecha);
                c.Parameters.AddWithValue("@usuario_id", (object?)e.UsuarioId ?? DBNull.Value);
                c.Parameters.AddWithValue("@usuario_nombre", e.UsuarioNombre);
                c.Parameters.AddWithValue("@modulo", e.Modulo.ToString());
                c.Parameters.AddWithValue("@accion", e.Accion.ToString());
                c.Parameters.AddWithValue("@entidad", e.Entidad);
                c.Parameters.AddWithValue("@entidad_id", e.EntidadId);
                c.Parameters.AddWithValue("@detalle", e.Detalle);
            });
    }

    public IRepository<Cliente> Clientes { get; }
    public IRepository<Proveedor> Proveedores { get; }
    public IRepository<Producto> Productos { get; }
    public IRepository<Factura> Facturas { get; }
    public IRepository<Compra> Compras { get; }
    public IRepository<MovimientoStock> MovimientosStock { get; }
    public IRepository<MovimientoCuenta> MovimientosCuenta { get; }
    public IRepository<Usuario> Usuarios { get; }
    public IRepository<EmpresaConfig> Empresa { get; }
    public IRepository<Auditoria> Auditoria { get; }

    public void BloquearNumeracion(string clave)
    {
        using var comando = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtext(@clave))", _conexion, _transaccion);
        comando.Parameters.AddWithValue("@clave", clave);
        comando.ExecuteScalar();
    }

    public void GuardarCambios()
    {
        _transaccion.Commit();
        _transaccion.Dispose();
        _transaccion = _conexion.BeginTransaction();
    }

    public void DescartarCambios()
    {
        _transaccion.Rollback();
        _transaccion.Dispose();
        _transaccion = _conexion.BeginTransaction();
    }

    public void Dispose()
    {
        if (_dispuesto) return;
        _dispuesto = true;
        try { _transaccion.Rollback(); } catch (NpgsqlException) { }
        _transaccion.Dispose();
        _conexion.Dispose();
    }

    private static Factura LeerFactura(NpgsqlDataReader l)
    {
        var factura = new Factura
        {
            Id = l.Entero("id"), Numero = l.Texto("numero"), Fecha = l.Fecha("fecha"),
            ClienteId = l.Entero("cliente_id"), ClienteNombre = l.Texto("cliente_nombre"),
            Subtotal = l.Numero("subtotal"), Descuento = l.Numero("descuento"), TotalIva = l.Numero("total_iva"),
            Total = l.Numero("total"), Estado = Enum.Parse<EstadoComprobante>(l.Texto("estado")),
            FormaPago = l.Texto("forma_pago"), Observaciones = l.Texto("observaciones")
        };
        return factura;
    }

    private static void CargarItemsFactura(NpgsqlConnection c, NpgsqlTransaction t, Factura factura)
    {
        using var cmd = new NpgsqlCommand("SELECT * FROM public.factura_items WHERE factura_id=@id ORDER BY id", c, t);
        cmd.Parameters.AddWithValue("@id", factura.Id);
        using var items = cmd.ExecuteReader();
        while (items.Read())
            factura.Items.Add(new FacturaItem
            {
                Id = items.Entero("id"), FacturaId = factura.Id, ProductoId = items.EnteroNulo("producto_id"),
                Codigo = items.Texto("codigo"), Descripcion = items.Texto("descripcion"),
                Cantidad = items.Numero("cantidad"), PrecioUnitario = items.Numero("precio_unitario"),
                Descuento = items.Numero("descuento"), AlicuotaIva = items.Numero("alicuota_iva"),
                Subtotal = items.Numero("subtotal")
            });
    }

    private static void EscribirFactura(NpgsqlCommand c, Factura e)
    {
        c.Parameters.AddWithValue("@numero", e.Numero);
        c.Parameters.AddWithValue("@fecha", e.Fecha);
        c.Parameters.AddWithValue("@cliente_id", e.ClienteId);
        c.Parameters.AddWithValue("@cliente_nombre", e.ClienteNombre);
        c.Parameters.AddWithValue("@subtotal", e.Subtotal);
        c.Parameters.AddWithValue("@descuento", e.Descuento);
        c.Parameters.AddWithValue("@total_iva", e.TotalIva);
        c.Parameters.AddWithValue("@total", e.Total);
        c.Parameters.AddWithValue("@estado", e.Estado.ToString());
        c.Parameters.AddWithValue("@forma_pago", e.FormaPago);
        c.Parameters.AddWithValue("@observaciones", e.Observaciones);
    }

    private static void SincronizarItemsFactura(NpgsqlConnection c, NpgsqlTransaction t, Factura e)
    {
        using (var borrar = new NpgsqlCommand("DELETE FROM public.factura_items WHERE factura_id=@id", c, t))
        {
            borrar.Parameters.AddWithValue("@id", e.Id);
            borrar.ExecuteNonQuery();
        }
        foreach (var item in e.Items)
        {
            item.FacturaId = e.Id;
            using var insertar = new NpgsqlCommand(
                "INSERT INTO public.factura_items(factura_id, producto_id, codigo, descripcion, cantidad, " +
                "precio_unitario, descuento, alicuota_iva, subtotal) " +
                "VALUES(@factura_id,@producto_id,@codigo,@descripcion,@cantidad,@precio_unitario,@descuento,@alicuota_iva,@subtotal) " +
                "RETURNING id", c, t);
            insertar.Parameters.AddWithValue("@factura_id", e.Id);
            insertar.Parameters.AddWithValue("@producto_id", (object?)item.ProductoId ?? DBNull.Value);
            insertar.Parameters.AddWithValue("@codigo", item.Codigo);
            insertar.Parameters.AddWithValue("@descripcion", item.Descripcion);
            insertar.Parameters.AddWithValue("@cantidad", item.Cantidad);
            insertar.Parameters.AddWithValue("@precio_unitario", item.PrecioUnitario);
            insertar.Parameters.AddWithValue("@descuento", item.Descuento);
            insertar.Parameters.AddWithValue("@alicuota_iva", item.AlicuotaIva);
            insertar.Parameters.AddWithValue("@subtotal", item.Subtotal);
            item.Id = Convert.ToInt32(insertar.ExecuteScalar());
        }
    }

    private static Compra LeerCompra(NpgsqlDataReader l)
    {
        var compra = new Compra
        {
            Id = l.Entero("id"), Numero = l.Texto("numero"), Fecha = l.Fecha("fecha"),
            ProveedorId = l.Entero("proveedor_id"), ProveedorNombre = l.Texto("proveedor_nombre"),
            Subtotal = l.Numero("subtotal"), TotalIva = l.Numero("total_iva"), Total = l.Numero("total"),
            Estado = Enum.Parse<EstadoComprobante>(l.Texto("estado")), Observaciones = l.Texto("observaciones")
        };
        return compra;
    }

    private static void CargarItemsCompra(NpgsqlConnection c, NpgsqlTransaction t, Compra compra)
    {
        using var cmd = new NpgsqlCommand("SELECT * FROM public.compra_items WHERE compra_id=@id ORDER BY id", c, t);
        cmd.Parameters.AddWithValue("@id", compra.Id);
        using var items = cmd.ExecuteReader();
        while (items.Read())
            compra.Items.Add(new CompraItem
            {
                Id = items.Entero("id"), CompraId = compra.Id, ProductoId = items.Entero("producto_id"),
                Codigo = items.Texto("codigo"), Descripcion = items.Texto("descripcion"),
                Cantidad = items.Numero("cantidad"), PrecioUnitario = items.Numero("precio_unitario"),
                Subtotal = items.Numero("subtotal")
            });
    }

    private static void EscribirCompra(NpgsqlCommand c, Compra e)
    {
        c.Parameters.AddWithValue("@numero", e.Numero);
        c.Parameters.AddWithValue("@fecha", e.Fecha);
        c.Parameters.AddWithValue("@proveedor_id", e.ProveedorId);
        c.Parameters.AddWithValue("@proveedor_nombre", e.ProveedorNombre);
        c.Parameters.AddWithValue("@subtotal", e.Subtotal);
        c.Parameters.AddWithValue("@total_iva", e.TotalIva);
        c.Parameters.AddWithValue("@total", e.Total);
        c.Parameters.AddWithValue("@estado", e.Estado.ToString());
        c.Parameters.AddWithValue("@observaciones", e.Observaciones);
    }

    private static void SincronizarItemsCompra(NpgsqlConnection c, NpgsqlTransaction t, Compra e)
    {
        using (var borrar = new NpgsqlCommand("DELETE FROM public.compra_items WHERE compra_id=@id", c, t))
        {
            borrar.Parameters.AddWithValue("@id", e.Id);
            borrar.ExecuteNonQuery();
        }
        foreach (var item in e.Items)
        {
            item.CompraId = e.Id;
            using var insertar = new NpgsqlCommand(
                "INSERT INTO public.compra_items(compra_id, producto_id, codigo, descripcion, cantidad, precio_unitario, subtotal) " +
                "VALUES(@compra_id,@producto_id,@codigo,@descripcion,@cantidad,@precio_unitario,@subtotal) RETURNING id", c, t);
            insertar.Parameters.AddWithValue("@compra_id", e.Id);
            insertar.Parameters.AddWithValue("@producto_id", item.ProductoId);
            insertar.Parameters.AddWithValue("@codigo", item.Codigo);
            insertar.Parameters.AddWithValue("@descripcion", item.Descripcion);
            insertar.Parameters.AddWithValue("@cantidad", item.Cantidad);
            insertar.Parameters.AddWithValue("@precio_unitario", item.PrecioUnitario);
            insertar.Parameters.AddWithValue("@subtotal", item.Subtotal);
            item.Id = Convert.ToInt32(insertar.ExecuteScalar());
        }
    }
}

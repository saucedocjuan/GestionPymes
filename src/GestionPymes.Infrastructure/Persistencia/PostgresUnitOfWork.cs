using System.Text.Json;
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
                "total", "estado", "forma_pago", "observaciones", "vencimiento", "medio_pago", "electronico",
                "letra", "condicion_pago" },
            LeerFactura,
            EscribirFactura,
            SincronizarItemsFactura,
            CargarItemsFactura);

        // Los ítems se guardan como JSON: nunca se consultan por separado y
        // evitan un segundo repositorio con sincronización de filas.
        Documentos = new RepositorioSql<DocumentoComercial>(_conexion, Tx, "documentos_comerciales",
            new[] { "tipo", "numero", "fecha", "vencimiento", "cliente_id", "cliente_nombre", "estado",
                "origen_id", "factura_id", "subtotal", "descuento", "total_iva", "total",
                "condicion_pago", "forma_pago", "observaciones", "items_json" },
            l => new DocumentoComercial
            {
                Id = l.Entero("id"), Tipo = Enum.Parse<TipoDocumento>(l.Texto("tipo")),
                Numero = l.Texto("numero"), Fecha = l.Fecha("fecha"), Vencimiento = l.FechaNula("vencimiento"),
                ClienteId = l.Entero("cliente_id"), ClienteNombre = l.Texto("cliente_nombre"),
                Estado = Enum.Parse<EstadoDocumento>(l.Texto("estado")),
                OrigenId = l.EnteroNulo("origen_id"), FacturaId = l.EnteroNulo("factura_id"),
                Subtotal = l.Numero("subtotal"), Descuento = l.Numero("descuento"),
                TotalIva = l.Numero("total_iva"), Total = l.Numero("total"),
                CondicionPago = l.Texto("condicion_pago"), FormaPago = l.Texto("forma_pago"),
                Observaciones = l.Texto("observaciones"),
                Items = JsonSerializer.Deserialize<List<DocumentoItem>>(l.Texto("items_json")) ?? new()
            },
            (c, e) =>
            {
                c.Parameters.AddWithValue("@tipo", e.Tipo.ToString());
                c.Parameters.AddWithValue("@numero", e.Numero);
                c.Parameters.AddWithValue("@fecha", e.Fecha.Date);
                c.Parameters.AddWithValue("@vencimiento", (object?)e.Vencimiento ?? DBNull.Value);
                c.Parameters.AddWithValue("@cliente_id", e.ClienteId);
                c.Parameters.AddWithValue("@cliente_nombre", e.ClienteNombre);
                c.Parameters.AddWithValue("@estado", e.Estado.ToString());
                c.Parameters.AddWithValue("@origen_id", (object?)e.OrigenId ?? DBNull.Value);
                c.Parameters.AddWithValue("@factura_id", (object?)e.FacturaId ?? DBNull.Value);
                c.Parameters.AddWithValue("@subtotal", e.Subtotal);
                c.Parameters.AddWithValue("@descuento", e.Descuento);
                c.Parameters.AddWithValue("@total_iva", e.TotalIva);
                c.Parameters.AddWithValue("@total", e.Total);
                c.Parameters.AddWithValue("@condicion_pago", e.CondicionPago);
                c.Parameters.AddWithValue("@forma_pago", e.FormaPago);
                c.Parameters.AddWithValue("@observaciones", e.Observaciones);
                c.Parameters.AddWithValue("@items_json", JsonSerializer.Serialize(e.Items));
            });

        Compras = new RepositorioSql<Compra>(_conexion, Tx, "compras",
            new[] { "numero", "fecha", "proveedor_id", "proveedor_nombre", "subtotal", "total_iva",
                "total", "estado", "observaciones", "vencimiento", "medio_pago" },
            LeerCompra,
            EscribirCompra,
            SincronizarItemsCompra,
            CargarItemsCompra);

        MovimientosStock = new RepositorioSql<MovimientoStock>(_conexion, Tx, "movimientos_stock",
            new[] { "producto_id", "fecha", "tipo", "cantidad", "stock_anterior", "stock_posterior",
                "motivo", "documento", "usuario_id", "deposito_id", "lote_id" },
            l => new MovimientoStock
            {
                Id = l.Entero("id"), ProductoId = l.Entero("producto_id"), Fecha = l.Fecha("fecha"),
                Tipo = Enum.Parse<TipoMovimientoStock>(l.Texto("tipo")), Cantidad = l.Numero("cantidad"),
                StockAnterior = l.Numero("stock_anterior"), StockPosterior = l.Numero("stock_posterior"),
                Motivo = l.Texto("motivo"), Documento = l.Texto("documento"), UsuarioId = l.EnteroNulo("usuario_id"),
                DepositoId = l.Entero("deposito_id"), LoteId = l.EnteroNulo("lote_id")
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
                c.Parameters.AddWithValue("@deposito_id", e.DepositoId);
                c.Parameters.AddWithValue("@lote_id", (object?)e.LoteId ?? DBNull.Value);
            });

        MovimientosCuenta = new RepositorioSql<MovimientoCuenta>(_conexion, Tx, "movimientos_cuenta",
            new[] { "tipo", "entidad_id", "fecha", "concepto", "debito", "credito", "saldo",
                "forma_pago", "comprobante", "usuario_id", "tipo_comprobante", "comprobante_id",
                "vencimiento", "medio_pago", "aplicado" },
            l => new MovimientoCuenta
            {
                Id = l.Entero("id"), Tipo = Enum.Parse<TipoCuenta>(l.Texto("tipo")),
                EntidadId = l.Entero("entidad_id"), Fecha = l.Fecha("fecha"), Concepto = l.Texto("concepto"),
                Debito = l.Numero("debito"), Credito = l.Numero("credito"), Saldo = l.Numero("saldo"),
                FormaPago = l.Texto("forma_pago"), Comprobante = l.Texto("comprobante"),
                UsuarioId = l.EnteroNulo("usuario_id"), TipoComprobante = l.Texto("tipo_comprobante"),
                ComprobanteId = l.EnteroNulo("comprobante_id"), Vencimiento = l.FechaNula("vencimiento"),
                MedioPago = Enum.Parse<MedioPago>(l.Texto("medio_pago")), Aplicado = l.Numero("aplicado")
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
                c.Parameters.AddWithValue("@tipo_comprobante", e.TipoComprobante);
                c.Parameters.AddWithValue("@comprobante_id", (object?)e.ComprobanteId ?? DBNull.Value);
                c.Parameters.AddWithValue("@vencimiento", (object?)e.Vencimiento ?? DBNull.Value);
                c.Parameters.AddWithValue("@medio_pago", e.MedioPago.ToString());
                c.Parameters.AddWithValue("@aplicado", e.Aplicado);
            });

        Usuarios = new RepositorioSql<Usuario>(_conexion, Tx, "usuarios",
            new[] { "nombre_usuario", "nombre", "rol", "password_hash", "salt", "activo",
                "debe_cambiar_password", "ultimo_acceso", "intentos_fallidos", "bloqueado_hasta",
                "ultimo_intento_fallido" },
            l => new Usuario
            {
                Id = l.Entero("id"), NombreUsuario = l.Texto("nombre_usuario"), Nombre = l.Texto("nombre"),
                Rol = Enum.Parse<Rol>(l.Texto("rol")), PasswordHash = l.Texto("password_hash"), Salt = l.Texto("salt"),
                Activo = l.Booleano("activo"), DebeCambiarPassword = l.Booleano("debe_cambiar_password"),
                UltimoAcceso = l.FechaNula("ultimo_acceso"),
                IntentosFallidos = l.Entero("intentos_fallidos"),
                BloqueadoHasta = l.FechaNula("bloqueado_hasta"),
                UltimoIntentoFallido = l.FechaNula("ultimo_intento_fallido")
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
                c.Parameters.AddWithValue("@intentos_fallidos", e.IntentosFallidos);
                c.Parameters.AddWithValue("@bloqueado_hasta", (object?)e.BloqueadoHasta ?? DBNull.Value);
                c.Parameters.AddWithValue("@ultimo_intento_fallido", (object?)e.UltimoIntentoFallido ?? DBNull.Value);
            });

        Empresas = new RepositorioSql<Empresa>(_conexion, Tx, "empresas",
            new[] { "nombre", "activa" },
            l => new Empresa
            {
                Id = l.Entero("id"), Nombre = l.Texto("nombre"), Activa = l.Booleano("activa")
            },
            (c, e) =>
            {
                c.Parameters.AddWithValue("@nombre", e.Nombre);
                c.Parameters.AddWithValue("@activa", e.Activa);
            },
            porEmpresa: false);

        Empresa = new RepositorioSql<EmpresaConfig>(_conexion, Tx, "empresa_config",
            new[] { "nombre", "cuit", "direccion", "telefono", "email", "simbolo_moneda", "alicuota_iva",
                "punto_venta", "cuenta_ventas", "cuenta_compras", "cuenta_iva", "cuenta_caja",
                "dias_vencimiento", "electronico_activo", "electronico_modo_simulado",
                "certificado_path", "cuit_facturador", "modulos_activos" },
            l => new EmpresaConfig
            {
                Id = l.Entero("id"), Nombre = l.Texto("nombre"), Cuit = l.Texto("cuit"),
                Direccion = l.Texto("direccion"), Telefono = l.Texto("telefono"), Email = l.Texto("email"),
                SimboloMoneda = l.Texto("simbolo_moneda"), AlicuotaIva = l.Numero("alicuota_iva"),
                PuntoVenta = l.Entero("punto_venta"), CuentaVentas = l.Texto("cuenta_ventas"),
                CuentaCompras = l.Texto("cuenta_compras"), CuentaIva = l.Texto("cuenta_iva"),
                CuentaCaja = l.Texto("cuenta_caja"), DiasVencimiento = l.Entero("dias_vencimiento"),
                ElectronicoActivo = l.Booleano("electronico_activo"),
                ElectronicoModoSimulado = l.Booleano("electronico_modo_simulado"),
                CertificadoPath = l.Texto("certificado_path"), CuitFacturador = l.Texto("cuit_facturador"),
                ModulosActivos = l.Texto("modulos_activos")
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
                c.Parameters.AddWithValue("@punto_venta", e.PuntoVenta);
                c.Parameters.AddWithValue("@cuenta_ventas", e.CuentaVentas);
                c.Parameters.AddWithValue("@cuenta_compras", e.CuentaCompras);
                c.Parameters.AddWithValue("@cuenta_iva", e.CuentaIva);
                c.Parameters.AddWithValue("@cuenta_caja", e.CuentaCaja);
                c.Parameters.AddWithValue("@dias_vencimiento", e.DiasVencimiento);
                c.Parameters.AddWithValue("@electronico_activo", e.ElectronicoActivo);
                c.Parameters.AddWithValue("@electronico_modo_simulado", e.ElectronicoModoSimulado);
                c.Parameters.AddWithValue("@certificado_path", e.CertificadoPath);
                c.Parameters.AddWithValue("@cuit_facturador", e.CuitFacturador);
                c.Parameters.AddWithValue("@modulos_activos", e.ModulosActivos ?? string.Empty);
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

        ComprobantesFE = new RepositorioSql<ComprobanteElectronico>(_conexion, Tx, "comprobantes_fe",
            new[] { "tipo", "letra", "factura_id", "comprobante_origen_id", "punto_venta", "numero", "fecha",
                "documento_cliente", "cuit_cliente", "razon_social_cliente", "cuit_emisor", "importe", "total_iva",
                "cae", "cae_fch_vto", "qr", "estado", "motivo", "request_json", "response_json" },
            l => new ComprobanteElectronico
            {
                Id = l.Entero("id"), Tipo = Enum.Parse<TipoComprobanteFE>(l.Texto("tipo")),
                Letra = Enum.Parse<LetraComprobante>(l.Texto("letra")),
                FacturaId = l.EnteroNulo("factura_id"), ComprobanteOrigenId = l.EnteroNulo("comprobante_origen_id"),
                PuntoVenta = l.Entero("punto_venta"), Numero = long.Parse(l.Texto("numero")), Fecha = l.Fecha("fecha"),
                DocumentoCliente = l.Texto("documento_cliente"), CuitCliente = l.Texto("cuit_cliente"),
                RazonSocialCliente = l.Texto("razon_social_cliente"), CuitEmisor = l.Texto("cuit_emisor"),
                Importe = l.Numero("importe"),
                TotalIva = l.Numero("total_iva"), CAE = l.TextoNulo("cae"), CAEFchVto = l.FechaNula("cae_fch_vto"),
                QR = l.TextoNulo("qr"), Estado = Enum.Parse<EstadoElectronico>(l.Texto("estado")),
                Motivo = l.Texto("motivo"), RequestJson = l.Texto("request_json"), ResponseJson = l.Texto("response_json")
            },
            (c, e) =>
            {
                c.Parameters.AddWithValue("@tipo", e.Tipo.ToString());
                c.Parameters.AddWithValue("@letra", e.Letra.ToString());
                c.Parameters.AddWithValue("@factura_id", (object?)e.FacturaId ?? DBNull.Value);
                c.Parameters.AddWithValue("@comprobante_origen_id", (object?)e.ComprobanteOrigenId ?? DBNull.Value);
                c.Parameters.AddWithValue("@punto_venta", e.PuntoVenta);
                c.Parameters.AddWithValue("@numero", e.Numero.ToString());
                c.Parameters.AddWithValue("@fecha", e.Fecha);
                c.Parameters.AddWithValue("@documento_cliente", e.DocumentoCliente);
                c.Parameters.AddWithValue("@cuit_cliente", e.CuitCliente);
                c.Parameters.AddWithValue("@razon_social_cliente", e.RazonSocialCliente);
                c.Parameters.AddWithValue("@cuit_emisor", e.CuitEmisor);
                c.Parameters.AddWithValue("@importe", e.Importe);
                c.Parameters.AddWithValue("@total_iva", e.TotalIva);
                c.Parameters.AddWithValue("@cae", (object?)e.CAE ?? DBNull.Value);
                c.Parameters.AddWithValue("@cae_fch_vto", (object?)e.CAEFchVto ?? DBNull.Value);
                c.Parameters.AddWithValue("@qr", (object?)e.QR ?? DBNull.Value);
                c.Parameters.AddWithValue("@estado", e.Estado.ToString());
                c.Parameters.AddWithValue("@motivo", e.Motivo);
                c.Parameters.AddWithValue("@request_json", e.RequestJson);
                c.Parameters.AddWithValue("@response_json", e.ResponseJson);
            });

        Asientos = new RepositorioSql<Asiento>(_conexion, Tx, "asientos",
            new[] { "fecha", "numero", "concepto", "origen", "origen_id" },
            LeerAsiento, EscribirAsiento, SincronizarItemsAsiento, CargarItemsAsiento);

        AplicacionesCuenta = new RepositorioSql<AplicacionCuenta>(_conexion, Tx, "aplicaciones_cuenta",
            new[] { "movimiento_id", "tipo_comprobante", "comprobante_id", "monto", "fecha" },
            l => new AplicacionCuenta
            {
                Id = l.Entero("id"), MovimientoId = l.Entero("movimiento_id"),
                TipoComprobante = l.Texto("tipo_comprobante"), ComprobanteId = l.Entero("comprobante_id"),
                Monto = l.Numero("monto"), Fecha = l.Fecha("fecha")
            },
            (c, e) =>
            {
                c.Parameters.AddWithValue("@movimiento_id", e.MovimientoId);
                c.Parameters.AddWithValue("@tipo_comprobante", e.TipoComprobante);
                c.Parameters.AddWithValue("@comprobante_id", e.ComprobanteId);
                c.Parameters.AddWithValue("@monto", e.Monto);
                c.Parameters.AddWithValue("@fecha", e.Fecha);
            });

        Cajas = new RepositorioSql<Caja>(_conexion, Tx, "cajas",
            new[] { "nombre", "saldo", "activo" },
            l => new Caja { Id = l.Entero("id"), Nombre = l.Texto("nombre"), Saldo = l.Numero("saldo"), Activo = l.Booleano("activo") },
            (c, e) =>
            {
                c.Parameters.AddWithValue("@nombre", e.Nombre);
                c.Parameters.AddWithValue("@saldo", e.Saldo);
                c.Parameters.AddWithValue("@activo", e.Activo);
            });

        MovimientosCaja = new RepositorioSql<MovimientoCaja>(_conexion, Tx, "movimientos_caja",
            new[] { "caja_id", "fecha", "tipo", "monto", "medio", "concepto", "comprobante", "usuario_id" },
            l => new MovimientoCaja
            {
                Id = l.Entero("id"), CajaId = l.Entero("caja_id"), Fecha = l.Fecha("fecha"),
                Tipo = Enum.Parse<TipoMovimientoCaja>(l.Texto("tipo")), Monto = l.Numero("monto"),
                Medio = Enum.Parse<MedioPago>(l.Texto("medio")), Concepto = l.Texto("concepto"),
                Comprobante = l.Texto("comprobante"), UsuarioId = l.EnteroNulo("usuario_id")
            },
            (c, e) =>
            {
                c.Parameters.AddWithValue("@caja_id", e.CajaId);
                c.Parameters.AddWithValue("@fecha", e.Fecha);
                c.Parameters.AddWithValue("@tipo", e.Tipo.ToString());
                c.Parameters.AddWithValue("@monto", e.Monto);
                c.Parameters.AddWithValue("@medio", e.Medio.ToString());
                c.Parameters.AddWithValue("@concepto", e.Concepto);
                c.Parameters.AddWithValue("@comprobante", e.Comprobante);
                c.Parameters.AddWithValue("@usuario_id", (object?)e.UsuarioId ?? DBNull.Value);
            });

        ArqueosCaja = new RepositorioSql<ArqueoCaja>(_conexion, Tx, "arqueos_caja",
            new[] { "caja_id", "fecha", "saldo_sistema", "saldo_fisico", "diferencia", "observaciones", "usuario_id" },
            l => new ArqueoCaja
            {
                Id = l.Entero("id"), CajaId = l.Entero("caja_id"), Fecha = l.Fecha("fecha"),
                SaldoSistema = l.Numero("saldo_sistema"), SaldoFisico = l.Numero("saldo_fisico"),
                Diferencia = l.Numero("diferencia"), Observaciones = l.Texto("observaciones"),
                UsuarioId = l.EnteroNulo("usuario_id")
            },
            (c, e) =>
            {
                c.Parameters.AddWithValue("@caja_id", e.CajaId);
                c.Parameters.AddWithValue("@fecha", e.Fecha);
                c.Parameters.AddWithValue("@saldo_sistema", e.SaldoSistema);
                c.Parameters.AddWithValue("@saldo_fisico", e.SaldoFisico);
                c.Parameters.AddWithValue("@diferencia", e.Diferencia);
                c.Parameters.AddWithValue("@observaciones", e.Observaciones);
                c.Parameters.AddWithValue("@usuario_id", (object?)e.UsuarioId ?? DBNull.Value);
            });

        CuentasBancarias = new RepositorioSql<CuentaBancaria>(_conexion, Tx, "cuentas_bancarias",
            new[] { "nombre", "banco", "numero", "saldo", "activo" },
            l => new CuentaBancaria
            {
                Id = l.Entero("id"), Nombre = l.Texto("nombre"), Banco = l.Texto("banco"),
                Numero = l.Texto("numero"), Saldo = l.Numero("saldo"), Activo = l.Booleano("activo")
            },
            (c, e) =>
            {
                c.Parameters.AddWithValue("@nombre", e.Nombre);
                c.Parameters.AddWithValue("@banco", e.Banco);
                c.Parameters.AddWithValue("@numero", e.Numero);
                c.Parameters.AddWithValue("@saldo", e.Saldo);
                c.Parameters.AddWithValue("@activo", e.Activo);
            });

        Tarjetas = new RepositorioSql<Tarjeta>(_conexion, Tx, "tarjetas",
            new[] { "nombre", "marca", "medio", "saldo", "activo" },
            l => new Tarjeta
            {
                Id = l.Entero("id"), Nombre = l.Texto("nombre"), Marca = l.Texto("marca"),
                Medio = Enum.Parse<MedioPago>(l.Texto("medio")), Saldo = l.Numero("saldo"), Activo = l.Booleano("activo")
            },
            (c, e) =>
            {
                c.Parameters.AddWithValue("@nombre", e.Nombre);
                c.Parameters.AddWithValue("@marca", e.Marca);
                c.Parameters.AddWithValue("@medio", e.Medio.ToString());
                c.Parameters.AddWithValue("@saldo", e.Saldo);
                c.Parameters.AddWithValue("@activo", e.Activo);
            });

        Depositos = new RepositorioSql<Deposito>(_conexion, Tx, "depositos",
            new[] { "codigo", "nombre", "activo" },
            l => new Deposito
            {
                Id = l.Entero("id"), Codigo = l.Texto("codigo"), Nombre = l.Texto("nombre"), Activo = l.Booleano("activo")
            },
            (c, e) =>
            {
                c.Parameters.AddWithValue("@codigo", e.Codigo);
                c.Parameters.AddWithValue("@nombre", e.Nombre);
                c.Parameters.AddWithValue("@activo", e.Activo);
            });

        Lotes = new RepositorioSql<Lote>(_conexion, Tx, "lotes",
            new[] { "producto_id", "deposito_id", "codigo", "vencimiento", "cantidad", "costo" },
            l => new Lote
            {
                Id = l.Entero("id"), ProductoId = l.Entero("producto_id"), DepositoId = l.Entero("deposito_id"),
                Codigo = l.Texto("codigo"), Vencimiento = l.FechaNula("vencimiento"),
                Cantidad = l.Numero("cantidad"), Costo = l.Numero("costo")
            },
            (c, e) =>
            {
                c.Parameters.AddWithValue("@producto_id", e.ProductoId);
                c.Parameters.AddWithValue("@deposito_id", e.DepositoId);
                c.Parameters.AddWithValue("@codigo", e.Codigo);
                c.Parameters.AddWithValue("@vencimiento", (object?)e.Vencimiento ?? DBNull.Value);
                c.Parameters.AddWithValue("@cantidad", e.Cantidad);
                c.Parameters.AddWithValue("@costo", e.Costo);
            });

        Sucursales = new RepositorioSql<Sucursal>(_conexion, Tx, "sucursales",
            new[] { "codigo", "nombre", "activo", "ultima_sincronizacion" },
            l => new Sucursal
            {
                Id = l.Entero("id"), Codigo = l.Texto("codigo"), Nombre = l.Texto("nombre"),
                Activo = l.Booleano("activo"), UltimaSincronizacion = l.FechaNula("ultima_sincronizacion")
            },
            (c, e) =>
            {
                c.Parameters.AddWithValue("@codigo", e.Codigo);
                c.Parameters.AddWithValue("@nombre", e.Nombre);
                c.Parameters.AddWithValue("@activo", e.Activo);
                c.Parameters.AddWithValue("@ultima_sincronizacion", (object?)e.UltimaSincronizacion ?? DBNull.Value);
            });

        ConfiguracionesBackup = new RepositorioSql<ConfiguracionBackup>(_conexion, Tx, "configuraciones_backup",
            new[] { "activo", "frecuencia_horas", "destino", "retencion", "ultimo_backup", "ultimo_resultado" },
            l => new ConfiguracionBackup
            {
                Id = l.Entero("id"), Activo = l.Booleano("activo"), FrecuenciaHoras = l.Entero("frecuencia_horas"),
                Destino = l.Texto("destino"), Retencion = l.Entero("retencion"),
                UltimoBackup = l.FechaNula("ultimo_backup"), UltimoResultado = l.TextoNulo("ultimo_resultado")
            },
            (c, e) =>
            {
                c.Parameters.AddWithValue("@activo", e.Activo);
                c.Parameters.AddWithValue("@frecuencia_horas", e.FrecuenciaHoras);
                c.Parameters.AddWithValue("@destino", e.Destino);
                c.Parameters.AddWithValue("@retencion", e.Retencion);
                c.Parameters.AddWithValue("@ultimo_backup", (object?)e.UltimoBackup ?? DBNull.Value);
                c.Parameters.AddWithValue("@ultimo_resultado", (object?)e.UltimoResultado ?? DBNull.Value);
            });

        ReportesGuardados = new RepositorioSql<ReporteGuardado>(_conexion, Tx, "reportes_guardados",
            new[] { "nombre", "modulo", "filtros_json", "usuario_id", "creado" },
            l => new ReporteGuardado
            {
                Id = l.Entero("id"), Nombre = l.Texto("nombre"), Modulo = Enum.Parse<Modulo>(l.Texto("modulo")),
                FiltrosJson = l.Texto("filtros_json"), UsuarioId = l.EnteroNulo("usuario_id"), Creado = l.Fecha("creado")
            },
            (c, e) =>
            {
                c.Parameters.AddWithValue("@nombre", e.Nombre);
                c.Parameters.AddWithValue("@modulo", e.Modulo.ToString());
                c.Parameters.AddWithValue("@filtros_json", e.FiltrosJson);
                c.Parameters.AddWithValue("@usuario_id", (object?)e.UsuarioId ?? DBNull.Value);
                c.Parameters.AddWithValue("@creado", e.Creado);
            });
    }

    public IRepository<Cliente> Clientes { get; }
    public IRepository<Proveedor> Proveedores { get; }
    public IRepository<Producto> Productos { get; }
    public IRepository<Factura> Facturas { get; }
    public IRepository<DocumentoComercial> Documentos { get; }
    public IRepository<Compra> Compras { get; }
    public IRepository<MovimientoStock> MovimientosStock { get; }
    public IRepository<MovimientoCuenta> MovimientosCuenta { get; }
    public IRepository<Usuario> Usuarios { get; }
    public IRepository<Empresa> Empresas { get; }
    public IRepository<EmpresaConfig> Empresa { get; }
    public IRepository<Auditoria> Auditoria { get; }
    public IRepository<ComprobanteElectronico> ComprobantesFE { get; }
    public IRepository<Asiento> Asientos { get; }
    public IRepository<AplicacionCuenta> AplicacionesCuenta { get; }
    public IRepository<Caja> Cajas { get; }
    public IRepository<MovimientoCaja> MovimientosCaja { get; }
    public IRepository<ArqueoCaja> ArqueosCaja { get; }
    public IRepository<CuentaBancaria> CuentasBancarias { get; }
    public IRepository<Tarjeta> Tarjetas { get; }
    public IRepository<Deposito> Depositos { get; }
    public IRepository<Lote> Lotes { get; }
    public IRepository<Sucursal> Sucursales { get; }
    public IRepository<ConfiguracionBackup> ConfiguracionesBackup { get; }
    public IRepository<ReporteGuardado> ReportesGuardados { get; }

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
        // Idempotente: si GuardarCambios ya cometió/rollbackó, Npgsql devuelve
        // Connection == null y un Rollback() lanzaría InvalidOperationException,
        // enmascarando el error original (P-11).
        try
        {
            if (_transaccion.Connection is not null) _transaccion.Rollback();
        }
        catch (Exception)
        {
            // El error que originó el descarte es más importante que este.
        }
        finally
        {
            try { _transaccion.Dispose(); } catch (Exception) { }
            _transaccion = _conexion.BeginTransaction();
        }
    }

    public void Dispose()
    {
        if (_dispuesto) return;
        _dispuesto = true;
        try { if (_transaccion.Connection is not null) _transaccion.Rollback(); } catch (Exception) { }
        try { _transaccion.Dispose(); } catch (Exception) { }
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
            FormaPago = l.Texto("forma_pago"), Observaciones = l.Texto("observaciones"),
            Vencimiento = l.FechaNula("vencimiento"),
            Letra = Enum.Parse<LetraComprobante>(l.Texto("letra")),
            CondicionPago = l.Texto("condicion_pago"),
            MedioPago = Enum.Parse<MedioPago>(l.Texto("medio_pago")),
            Electronico = Enum.Parse<EstadoElectronico>(l.Texto("electronico"))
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
        c.Parameters.AddWithValue("@vencimiento", (object?)e.Vencimiento ?? DBNull.Value);
        c.Parameters.AddWithValue("@letra", e.Letra.ToString());
        c.Parameters.AddWithValue("@condicion_pago", e.CondicionPago);
        c.Parameters.AddWithValue("@medio_pago", e.MedioPago.ToString());
        c.Parameters.AddWithValue("@electronico", e.Electronico.ToString());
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
            Estado = Enum.Parse<EstadoComprobante>(l.Texto("estado")), Observaciones = l.Texto("observaciones"),
            Vencimiento = l.FechaNula("vencimiento"), MedioPago = Enum.Parse<MedioPago>(l.Texto("medio_pago"))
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
        c.Parameters.AddWithValue("@vencimiento", (object?)e.Vencimiento ?? DBNull.Value);
        c.Parameters.AddWithValue("@medio_pago", e.MedioPago.ToString());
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

    private static Asiento LeerAsiento(NpgsqlDataReader l) => new()
    {
        Id = l.Entero("id"), Fecha = l.Fecha("fecha"), Numero = l.Texto("numero"),
        Concepto = l.Texto("concepto"), Origen = l.Texto("origen"), OrigenId = l.Entero("origen_id")
    };

    private static void EscribirAsiento(NpgsqlCommand c, Asiento e)
    {
        c.Parameters.AddWithValue("@fecha", e.Fecha);
        c.Parameters.AddWithValue("@numero", e.Numero);
        c.Parameters.AddWithValue("@concepto", e.Concepto);
        c.Parameters.AddWithValue("@origen", e.Origen);
        c.Parameters.AddWithValue("@origen_id", e.OrigenId);
    }

    private static void CargarItemsAsiento(NpgsqlConnection c, NpgsqlTransaction t, Asiento asiento)
    {
        using var cmd = new NpgsqlCommand("SELECT * FROM public.asiento_items WHERE asiento_id=@id ORDER BY id", c, t);
        cmd.Parameters.AddWithValue("@id", asiento.Id);
        using var items = cmd.ExecuteReader();
        while (items.Read())
            asiento.Items.Add(new AsientoItem
            {
                Id = items.Entero("id"), AsientoId = asiento.Id, Cuenta = items.Texto("cuenta"),
                Debito = items.Numero("debito"), Credito = items.Numero("credito")
            });
    }

    private static void SincronizarItemsAsiento(NpgsqlConnection c, NpgsqlTransaction t, Asiento e)
    {
        using (var borrar = new NpgsqlCommand("DELETE FROM public.asiento_items WHERE asiento_id=@id", c, t))
        {
            borrar.Parameters.AddWithValue("@id", e.Id);
            borrar.ExecuteNonQuery();
        }
        foreach (var item in e.Items)
        {
            item.AsientoId = e.Id;
            using var insertar = new NpgsqlCommand(
                "INSERT INTO public.asiento_items(asiento_id, cuenta, debito, credito) " +
                "VALUES(@asiento_id,@cuenta,@debito,@credito) RETURNING id", c, t);
            insertar.Parameters.AddWithValue("@asiento_id", e.Id);
            insertar.Parameters.AddWithValue("@cuenta", item.Cuenta);
            insertar.Parameters.AddWithValue("@debito", item.Debito);
            insertar.Parameters.AddWithValue("@credito", item.Credito);
            item.Id = Convert.ToInt32(insertar.ExecuteScalar());
        }
    }
}

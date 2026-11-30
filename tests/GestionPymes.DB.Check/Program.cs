using GestionPymes.Application.Abstractions;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain;
using GestionPymes.Domain.Common;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;
using GestionPymes.Infrastructure.Persistencia;
using GestionPymes.Infrastructure.Seguridad;
using GestionPymes.Infrastructure.Tiempo;
using Npgsql;

string cadena = Environment.GetEnvironmentVariable("GESTIONPYMES_DB")
    ?? throw new InvalidOperationException("Definir GESTIONPYMES_DB con la cadena de conexión de prueba.");

int fallos = 0;
void Verificar(string nombre, bool condicion)
{
    Console.WriteLine((condicion ? "PASS  " : "FAIL  ") + nombre);
    if (!condicion) fallos++;
}

try
{
    var aplicadas = MigradorEsquema.Aplicar(cadena);
    Verificar("Migraciones iniciales disponibles", aplicadas.Count <= 12);

    aplicadas = MigradorEsquema.Aplicar(cadena);
    Verificar("Migraciones idempotentes", aplicadas.Count == 0);

    using (var conexion = new NpgsqlConnection(cadena))
    {
        conexion.Open();
        using var mile = new NpgsqlCommand(
            "SELECT COUNT(*) FROM public.schema_migrations WHERE nombre='002_v3.sql'", conexion);
        Verificar("Migración v3 registrada", Convert.ToInt32(mile.ExecuteScalar()) == 1);

        using var integridad = new NpgsqlCommand(
            "SELECT COUNT(*) FROM public.schema_migrations WHERE nombre='003_integridad.sql'", conexion);
        Verificar("Migración de integridad registrada", Convert.ToInt32(integridad.ExecuteScalar()) == 1);

        using var lockout = new NpgsqlCommand(
            "SELECT COUNT(*) FROM public.schema_migrations WHERE nombre='004_lockout.sql'", conexion);
        Verificar("Migración de bloqueo registrada", Convert.ToInt32(lockout.ExecuteScalar()) == 1);

        using var balance = new NpgsqlCommand(
            "SELECT COUNT(*) FROM public.schema_migrations WHERE nombre='005_balance.sql'", conexion);
        Verificar("Migración de balance registrada", Convert.ToInt32(balance.ExecuteScalar()) == 1);

        using var disparador = new NpgsqlCommand(
            "SELECT COUNT(*) FROM pg_trigger WHERE tgname='trg_verificar_balance_asiento' " +
            "AND tgrelid='public.asiento_items'::regclass AND NOT tgisinternal", conexion);
        Verificar("Trigger de balance en asiento_items", Convert.ToInt32(disparador.ExecuteScalar()) == 1);

        using var endurecimiento = new NpgsqlCommand(
            "SELECT COUNT(*) FROM public.schema_migrations WHERE nombre='006_endurecimiento.sql'", conexion);
        Verificar("Migración de endurecimiento registrada", Convert.ToInt32(endurecimiento.ExecuteScalar()) == 1);

        using var inmutable = new NpgsqlCommand(
            "SELECT COUNT(*) FROM public.schema_migrations WHERE nombre='007_auditoria_inmutable.sql'", conexion);
        Verificar("Migración de auditoría inmutable registrada", Convert.ToInt32(inmutable.ExecuteScalar()) == 1);

        using var triggersAuditoria = new NpgsqlCommand(
            "SELECT COUNT(*) FROM pg_trigger WHERE tgname=ANY(@nombres) " +
            "AND tgrelid='public.auditoria'::regclass AND NOT tgisinternal", conexion);
        triggersAuditoria.Parameters.AddWithValue("@nombres", new[]
        {
            "trg_auditoria_no_update", "trg_auditoria_no_delete"
        });
        Verificar("Triggers de auditoría inmutable", Convert.ToInt32(triggersAuditoria.ExecuteScalar()) == 2);

        using var moduloActivos = new NpgsqlCommand(
            "SELECT COUNT(*) FROM information_schema.columns WHERE table_schema='public' " +
            "AND table_name='empresa_config' AND column_name='modulos_activos'", conexion);
        Verificar("Columna de módulos activos", Convert.ToInt32(moduloActivos.ExecuteScalar()) == 1);

        using var multiempresa = new NpgsqlCommand(
            "SELECT COUNT(*) FROM public.schema_migrations WHERE nombre='009_multiempresa.sql'", conexion);
        Verificar("Migración de multiempresa registrada", Convert.ToInt32(multiempresa.ExecuteScalar()) == 1);

        using var secuencia = new NpgsqlCommand(
            "SELECT COUNT(*) FROM public.schema_migrations WHERE nombre='010_empresas_secuencia.sql'", conexion);
        Verificar("Migración de secuencia de empresas registrada", Convert.ToInt32(secuencia.ExecuteScalar()) == 1);

        using var ola1 = new NpgsqlCommand(
            "SELECT COUNT(*) FROM public.schema_migrations WHERE nombre='011_facturacion_ola1.sql'", conexion);
        Verificar("Migración de facturación Ola 1 registrada", Convert.ToInt32(ola1.ExecuteScalar()) == 1);

        using var columnasFacturacion = new NpgsqlCommand(
            "SELECT COUNT(*) FROM information_schema.columns WHERE table_schema='public' "
            + "AND ((table_name='facturas' AND column_name IN ('letra','condicion_pago')) "
            + "OR (table_name='comprobantes_fe' AND column_name='letra'))", conexion);
        Verificar("Columnas de letra y condición de pago", Convert.ToInt32(columnasFacturacion.ExecuteScalar()) == 3);

        using var ola1Documentos = new NpgsqlCommand(
            "SELECT COUNT(*) FROM public.schema_migrations WHERE nombre='012_documentos_comerciales.sql'", conexion);
        Verificar("Migración de documentos comerciales registrada",
            Convert.ToInt32(ola1Documentos.ExecuteScalar()) == 1);

        using var columnasDocumentos = new NpgsqlCommand(
            "SELECT COUNT(*) FROM information_schema.columns WHERE table_schema='public' "
            + "AND table_name='documentos_comerciales' AND column_name=ANY(@columnas)", conexion);
        columnasDocumentos.Parameters.AddWithValue("@columnas", new[]
        {
            "tipo", "numero", "estado", "origen_id", "factura_id", "items_json", "empresa_id"
        });
        Verificar("Columnas del ciclo de ventas", Convert.ToInt32(columnasDocumentos.ExecuteScalar()) == 7);

        using var empresas = new NpgsqlCommand(
            "SELECT COUNT(*) FROM information_schema.columns WHERE table_schema='public' " +
            "AND column_name='empresa_id' AND table_name=ANY(@tablas)", conexion);
        empresas.Parameters.AddWithValue("@tablas", new[]
        {
            "clientes", "proveedores", "productos", "facturas", "compras", "movimientos_stock",
            "movimientos_cuenta", "usuarios", "empresa_config", "auditoria", "comprobantes_fe",
            "asientos", "aplicaciones_cuenta", "cajas", "movimientos_caja", "arqueos_caja",
            "cuentas_bancarias", "tarjetas", "depositos", "lotes", "sucursales",
            "configuraciones_backup", "reportes_guardados", "documentos_comerciales"
        });
        Verificar("Partición por empresa en las 24 tablas", Convert.ToInt32(empresas.ExecuteScalar()) == 24);

        using var fkEmpresa = new NpgsqlCommand(
            "SELECT COUNT(*) FROM pg_constraint WHERE conname=ANY(@nombres)", conexion);
        fkEmpresa.Parameters.AddWithValue("@nombres", new[]
        {
            "fk_clientes_empresa", "fk_facturas_empresa", "fk_auditoria_empresa"
        });
        Verificar("FK de empresa en tablas núcleo", Convert.ToInt32(fkEmpresa.ExecuteScalar()) == 3);

        using var indicesNormalizados = new NpgsqlCommand(
            "SELECT COUNT(*) FROM pg_indexes WHERE schemaname='public' AND indexname=ANY(@nombres)", conexion);
        indicesNormalizados.Parameters.AddWithValue("@nombres", new[]
        {
            "ux_clientes_documento", "ux_proveedores_documento", "ux_productos_codigo",
            "ux_usuarios_nombre", "ux_depositos_codigo"
        });
        Verificar("Índices de identidad normalizada", Convert.ToInt32(indicesNormalizados.ExecuteScalar()) == 5);

        using var foreignKeys = new NpgsqlCommand(
            "SELECT COUNT(*) FROM pg_constraint WHERE conname=ANY(@nombres)", conexion);
        foreignKeys.Parameters.AddWithValue("@nombres", new[]
        {
            "fk_movimientos_stock_deposito", "fk_movimientos_stock_lote"
        });
        Verificar("FKs de depósito y lote en stock", Convert.ToInt32(foreignKeys.ExecuteScalar()) == 2);

        using var columnasLockout = new NpgsqlCommand(
            "SELECT COUNT(*) FROM information_schema.columns WHERE table_schema='public' " +
            "AND table_name='usuarios' AND column_name=ANY(@nombres)", conexion);
        columnasLockout.Parameters.AddWithValue("@nombres", new[]
        {
            "intentos_fallidos", "bloqueado_hasta", "ultimo_intento_fallido"
        });
        Verificar("Columnas de bloqueo en usuarios", Convert.ToInt32(columnasLockout.ExecuteScalar()) == 3);

        using var indice = new NpgsqlCommand(
            "SELECT COUNT(*) FROM pg_indexes WHERE schemaname='public' AND indexname='ux_asientos_origen'", conexion);
        Verificar("Índice único de asientos por origen", Convert.ToInt32(indice.ExecuteScalar()) == 1);

        using var tablas = new NpgsqlCommand(
            "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='public' AND table_name=ANY(@nombres)", conexion);
        tablas.Parameters.AddWithValue("@nombres", new[]
        {
            "comprobantes_fe", "asientos", "asiento_items", "aplicaciones_cuenta", "cajas",
            "movimientos_caja", "arqueos_caja", "cuentas_bancarias", "tarjetas", "depositos",
            "lotes", "sucursales", "configuraciones_backup", "reportes_guardados"
        });
        Verificar("Tablas v3 creadas", Convert.ToInt32(tablas.ExecuteScalar()) == 14);

        using var columnas = new NpgsqlCommand(
            "SELECT COUNT(*) FROM information_schema.columns WHERE table_schema='public' " +
            "AND table_name='facturas' AND column_name=ANY(@nombres)", conexion);
        columnas.Parameters.AddWithValue("@nombres", new[] { "vencimiento", "medio_pago", "electronico" });
        Verificar("Columnas v3 en facturas", Convert.ToInt32(columnas.ExecuteScalar()) == 3);

        using var semilla = new NpgsqlCommand(
            "SELECT (SELECT COUNT(*) FROM public.depositos) + (SELECT COUNT(*) FROM public.cajas)", conexion);
        Verificar("Seed de depósito y caja principal", Convert.ToInt32(semilla.ExecuteScalar()) >= 2);

        // AUD-02: se inserta una fila de prueba dentro de una transacción que
        // siempre se revierte; ningún registro real se modifica ni se borra.
        bool auditoriaInmutable = false;
        using (var transaccion = conexion.BeginTransaction())
        {
            try
            {
                using var insertar = new NpgsqlCommand(
                    "INSERT INTO public.auditoria(fecha,usuario_nombre,modulo,accion,entidad,entidad_id,detalle) " +
                    "VALUES(now(),'QA','Clientes','Leer','CheckAuditoria',0,'Prueba') RETURNING id",
                    conexion, transaccion);
                int id = Convert.ToInt32(insertar.ExecuteScalar()!);
                using var borrar = new NpgsqlCommand("DELETE FROM public.auditoria WHERE id=@id", conexion, transaccion);
                borrar.Parameters.AddWithValue("@id", id);
                borrar.ExecuteNonQuery();
            }
            catch (PostgresException ex) when (ex.SqlState == "P0001") { auditoriaInmutable = true; }
            finally { try { transaccion.Rollback(); } catch (InvalidOperationException) { } }
        }
        Verificar("Auditoría inmutable en PostgreSQL", auditoriaInmutable);

        // MULTI-01: empresa efímera creada y borrada dentro de una transacción
        // revertida. Dos empresas pueden repetir documento sin colisión.
        bool aislamiento = false;
        using (var transaccion = conexion.BeginTransaction())
        {
            try
            {
                string nombre = "Check-" + Guid.NewGuid().ToString("N")[..8];
                using var crearEmpresa = new NpgsqlCommand(
                    "INSERT INTO public.empresas(nombre) VALUES(@nombre) RETURNING id", conexion, transaccion);
                crearEmpresa.Parameters.AddWithValue("@nombre", nombre);
                int idEmpresa = Convert.ToInt32(crearEmpresa.ExecuteScalar()!);

                using var crearCliente = new NpgsqlCommand(
                    "INSERT INTO public.clientes(razon_social,documento,empresa_id) " +
                    "VALUES('Otra empresa','DOC-COMPARTIDO',@empresa)", conexion, transaccion);
                crearCliente.Parameters.AddWithValue("@empresa", idEmpresa);
                crearCliente.ExecuteNonQuery();

                using var contar = new NpgsqlCommand(
                    "SELECT COUNT(*) FROM public.clientes WHERE documento='DOC-COMPARTIDO' " +
                    "AND empresa_id=@empresa", conexion, transaccion);
                contar.Parameters.AddWithValue("@empresa", idEmpresa);
                aislamiento = Convert.ToInt32(contar.ExecuteScalar()) == 1
                    && idEmpresa != ContextoEmpresa.Principal;
            }
            finally { try { transaccion.Rollback(); } catch (InvalidOperationException) { } }
        }
        Verificar("Aislamiento de empresas en PostgreSQL", aislamiento);
    }

    string checksumOriginal;
    using (var conexion = new NpgsqlConnection(cadena))
    {
        conexion.Open();
        using var leer = new NpgsqlCommand(
            "SELECT checksum FROM public.schema_migrations WHERE nombre='001_inicial.sql'", conexion);
        checksumOriginal = (string)leer.ExecuteScalar()!;
        using var cambiar = new NpgsqlCommand(
            "UPDATE public.schema_migrations SET checksum='ALTERADO' WHERE nombre='001_inicial.sql'", conexion);
        cambiar.ExecuteNonQuery();
    }
    bool rechazo = false;
    try { MigradorEsquema.Aplicar(cadena); }
    catch (InvalidOperationException ex) { rechazo = ex.Message.Contains("cambió", StringComparison.OrdinalIgnoreCase); }
    finally
    {
        // P-17: restaurar siempre, incluso si la verificación lanza otra excepción.
        using var conexion = new NpgsqlConnection(cadena);
        conexion.Open();
        using var restaurar = new NpgsqlCommand(
            "UPDATE public.schema_migrations SET checksum=@checksum WHERE nombre='001_inicial.sql'", conexion);
        restaurar.Parameters.AddWithValue("@checksum", checksumOriginal);
        restaurar.ExecuteNonQuery();
    }
    Verificar("Checksum rechaza migraciones modificadas", rechazo);

    // ARQ-01: el índice único rechaza un segundo asiento del mismo comprobante.
    string sufijo = Guid.NewGuid().ToString("N")[..8];
    using (var conexion = new NpgsqlConnection(cadena))
    {
        conexion.Open();
        using var primero = new NpgsqlCommand(
            "INSERT INTO public.asientos(fecha,numero,origen,origen_id) VALUES(CURRENT_DATE,@n,'Check',999999)", conexion);
        primero.Parameters.AddWithValue("@n", "CHK-" + sufijo);
        primero.ExecuteNonQuery();
        using var limpiar = new NpgsqlCommand(
            "DELETE FROM public.asientos WHERE origen='Check' AND origen_id=999999", conexion);
        bool duplicadoRechazado = false;
        try
        {
            using var segundo = new NpgsqlCommand(
                "INSERT INTO public.asientos(fecha,numero,origen,origen_id) VALUES(CURRENT_DATE,@n,'Check',999999)", conexion);
            segundo.Parameters.AddWithValue("@n", "CHK2-" + sufijo);
            segundo.ExecuteNonQuery();
        }
        catch (PostgresException ex) when (ex.SqlState == "23505") { duplicadoRechazado = true; }
        finally { limpiar.ExecuteNonQuery(); }
        Verificar("Asiento duplicado rechazado por índice único", duplicadoRechazado);
    }

    // ARQ-06: el trigger diferido acepta asientos balanceados y rechaza los que no lo están.
    bool balanceAceptado = false;
    using (var conexion = new NpgsqlConnection(cadena))
    {
        conexion.Open();
        using var transaccion = conexion.BeginTransaction();
        try
        {
            using var asiento = new NpgsqlCommand(
                "INSERT INTO public.asientos(fecha,numero,origen,origen_id) " +
                "VALUES(CURRENT_DATE,@n,'CheckBalance',999998) RETURNING id", conexion, transaccion);
            asiento.Parameters.AddWithValue("@n", "BAL-" + sufijo);
            int id = Convert.ToInt32(asiento.ExecuteScalar()!);
            foreach (var (debito, credito) in new[] { (100m, 0m), (0m, 100m) })
            {
                using var item = new NpgsqlCommand(
                    "INSERT INTO public.asiento_items(asiento_id,cuenta,debito,credito) " +
                    "VALUES(@id,'Prueba',@d,@c)", conexion, transaccion);
                item.Parameters.AddWithValue("@id", id);
                item.Parameters.AddWithValue("@d", debito);
                item.Parameters.AddWithValue("@c", credito);
                item.ExecuteNonQuery();
            }
            transaccion.Commit();
            balanceAceptado = true;
        }
        catch (Exception) { try { transaccion.Rollback(); } catch (InvalidOperationException) { } }
    }
    Verificar("Asiento balanceado aceptado por PostgreSQL", balanceAceptado);

    bool balanceRechazado = false;
    using (var conexion = new NpgsqlConnection(cadena))
    {
        conexion.Open();
        using var transaccion = conexion.BeginTransaction();
        try
        {
            using var asiento = new NpgsqlCommand(
                "INSERT INTO public.asientos(fecha,numero,origen,origen_id) " +
                "VALUES(CURRENT_DATE,@n,'CheckBalance',999997) RETURNING id", conexion, transaccion);
            asiento.Parameters.AddWithValue("@n", "DESBAL-" + sufijo);
            int id = Convert.ToInt32(asiento.ExecuteScalar()!);
            using var item = new NpgsqlCommand(
                "INSERT INTO public.asiento_items(asiento_id,cuenta,debito,credito) " +
                "VALUES(@id,'Prueba',100,0)", conexion, transaccion);
            item.Parameters.AddWithValue("@id", id);
            item.ExecuteNonQuery();
            transaccion.Commit();
        }
        catch (PostgresException ex) when (ex.SqlState == "P0001") { balanceRechazado = true; }
        finally { try { transaccion.Rollback(); } catch (InvalidOperationException) { } }
    }
    Verificar("Asiento desbalanceado rechazado por PostgreSQL", balanceRechazado);

    using (var conexion = new NpgsqlConnection(cadena))
    {
        conexion.Open();
        using var limpiar = new NpgsqlCommand(
            "DELETE FROM public.asientos WHERE origen='CheckBalance'", conexion);
        limpiar.ExecuteNonQuery();
    }

    // P-14: "COD" y " COD " deben ser el mismo producto.
    string codigoNormalizado = "NORM-" + Guid.NewGuid().ToString("N")[..8];
    bool duplicadoNormalizadoRechazado = false;
    using (var conexion = new NpgsqlConnection(cadena))
    {
        conexion.Open();
        using var crear = new NpgsqlCommand(
            "INSERT INTO public.productos(codigo,nombre,precio_venta,alicuota_iva) " +
            "VALUES(@codigo,'Normalización',100,21)", conexion);
        crear.Parameters.AddWithValue("@codigo", codigoNormalizado);
        crear.ExecuteNonQuery();
        try
        {
            using var duplicado = new NpgsqlCommand(
                "INSERT INTO public.productos(codigo,nombre,precio_venta,alicuota_iva) " +
                "VALUES(@codigo,'Normalización 2',100,21)", conexion);
            duplicado.Parameters.AddWithValue("@codigo", " " + codigoNormalizado + " ");
            duplicado.ExecuteNonQuery();
        }
        catch (PostgresException ex) when (ex.SqlState == "23505") { duplicadoNormalizadoRechazado = true; }
        finally
        {
            using var limpiar = new NpgsqlCommand(
                "DELETE FROM public.productos WHERE btrim(codigo)=@codigo", conexion);
            limpiar.Parameters.AddWithValue("@codigo", codigoNormalizado);
            limpiar.ExecuteNonQuery();
        }
    }
    Verificar("Identidad normalizada rechaza espacios", duplicadoNormalizadoRechazado);

    // SEC-01: renombrar el administrador no debe hacer reaparecer 'admin'.
    string renombrado = "admin_qa_" + sufijo;
    using (var conexion = new NpgsqlConnection(cadena))
    {
        conexion.Open();
        using var cambiar = new NpgsqlCommand(
            "UPDATE public.usuarios SET nombre_usuario=@nuevo WHERE lower(nombre_usuario)='admin'", conexion);
        cambiar.Parameters.AddWithValue("@nuevo", renombrado);
        cambiar.ExecuteNonQuery();
    }
    try
    {
        MigradorEsquema.Aplicar(cadena);
        using var conexion = new NpgsqlConnection(cadena);
        conexion.Open();
        using var contar = new NpgsqlCommand(
            "SELECT COUNT(*) FROM public.usuarios WHERE lower(nombre_usuario)='admin'", conexion);
        Verificar("Seed no reinserta admin renombrado", Convert.ToInt32(contar.ExecuteScalar()) == 0);
    }
    finally
    {
        using var conexion = new NpgsqlConnection(cadena);
        conexion.Open();
        using var devolver = new NpgsqlCommand(
            "UPDATE public.usuarios SET nombre_usuario='admin' WHERE nombre_usuario=@nuevo", conexion);
        devolver.Parameters.AddWithValue("@nuevo", renombrado);
        devolver.ExecuteNonQuery();
    }

    using var uow = new PostgresUnitOfWork(cadena);
    var sesion = new SesionActual();
    IClock reloj = new RelojSistema();
    IPasswordHasher hasher = new PasswordHasher();
    var app = new ServiciosAppAdapter(uow, sesion, reloj, hasher);

    var paginaProductos = uow.Productos.ListarPaginado(1, 5);
    Verificar("Paginación en servidor PostgreSQL",
        paginaProductos.Items.Count <= 5
        && paginaProductos.Total == uow.Productos.Listar().Count
        && paginaProductos.NumeroPagina == 1);

    // Dejar la cuenta inicial en su estado conocido para que el check sea repetible.
    var (saltSemilla, hashSemilla) = hasher.Crear("Admin1234!");
    using (var conexion = new NpgsqlConnection(cadena))
    {
        conexion.Open();
        using var reiniciar = new NpgsqlCommand(
            "UPDATE public.usuarios SET password_hash=@hash, salt=@salt, " +
            "debe_cambiar_password=TRUE, activo=TRUE WHERE lower(nombre_usuario)='admin'", conexion);
        reiniciar.Parameters.AddWithValue("@hash", hashSemilla);
        reiniciar.Parameters.AddWithValue("@salt", saltSemilla);
        reiniciar.ExecuteNonQuery();
    }

    var admin = uow.Usuarios.Listar().FirstOrDefault(u => u.NombreUsuario == "admin");
    Verificar("Seed idempotente del administrador", admin != null && admin.DebeCambiarPassword);
    if (admin == null) throw new InvalidOperationException("No se sembró el administrador.");
    sesion.Iniciar(admin);
    var cambioClave = app.Usuarios.CambiarMiPassword("Admin1234!", "Check1234!", "Check1234!");
    Verificar("Cambio de clave temporal desbloquea servicios", cambioClave.Exito);
    if (!cambioClave.Exito) throw new InvalidOperationException(cambioClave.Error);

    var cliente = new Cliente { RazonSocial = "Cliente BD Check " + Guid.NewGuid().ToString("N")[..6], Documento = "BD-" + Guid.NewGuid().ToString("N")[..8] };
    Verificar("Alta de cliente en PostgreSQL", app.Clientes.Guardar(cliente) && cliente.Id > 0);

    var producto = new Producto { Codigo = "BD-" + Guid.NewGuid().ToString("N")[..8], Nombre = "Producto BD Check", PrecioVenta = 100m, AlicuotaIva = 21m, Stock = 5m };
    Verificar("Alta de producto con stock inicial", app.Productos.Guardar(producto) && producto.Id > 0);
    Verificar("Stock inicial registrado", uow.Productos.Obtener(producto.Id)!.Stock == 5m);

    var factura = new Factura { ClienteId = cliente.Id, Fecha = reloj.Hoy, FormaPago = "Efectivo" };
    factura.Items.Add(new FacturaItem { ProductoId = producto.Id, Cantidad = 2m, PrecioUnitario = 100m, AlicuotaIva = 21m });
    Verificar("Factura con items e IVA en PostgreSQL", app.Facturas.Crear(factura, cliente.RazonSocial) && factura.Total == 242m);
    Verificar("Stock descontado en PostgreSQL", uow.Productos.Obtener(producto.Id)!.Stock == 3m);

    uow.BloquearNumeracion("prueba");
    uow.Clientes.Agregar(new Cliente { RazonSocial = "Temporal rollback" });
    uow.DescartarCambios();
    Verificar("DescartarCambios revierte la transacción",
        !uow.Clientes.Listar().Any(c => c.RazonSocial == "Temporal rollback"));

    Verificar("Auditoria persistida", uow.Auditoria.Listar().Any(a => a.Entidad == "Factura"));
    Verificar("Numeración consecutiva", factura.Numero.StartsWith(reloj.Hoy.Year + "-", StringComparison.Ordinal));

    string? bin = Environment.GetEnvironmentVariable("GESTIONPYMES_PG_BIN");
    if (!string.IsNullOrWhiteSpace(bin))
    {
        // pg_restore --clean necesita locks exclusivos: primero cerramos la conexión.
        uow.Dispose();
        var respaldador = new GestionPymes.Infrastructure.Backup.RespaldadorPostgres(cadena, bin);
        string archivo = respaldador.Crear(Path.Combine(Path.GetTempPath(), "gp-check-" + Guid.NewGuid().ToString("N") + ".dump"));
        Verificar("pg_dump crea un respaldo válido", new FileInfo(archivo).Length > 0);
        try
        {
            respaldador.Restaurar(archivo);
            using var despues = new PostgresUnitOfWork(cadena);
            Verificar("pg_restore recupera los datos",
                despues.Clientes.Listar().Any(c => c.Id == cliente.Id) &&
                despues.Facturas.Listar().Any(f => f.Id == factura.Id));
        }
        finally { try { File.Delete(archivo); } catch (IOException) { } }
    }

    // P-18: dejar la base de prueba como estaba; el backup ya validó los IDs.
    uow.Dispose();
    using (var conexion = new NpgsqlConnection(cadena))
    {
        conexion.Open();
        using var limpieza = conexion.BeginTransaction();
        void Borrar(string sql, int id)
        {
            using var comando = new NpgsqlCommand(sql, conexion, limpieza);
            comando.Parameters.AddWithValue("@id", id);
            comando.ExecuteNonQuery();
        }
        Borrar("DELETE FROM public.movimientos_cuenta WHERE tipo='Cliente' AND entidad_id=@id", cliente.Id);
        Borrar("DELETE FROM public.comprobantes_fe WHERE factura_id=@id", factura.Id);
        Borrar("DELETE FROM public.facturas WHERE id=@id", factura.Id);
        Borrar("DELETE FROM public.movimientos_stock WHERE producto_id=@id", producto.Id);
        Borrar("DELETE FROM public.lotes WHERE producto_id=@id", producto.Id);
        Borrar("DELETE FROM public.productos WHERE id=@id", producto.Id);
        Borrar("DELETE FROM public.clientes WHERE id=@id", cliente.Id);
        limpieza.Commit();
    }
    using (var conexion = new NpgsqlConnection(cadena))
    {
        conexion.Open();
        using var comprobar = new NpgsqlCommand("SELECT COUNT(*) FROM public.clientes WHERE id=@id", conexion);
        comprobar.Parameters.AddWithValue("@id", cliente.Id);
        Verificar("Datos de prueba limpiados", Convert.ToInt32(comprobar.ExecuteScalar()) == 0);
    }
}
catch (Exception ex)
{
    fallos++;
    Console.WriteLine("FAIL  Excepción -> " + ex);
}

Console.WriteLine("RESULTADO BD: " + (fallos == 0 ? "OK" : fallos + " fallos"));
return fallos == 0 ? 0 : 1;

/// <summary>Composición mínima equivalente a ServiciosApp para la prueba de integración.</summary>
internal sealed class ServiciosAppAdapter(
    IUnitOfWork uow, SesionActual sesion, IClock reloj, IPasswordHasher hasher)
{
    public ClienteService Clientes { get; } = new(uow, sesion, reloj);
    public ProductoService Productos { get; } = new(uow, sesion, reloj);
    public FacturaService Facturas { get; } = new(uow, sesion, reloj);
    public UsuarioService Usuarios { get; } = new(uow, sesion, reloj, hasher);
}

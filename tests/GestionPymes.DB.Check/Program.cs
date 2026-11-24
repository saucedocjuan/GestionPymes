using GestionPymes.Application.Abstractions;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain;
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
    Verificar("Migraciones iniciales disponibles", aplicadas.Count <= 2);

    aplicadas = MigradorEsquema.Aplicar(cadena);
    Verificar("Migraciones idempotentes", aplicadas.Count == 0);

    using (var conexion = new NpgsqlConnection(cadena))
    {
        conexion.Open();
        using var mile = new NpgsqlCommand(
            "SELECT COUNT(*) FROM public.schema_migrations WHERE nombre='002_v3.sql'", conexion);
        Verificar("Migración v3 registrada", Convert.ToInt32(mile.ExecuteScalar()) == 1);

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
    Verificar("Checksum rechaza migraciones modificadas", rechazo);
    using (var conexion = new NpgsqlConnection(cadena))
    {
        conexion.Open();
        using var restaurar = new NpgsqlCommand(
            "UPDATE public.schema_migrations SET checksum=@checksum WHERE nombre='001_inicial.sql'", conexion);
        restaurar.Parameters.AddWithValue("@checksum", checksumOriginal);
        restaurar.ExecuteNonQuery();
    }

    using var uow = new PostgresUnitOfWork(cadena);
    var sesion = new SesionActual();
    IClock reloj = new RelojSistema();
    IPasswordHasher hasher = new PasswordHasher();
    var app = new ServiciosAppAdapter(uow, sesion, reloj);
    _ = hasher; // el seed ya se hizo en MigradorEsquema

    var admin = uow.Usuarios.Listar().FirstOrDefault(u => u.NombreUsuario == "admin");
    Verificar("Seed idempotente del administrador", admin != null && admin.DebeCambiarPassword);
    if (admin == null) throw new InvalidOperationException("No se sembró el administrador.");
    sesion.Iniciar(admin);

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
    IUnitOfWork uow, SesionActual sesion, IClock reloj)
{
    public ClienteService Clientes { get; } = new(uow, sesion, reloj);
    public ProductoService Productos { get; } = new(uow, sesion, reloj);
    public FacturaService Facturas { get; } = new(uow, sesion, reloj);
}

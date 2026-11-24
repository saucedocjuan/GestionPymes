using System.Security.Cryptography;
using System.Text;
using GestionPymes.Application.Abstractions;
using GestionPymes.Infrastructure.Seguridad;
using Npgsql;

namespace GestionPymes.Infrastructure.Persistencia;

/// <summary>Aplica migraciones SQL embebidas, versionadas y con checksum. Idempotente.</summary>
public static class MigradorEsquema
{
    private const string Prefijo = "GestionPymes.Infrastructure.Migraciones.";

    public static IReadOnlyList<string> Aplicar(string cadenaConexion, IPasswordHasher? hasher = null)
    {
        using var conexion = new NpgsqlConnection(cadenaConexion);
        conexion.Open();

        // P-15: las migraciones históricas no califican todas sus tablas.
        // Fijar el search_path en la conexión evita dos esquemas de control.
        using (var esquema = new NpgsqlCommand("SET search_path = public", conexion))
            esquema.ExecuteNonQuery();

        using (var crear = new NpgsqlCommand(
            "CREATE TABLE IF NOT EXISTS public.schema_migrations (" +
            "nombre TEXT PRIMARY KEY, checksum TEXT NOT NULL, aplicada_en TIMESTAMPTZ NOT NULL DEFAULT now())", conexion))
            crear.ExecuteNonQuery();

        var aplicadas = new List<string>();
        foreach (string recurso in ObtenerMigraciones())
        {
            string sql = Leer(recurso);
            string checksum = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sql)));
            string nombre = recurso[Prefijo.Length..];

            // P-12: no reescribimos 001 (su checksum ya está publicado), pero
            // detectamos un esquema previo sin registrar antes de crear nada.
            if (nombre == "001_inicial.sql")
            {
                using var registrada = new NpgsqlCommand(
                    "SELECT 1 FROM public.schema_migrations WHERE nombre='001_inicial.sql'", conexion);
                if (registrada.ExecuteScalar() == null)
                {
                    using var precheck = new NpgsqlCommand(
                        "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='public' " +
                        "AND table_name=ANY(@tablas)", conexion);
                    precheck.Parameters.AddWithValue("@tablas", new[] { "clientes", "productos", "facturas", "usuarios" });
                    if (Convert.ToInt32(precheck.ExecuteScalar()) > 0)
                        throw new InvalidOperationException(
                            "Existe un esquema previo sin registrar 001_inicial.sql. " +
                            "No se puede aplicar la migración de forma segura: regularice schema_migrations manualmente.");
                }
            }

            using (var consulta = new NpgsqlCommand(
                "SELECT checksum FROM public.schema_migrations WHERE nombre=@nombre", conexion))
            {
                consulta.Parameters.AddWithValue("@nombre", nombre);
                var existente = consulta.ExecuteScalar() as string;
                if (existente != null)
                {
                    if (existente != checksum)
                        throw new InvalidOperationException(
                            $"La migración {nombre} cambió después de aplicarse. No se reescribe la historia: cree una nueva migración.");
                    continue;
                }
            }

            using var transaccion = conexion.BeginTransaction();
            try
            {
                using (var aplicar = new NpgsqlCommand(sql, conexion, transaccion))
                    aplicar.ExecuteNonQuery();
                using (var registrar = new NpgsqlCommand(
                    "INSERT INTO public.schema_migrations(nombre, checksum) VALUES(@nombre,@checksum)", conexion, transaccion))
                {
                    registrar.Parameters.AddWithValue("@nombre", nombre);
                    registrar.Parameters.AddWithValue("@checksum", checksum);
                    registrar.ExecuteNonQuery();
                }
                transaccion.Commit();
            }
            catch (Exception ex)
            {
                transaccion.Rollback();
                throw new InvalidOperationException($"No se pudo aplicar la migración {nombre}.", ex);
            }
            aplicadas.Add(nombre);
        }

        SembrarAdministrador(conexion, hasher ?? new PasswordHasher());
        return aplicadas;
    }

    private static IEnumerable<string> ObtenerMigraciones() =>
        typeof(MigradorEsquema).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(Prefijo, StringComparison.Ordinal) && n.EndsWith(".sql", StringComparison.Ordinal))
            .OrderBy(n => n, StringComparer.Ordinal);

    private static string Leer(string recurso)
    {
        using var flujo = typeof(MigradorEsquema).Assembly.GetManifestResourceStream(recurso)
            ?? throw new InvalidOperationException("No se encontró el recurso " + recurso);
        using var lector = new StreamReader(flujo, Encoding.UTF8);
        return lector.ReadToEnd();
    }

    private static void SembrarAdministrador(NpgsqlConnection conexion, IPasswordHasher hasher)
    {
        // La búsqueda por rol (no por nombre de usuario) evita volver a crear
        // 'admin / Admin1234!' cuando el administrador fue renombrado (SEC-01).
        // Todo dentro de transacción y con ON CONFLICT para dos arranques simultáneos.
        using var transaccion = conexion.BeginTransaction();
        try
        {
            using (var buscar = new NpgsqlCommand(
                "SELECT 1 FROM public.usuarios WHERE rol='Administrador' LIMIT 1", conexion, transaccion))
            {
                if (buscar.ExecuteScalar() != null)
                {
                    transaccion.Commit();
                    return;
                }
            }

            var (salt, hash) = hasher.Crear("Admin1234!");
            using var insertar = new NpgsqlCommand(
                "INSERT INTO public.usuarios(nombre_usuario, nombre, rol, password_hash, salt, activo, debe_cambiar_password) " +
                "VALUES('admin','Administrador','Administrador',@hash,@salt,TRUE,TRUE) " +
                "ON CONFLICT DO NOTHING", conexion, transaccion);
            insertar.Parameters.AddWithValue("@hash", hash);
            insertar.Parameters.AddWithValue("@salt", salt);
            insertar.ExecuteNonQuery();
            transaccion.Commit();
        }
        catch
        {
            transaccion.Rollback();
            throw;
        }
    }
}

using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GestionPymes.Infrastructure.Configuracion;

/// <summary>
/// Cadena de conexión fuera del código. Se guarda cifrada con DPAPI del usuario de Windows;
/// también se puede inyectar por variable de entorno (útil para CI o contenedores).
/// </summary>
[SupportedOSPlatform("windows")]
public static class ConfiguracionConexion
{
    private static readonly byte[] Entropia = Encoding.UTF8.GetBytes("GestionPymes.v0.2");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string Archivo => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GestionPymes", "conexion.config");

    public static string? ObtenerCadena()
    {
        string? entorno = Environment.GetEnvironmentVariable("GESTIONPYMES_DB")
            ?? Environment.GetEnvironmentVariable("ConnectionStrings__GestionPymes");
        if (!string.IsNullOrWhiteSpace(entorno)) return entorno.Trim();
        if (!File.Exists(Archivo)) return null;

        try
        {
            var datos = JsonSerializer.Deserialize<ConfigGuardada>(File.ReadAllText(Archivo), Json);
            if (datos?.CadenaCifrada == null) return null;
            byte[] cifrado = Convert.FromBase64String(datos.CadenaCifrada);
            byte[] claro = ProtectedData.Unprotect(cifrado, Entropia, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(claro);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or JsonException or IOException)
        {
            throw new InvalidOperationException("No se pudo leer la cadena de conexión cifrada. Vuelva a configurarla.", ex);
        }
    }

    public static void Guardar(string cadenaConexion)
    {
        if (string.IsNullOrWhiteSpace(cadenaConexion)) throw new ArgumentException("La cadena de conexión es obligatoria.", nameof(cadenaConexion));
        byte[] claro = Encoding.UTF8.GetBytes(cadenaConexion.Trim());
        byte[] cifrado = ProtectedData.Protect(claro, Entropia, DataProtectionScope.CurrentUser);

        string? directorio = Path.GetDirectoryName(Archivo);
        if (!string.IsNullOrEmpty(directorio)) Directory.CreateDirectory(directorio);
        // P-07: escribir atómicamente para que un corte no deje el config ilegible.
        string temporal = Archivo + ".tmp";
        File.WriteAllText(temporal, JsonSerializer.Serialize(
            new ConfigGuardada { CadenaCifrada = Convert.ToBase64String(cifrado) }, Json));
        File.Move(temporal, Archivo, overwrite: true);
    }

    public static void Borrar()
    {
        if (File.Exists(Archivo)) File.Delete(Archivo);
    }

    public static bool EstaConfigurada => ObtenerCadena() != null;

    private sealed class ConfigGuardada
    {
        public string? CadenaCifrada { get; set; }
    }
}

using System.Security.Cryptography;
using GestionPymes.Application.Abstractions;

namespace GestionPymes.Infrastructure.Seguridad;

/// <summary>
/// PBKDF2-SHA256 con formato versionado. Acepta hashes legacy de 100.000 iteraciones
/// y los marca para migración en el próximo login correcto.
/// </summary>
public sealed class PasswordHasher : IPasswordHasher
{
    public const int Iteraciones = 600_000;
    private const int IteracionesLegacy = 100_000;
    private const string Prefijo = "pbkdf2";

    public (string Salt, string Hash) Crear(string password)
    {
        string salt = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        return (salt, Prefijo + "$" + Iteraciones + "$" + salt + "$" + Derivar(password, salt, Iteraciones));
    }

    public bool Verificar(string password, string salt, string hash)
    {
        if (string.IsNullOrWhiteSpace(hash)) return false;
        var partes = hash.Split('$');

        int iteraciones;
        string hashEsperado;
        if (partes.Length == 4 && partes[0] == Prefijo && int.TryParse(partes[1], out iteraciones))
            hashEsperado = partes[3];
        else
        {
            iteraciones = IteracionesLegacy;
            hashEsperado = hash;
        }

        byte[] esperado;
        try { esperado = Convert.FromHexString(hashEsperado); }
        catch (FormatException) { return false; }
        if (esperado.Length != 32) return false;

        byte[] real;
        try { real = DerivarBytes(password, salt, iteraciones); }
        catch (FormatException) { return false; }

        return CryptographicOperations.FixedTimeEquals(esperado, real);
    }

    public bool RequiereMigracion(string hash) =>
        string.IsNullOrWhiteSpace(hash)
        || !hash.StartsWith(Prefijo + "$" + Iteraciones + "$", StringComparison.Ordinal);

    private static string Derivar(string password, string salt, int iteraciones) =>
        Convert.ToHexString(DerivarBytes(password, salt, iteraciones)).ToLowerInvariant();

    private static byte[] DerivarBytes(string password, string salt, int iteraciones)
    {
        byte[] sal = Convert.FromHexString(salt);
        using var pbkdf2 = new Rfc2898DeriveBytes(password, sal, iteraciones, HashAlgorithmName.SHA256);
        return pbkdf2.GetBytes(32);
    }
}

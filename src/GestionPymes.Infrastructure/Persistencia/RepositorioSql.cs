using GestionPymes.Domain.Common;
using GestionPymes.Domain.Repositories;
using Npgsql;

namespace GestionPymes.Infrastructure.Persistencia;

/// <summary>Repositorio genérico sobre Npgsql. Cada entidad aporta su SQL de lectura y escritura.</summary>
internal sealed class RepositorioSql<T> : IRepository<T> where T : Entity, new()
{
    private readonly NpgsqlConnection _conexion;
    private readonly Func<NpgsqlTransaction> _transaccion;
    private readonly string _tabla;
    private readonly string[] _columnas;
    private readonly Func<NpgsqlDataReader, T> _leer;
    private readonly Action<NpgsqlCommand, T> _escribir;
    private readonly Action<NpgsqlConnection, NpgsqlTransaction, T>? _despues;
    private readonly Action<NpgsqlConnection, NpgsqlTransaction, T>? _despuesDeLeer;

    public RepositorioSql(NpgsqlConnection conexion, Func<NpgsqlTransaction> transaccion, string tabla,
        string[] columnas, Func<NpgsqlDataReader, T> leer, Action<NpgsqlCommand, T> escribir,
        Action<NpgsqlConnection, NpgsqlTransaction, T>? despues = null,
        Action<NpgsqlConnection, NpgsqlTransaction, T>? despuesDeLeer = null)
    {
        _conexion = conexion;
        _transaccion = transaccion;
        _tabla = tabla;
        _columnas = columnas;
        _leer = leer;
        _escribir = escribir;
        _despues = despues;
        _despuesDeLeer = despuesDeLeer;
    }

    public T? Obtener(int id) => Obtener(id, bloquear: false);

    public T? ObtenerBloqueado(int id) => Obtener(id, bloquear: true);

    private T? Obtener(int id, bool bloquear)
    {
        using var comando = new NpgsqlCommand(
            $"SELECT * FROM public.{_tabla} WHERE id=@id" + (bloquear ? " FOR UPDATE" : string.Empty),
            _conexion, _transaccion());
        comando.Parameters.AddWithValue("@id", id);
        T? resultado;
        using (var lector = comando.ExecuteReader())
            resultado = lector.Read() ? _leer(lector) : null;
        if (resultado != null) _despuesDeLeer?.Invoke(_conexion, _transaccion(), resultado);
        return resultado;
    }

    public IReadOnlyList<T> Listar()
    {
        using var comando = new NpgsqlCommand($"SELECT * FROM public.{_tabla} ORDER BY id", _conexion, _transaccion());
        var resultados = new List<T>();
        using (var lector = comando.ExecuteReader())
            while (lector.Read()) resultados.Add(_leer(lector));
        foreach (var entidad in resultados) _despuesDeLeer?.Invoke(_conexion, _transaccion(), entidad);
        return resultados;
    }

    public T Agregar(T entidad)
    {
        var nombres = string.Join(',', _columnas);
        var valores = string.Join(',', _columnas.Select(c => '@' + c));
        using var comando = new NpgsqlCommand(
            $"INSERT INTO public.{_tabla}({nombres}) VALUES({valores}) RETURNING id", _conexion, _transaccion());
        _escribir(comando, entidad);
        entidad.Id = Convert.ToInt32(comando.ExecuteScalar());
        _despues?.Invoke(_conexion, _transaccion(), entidad);
        return entidad;
    }

    public void Actualizar(T entidad)
    {
        var asignaciones = string.Join(',', _columnas.Select(c => c + "=@" + c));
        using var comando = new NpgsqlCommand(
            $"UPDATE public.{_tabla} SET {asignaciones} WHERE id=@id", _conexion, _transaccion());
        _escribir(comando, entidad);
        comando.Parameters.AddWithValue("@id", entidad.Id);
        comando.ExecuteNonQuery();
        _despues?.Invoke(_conexion, _transaccion(), entidad);
    }

    public void Eliminar(int id)
    {
        using var comando = new NpgsqlCommand($"DELETE FROM public.{_tabla} WHERE id=@id", _conexion, _transaccion());
        comando.Parameters.AddWithValue("@id", id);
        comando.ExecuteNonQuery();
    }
}

internal static class Columnas
{
    public static string Texto(this NpgsqlDataReader lector, string nombre) => lector[nombre] as string ?? string.Empty;
    public static string? TextoNulo(this NpgsqlDataReader lector, string nombre) =>
        lector[nombre] is DBNull ? null : lector[nombre] as string;
    public static decimal Numero(this NpgsqlDataReader lector, string nombre) => Convert.ToDecimal(lector[nombre]);
    public static int Entero(this NpgsqlDataReader lector, string nombre) => Convert.ToInt32(lector[nombre]);
    public static bool Booleano(this NpgsqlDataReader lector, string nombre) => Convert.ToBoolean(lector[nombre]);
    public static DateTime Fecha(this NpgsqlDataReader lector, string nombre) => Convert.ToDateTime(lector[nombre]);
    public static int? EnteroNulo(this NpgsqlDataReader lector, string nombre) =>
        lector[nombre] is DBNull ? null : Convert.ToInt32(lector[nombre]);
    public static DateTime? FechaNula(this NpgsqlDataReader lector, string nombre) =>
        lector[nombre] is DBNull ? null : Convert.ToDateTime(lector[nombre]);
}

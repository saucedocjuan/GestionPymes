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
    private readonly bool _porEmpresa;
    private readonly string _filtroEmpresa;
    private readonly string _condicionEmpresa;

    public RepositorioSql(NpgsqlConnection conexion, Func<NpgsqlTransaction> transaccion, string tabla,
        string[] columnas, Func<NpgsqlDataReader, T> leer, Action<NpgsqlCommand, T> escribir,
        Action<NpgsqlConnection, NpgsqlTransaction, T>? despues = null,
        Action<NpgsqlConnection, NpgsqlTransaction, T>? despuesDeLeer = null,
        bool porEmpresa = true)
    {
        _conexion = conexion;
        _transaccion = transaccion;
        _tabla = tabla;
        _columnas = columnas;
        _leer = leer;
        _escribir = escribir;
        _despues = despues;
        _despuesDeLeer = despuesDeLeer;
        _porEmpresa = porEmpresa;
        _filtroEmpresa = porEmpresa ? "empresa_id" : string.Empty;
        _condicionEmpresa = porEmpresa ? "empresa_id=@empresa_id" : string.Empty;
    }

    private void ParametroEmpresa(NpgsqlCommand comando)
    {
        if (_porEmpresa) comando.Parameters.AddWithValue("@empresa_id", ContextoEmpresa.Id);
    }

    private string Donde(string condicion)
    {
        if (!_porEmpresa) return " WHERE " + condicion;
        return " WHERE " + condicion + " AND " + _condicionEmpresa;
    }

    public T? Obtener(int id) => Obtener(id, bloquear: false);

    public T? ObtenerBloqueado(int id) => Obtener(id, bloquear: true);

    private T? Obtener(int id, bool bloquear)
    {
        using var comando = new NpgsqlCommand(
            $"SELECT * FROM public.{_tabla}" + Donde("id=@id") + (bloquear ? " FOR UPDATE" : string.Empty),
            _conexion, _transaccion());
        comando.Parameters.AddWithValue("@id", id);
        ParametroEmpresa(comando);
        T? resultado;
        using (var lector = comando.ExecuteReader())
        {
            if (lector.Read())
            {
                resultado = _leer(lector);
                if (_porEmpresa) resultado.EmpresaId = lector.Entero("empresa_id");
            }
            else resultado = null;
        }
        if (resultado != null) _despuesDeLeer?.Invoke(_conexion, _transaccion(), resultado);
        return resultado;
    }

    public IReadOnlyList<T> Listar()
    {
        using var comando = new NpgsqlCommand(
            $"SELECT * FROM public.{_tabla}" + (_porEmpresa ? " WHERE " + _condicionEmpresa : string.Empty) +
            " ORDER BY id", _conexion, _transaccion());
        ParametroEmpresa(comando);
        var resultados = new List<T>();
        using (var lector = comando.ExecuteReader())
            while (lector.Read())
            {
                var entidad = _leer(lector);
                if (_porEmpresa) entidad.EmpresaId = lector.Entero("empresa_id");
                resultados.Add(entidad);
            }
        foreach (var entidad in resultados) _despuesDeLeer?.Invoke(_conexion, _transaccion(), entidad);
        return resultados;
    }

    public Pagina<T> ListarPaginado(int numeroPagina = 1, int tamanoPagina = 50)
    {
        int numero = Math.Max(numeroPagina, 1);
        int tamano = Math.Clamp(tamanoPagina, 1, 500);
        string filtro = _porEmpresa ? " WHERE " + _condicionEmpresa : string.Empty;

        using var conteo = new NpgsqlCommand(
            $"SELECT COUNT(*) FROM public.{_tabla}{filtro}", _conexion, _transaccion());
        ParametroEmpresa(conteo);
        int total = Convert.ToInt32(conteo.ExecuteScalar());

        using var comando = new NpgsqlCommand(
            $"SELECT * FROM public.{_tabla}{filtro} ORDER BY id LIMIT @limite OFFSET @desplazamiento",
            _conexion, _transaccion());
        ParametroEmpresa(comando);
        comando.Parameters.AddWithValue("@limite", tamano);
        comando.Parameters.AddWithValue("@desplazamiento", (numero - 1) * tamano);
        var resultados = new List<T>();
        using (var lector = comando.ExecuteReader())
            while (lector.Read())
            {
                var entidad = _leer(lector);
                if (_porEmpresa) entidad.EmpresaId = lector.Entero("empresa_id");
                resultados.Add(entidad);
            }
        foreach (var entidad in resultados) _despuesDeLeer?.Invoke(_conexion, _transaccion(), entidad);
        return new Pagina<T>(resultados, numero, tamano, total);
    }

    public T Agregar(T entidad)
    {
        var columnas = _porEmpresa ? _columnas.Append(_filtroEmpresa).ToArray() : _columnas;
        var nombres = string.Join(',', columnas);
        var valores = string.Join(',', columnas.Select(c => '@' + c));
        using var comando = new NpgsqlCommand(
            $"INSERT INTO public.{_tabla}({nombres}) VALUES({valores}) RETURNING id", _conexion, _transaccion());
        _escribir(comando, entidad);
        ParametroEmpresa(comando);
        if (_porEmpresa) entidad.EmpresaId = ContextoEmpresa.Id;
        entidad.Id = Convert.ToInt32(comando.ExecuteScalar());
        _despues?.Invoke(_conexion, _transaccion(), entidad);
        return entidad;
    }

    public void Actualizar(T entidad)
    {
        var columnas = _porEmpresa ? _columnas.Append(_filtroEmpresa).ToArray() : _columnas;
        var asignaciones = string.Join(',', columnas.Select(c => c + "=@" + c));
        using var comando = new NpgsqlCommand(
            $"UPDATE public.{_tabla} SET {asignaciones}" + Donde("id=@id"), _conexion, _transaccion());
        _escribir(comando, entidad);
        ParametroEmpresa(comando);
        comando.Parameters.AddWithValue("@id", entidad.Id);
        if (_porEmpresa) entidad.EmpresaId = ContextoEmpresa.Id;
        comando.ExecuteNonQuery();
        _despues?.Invoke(_conexion, _transaccion(), entidad);
    }

    public void Eliminar(int id)
    {
        using var comando = new NpgsqlCommand(
            $"DELETE FROM public.{_tabla}" + Donde("id=@id"), _conexion, _transaccion());
        comando.Parameters.AddWithValue("@id", id);
        ParametroEmpresa(comando);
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

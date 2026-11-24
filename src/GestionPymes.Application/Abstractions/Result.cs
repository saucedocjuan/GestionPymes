namespace GestionPymes.Application.Abstractions;

public sealed class Result
{
    public bool Exito { get; }
    public string Error { get; }
    public IReadOnlyList<string> Errores { get; }

    private Result(bool exito, string error, IReadOnlyList<string> errores)
    {
        Exito = exito;
        Error = error;
        Errores = errores;
    }

    public static Result Ok() => new(true, string.Empty, Array.Empty<string>());
    public static Result Fallo(string error) => new(false, error, new[] { error });
    public static Result Fallos(IEnumerable<string> errores)
    {
        var lista = errores.ToArray();
        return new Result(false, lista.FirstOrDefault() ?? "Error desconocido", lista);
    }

    public static implicit operator bool(Result resultado) => resultado.Exito;
}

public sealed class Result<T>
{
    public bool Exito { get; }
    public T? Valor { get; }
    public string Error { get; }
    public IReadOnlyList<string> Errores { get; }

    private Result(bool exito, T? valor, string error, IReadOnlyList<string> errores)
    {
        Exito = exito;
        Valor = valor;
        Error = error;
        Errores = errores;
    }

    public static Result<T> Ok(T valor) => new(true, valor, string.Empty, Array.Empty<string>());
    public static Result<T> Fallo(string error) => new(false, default, error, new[] { error });
    public static implicit operator bool(Result<T> resultado) => resultado.Exito;
}

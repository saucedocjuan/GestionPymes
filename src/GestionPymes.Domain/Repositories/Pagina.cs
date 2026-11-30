namespace GestionPymes.Domain.Repositories;

/// <summary>Una página de resultados. El total se calcula en el almacén, no en la grilla.</summary>
public sealed class Pagina<T>
{
    public Pagina(IReadOnlyList<T> items, int numeroPagina, int tamanoPagina, int total)
    {
        Items = items;
        NumeroPagina = Math.Max(numeroPagina, 1);
        TamanoPagina = Math.Clamp(tamanoPagina, 1, 500);
        Total = Math.Max(total, 0);
    }

    public IReadOnlyList<T> Items { get; }
    public int NumeroPagina { get; }
    public int TamanoPagina { get; }
    public int Total { get; }
    public int TotalPaginas => Total == 0 ? 0 : (Total + TamanoPagina - 1) / TamanoPagina;

    public static Pagina<T> Crear(IReadOnlyList<T> todos, int numeroPagina, int tamanoPagina)
    {
        int numero = Math.Max(numeroPagina, 1);
        int tamano = Math.Clamp(tamanoPagina, 1, 500);
        return new Pagina<T>(
            todos.Skip((numero - 1) * tamano).Take(tamano).ToList(), numero, tamano, todos.Count);
    }
}

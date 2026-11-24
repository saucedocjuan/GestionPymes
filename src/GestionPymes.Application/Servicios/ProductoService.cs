using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

public sealed class ProductoService : ServicioBase
{
    public ProductoService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj) : base(uow, usuario, reloj) { }

    public IReadOnlyList<Producto> Listar(string? filtro = null, bool soloStockBajo = false)
    {
        if (!Autorizar(Modulo.Productos, Accion.Leer)) return Array.Empty<Producto>();
        var texto = (filtro ?? string.Empty).Trim();
        return UoW.Productos.Listar()
            .Where(p => texto.Length == 0
                || p.Codigo.Contains(texto, StringComparison.OrdinalIgnoreCase)
                || p.Nombre.Contains(texto, StringComparison.OrdinalIgnoreCase))
            .Where(p => !soloStockBajo || p.Stock <= p.StockMinimo)
            .OrderBy(p => p.Nombre).ToList();
    }

    public Producto? Obtener(int id) => Autorizar(Modulo.Productos, Accion.Leer) ? UoW.Productos.Obtener(id) : null;

    public Result Guardar(Producto producto)
    {
        var autorizacion = Autorizar(Modulo.Productos, producto.Id == 0 ? Accion.Crear : Accion.Editar);
        if (!autorizacion) return autorizacion;

        producto.Codigo = (producto.Codigo ?? string.Empty).Trim();
        producto.Nombre = (producto.Nombre ?? string.Empty).Trim();
        if (producto.Codigo.Length == 0 || producto.Nombre.Length == 0)
            return Result.Fallo("El código y el nombre son obligatorios.");
        if (producto.PrecioVenta < 0 || producto.PrecioCompra < 0)
            return Result.Fallo("Los precios no pueden ser negativos.");
        if (UoW.Productos.Listar().Any(p => p.Id != producto.Id &&
                p.Codigo.Equals(producto.Codigo, StringComparison.OrdinalIgnoreCase)))
            return Result.Fallo("Ya existe un producto con ese código.");

        bool esNuevo = producto.Id == 0;
        if (esNuevo)
        {
            var stockInicial = R2(producto.Stock);
            producto.Stock = 0m;
            UoW.Productos.Agregar(producto);
            if (stockInicial != 0)
                MovimientosHelper.RegistrarMovimientoStock(UoW, producto.Id, TipoMovimientoStock.Ajuste,
                    stockInicial, "Stock inicial", producto.Codigo, Reloj.Ahora, UsuarioId);
        }
        else
        {
            // Regla innegociable: el stock NUNCA se escribe desde el maestro de productos.
            var actual = UoW.Productos.Obtener(producto.Id)!;
            producto.Stock = actual.Stock;
            UoW.Productos.Actualizar(producto);
        }

        Auditar(Modulo.Productos, esNuevo ? Accion.Crear : Accion.Editar, "Producto", producto.Id,
            producto.Codigo + " " + producto.Nombre);
        UoW.GuardarCambios();
        return Result.Ok();
    }

    public Result Eliminar(int id)
    {
        var autorizacion = Autorizar(Modulo.Productos, Accion.Eliminar);
        if (!autorizacion) return autorizacion;
        if (UoW.Productos.Obtener(id) == null) return Result.Fallo("No se encontró el producto.");
        if (UoW.MovimientosStock.Listar().Any(m => m.ProductoId == id))
            return Result.Fallo("El producto tiene movimientos de stock; no se puede eliminar.");

        UoW.Productos.Eliminar(id);
        Auditar(Modulo.Productos, Accion.Eliminar, "Producto", id, "Eliminado");
        UoW.GuardarCambios();
        return Result.Ok();
    }
}

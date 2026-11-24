using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

/// <summary>
/// Upsert compartido por la API central y el cliente de sucursales.
/// La identidad entre bases es la clave natural (documento/código normalizado).
/// El Id del DTO pertenece al origen y nunca se impone al insertar: hacerlo
/// remapeaba Ids, generaba colisiones entre sucursales y podía abortar un lote
/// completo por un índice único (AUD-02). Cuando no hay clave natural se usa
/// el Id sólo como respaldo; las filas sin ninguna identidad se omiten.
/// </summary>
public static class SincronizacionUpserts
{
    public static int Clientes(IUnitOfWork uow, IEnumerable<ClienteSyncDto> items)
    {
        ArgumentNullException.ThrowIfNull(uow);
        int contador = 0;
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dto in items ?? Array.Empty<ClienteSyncDto>())
        {
            string documento = Normalizar(dto.Documento);
            string clave = Clave(documento, dto.Id);
            if (clave.Length == 0 || !vistos.Add(clave)) continue;

            var actual = documento.Length > 0
                ? uow.Clientes.Listar().FirstOrDefault(c => Normalizar(c.Documento) == documento)
                : dto.Id > 0 ? uow.Clientes.Obtener(dto.Id) : null;
            var entidad = actual ?? new Cliente();
            entidad.RazonSocial = dto.RazonSocial ?? string.Empty;
            entidad.Documento = dto.Documento ?? string.Empty;
            entidad.Telefono = dto.Telefono ?? string.Empty;
            entidad.Email = dto.Email ?? string.Empty;
            entidad.CondicionIva = string.IsNullOrWhiteSpace(dto.CondicionIva) ? "Consumidor Final" : dto.CondicionIva;
            entidad.LimiteCredito = R2(dto.LimiteCredito);
            entidad.Activo = dto.Activo;
            Guardar(uow.Clientes, entidad, actual is not null, ref contador);
        }
        return contador;
    }

    public static int Proveedores(IUnitOfWork uow, IEnumerable<ProveedorSyncDto> items)
    {
        ArgumentNullException.ThrowIfNull(uow);
        int contador = 0;
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dto in items ?? Array.Empty<ProveedorSyncDto>())
        {
            string documento = Normalizar(dto.Documento);
            string clave = Clave(documento, dto.Id);
            if (clave.Length == 0 || !vistos.Add(clave)) continue;

            var actual = documento.Length > 0
                ? uow.Proveedores.Listar().FirstOrDefault(p => Normalizar(p.Documento) == documento)
                : dto.Id > 0 ? uow.Proveedores.Obtener(dto.Id) : null;
            var entidad = actual ?? new Proveedor();
            entidad.RazonSocial = dto.RazonSocial ?? string.Empty;
            entidad.Documento = dto.Documento ?? string.Empty;
            entidad.Telefono = dto.Telefono ?? string.Empty;
            entidad.Email = dto.Email ?? string.Empty;
            entidad.Activo = dto.Activo;
            Guardar(uow.Proveedores, entidad, actual is not null, ref contador);
        }
        return contador;
    }

    public static int Productos(IUnitOfWork uow, IEnumerable<ProductoSyncDto> items)
    {
        ArgumentNullException.ThrowIfNull(uow);
        int contador = 0;
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dto in items ?? Array.Empty<ProductoSyncDto>())
        {
            string codigo = Normalizar(dto.Codigo);
            string clave = Clave(codigo, dto.Id);
            if (clave.Length == 0 || !vistos.Add(clave)) continue;

            var actual = codigo.Length > 0
                ? uow.Productos.Listar().FirstOrDefault(p => Normalizar(p.Codigo) == codigo)
                : dto.Id > 0 ? uow.Productos.Obtener(dto.Id) : null;
            var entidad = actual ?? new Producto();
            entidad.Codigo = dto.Codigo ?? string.Empty;
            entidad.Nombre = dto.Nombre ?? string.Empty;
            entidad.Descripcion = dto.Descripcion ?? string.Empty;
            entidad.Unidad = string.IsNullOrWhiteSpace(dto.Unidad) ? "un" : dto.Unidad;
            entidad.PrecioCompra = R2(dto.PrecioCompra);
            entidad.PrecioVenta = R2(dto.PrecioVenta);
            entidad.Stock = R2(dto.Stock);
            entidad.StockMinimo = R2(dto.StockMinimo);
            entidad.AlicuotaIva = R2(dto.AlicuotaIva);
            entidad.Activo = dto.Activo;
            Guardar(uow.Productos, entidad, actual is not null, ref contador);
        }
        return contador;
    }

    private static void Guardar<T>(IRepository<T> repositorio, T entidad, bool existe, ref int contador)
        where T : GestionPymes.Domain.Common.Entity
    {
        if (existe) repositorio.Actualizar(entidad);
        else repositorio.Agregar(entidad);
        contador++;
    }

    private static string Normalizar(string? valor) => (valor ?? string.Empty).Trim().ToUpperInvariant();

    private static string Clave(string natural, int id) =>
        natural.Length > 0
            ? "natural:" + natural
            : id > 0 ? "id:" + id.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;

    private static decimal R2(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);
}

using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

/// <summary>
/// Búsqueda transversal con control de permisos por resultado: un rol sólo ve
/// coincidencias de los módulos que puede leer. Consulta los repositorios, que
/// ya están filtrados por la empresa activa (MULTI-01).
/// </summary>
public sealed class BusquedaGlobalService : ServicioBase
{
    public sealed record Resultado(
        Modulo Modulo, string Tipo, int Id, string Titulo, string Detalle, DateTime? Fecha);

    public BusquedaGlobalService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj)
        : base(uow, usuario, reloj) { }

    public IReadOnlyList<Resultado> Buscar(string? texto, int limite = 100)
    {
        string buscado = (texto ?? string.Empty).Trim();
        if (buscado.Length < 2) return Array.Empty<Resultado>();

        var encontrados = new List<Resultado>();
        bool Coincide(params string[] campos) => campos.Any(c =>
            !string.IsNullOrEmpty(c) && c.Contains(buscado, StringComparison.OrdinalIgnoreCase));

        if (Autorizar(Modulo.Clientes, Accion.Leer))
            encontrados.AddRange(UoW.Clientes.Listar().Where(c =>
                Coincide(c.RazonSocial, c.Documento, c.Telefono, c.Email))
                .Select(c => new Resultado(Modulo.Clientes, "Cliente", c.Id, c.RazonSocial,
                    c.Documento + (string.IsNullOrEmpty(c.Telefono) ? string.Empty : " · " + c.Telefono), null)));

        if (Autorizar(Modulo.Proveedores, Accion.Leer))
            encontrados.AddRange(UoW.Proveedores.Listar().Where(p =>
                Coincide(p.RazonSocial, p.Documento, p.Telefono, p.Email))
                .Select(p => new Resultado(Modulo.Proveedores, "Proveedor", p.Id, p.RazonSocial, p.Documento, null)));

        if (Autorizar(Modulo.Productos, Accion.Leer))
            encontrados.AddRange(UoW.Productos.Listar().Where(p =>
                Coincide(p.Codigo, p.Nombre, p.Descripcion))
                .Select(p => new Resultado(Modulo.Productos, "Producto", p.Id,
                    p.Nombre, p.Codigo + " · Stock " + p.Stock.ToString("N2"), null)));

        if (Autorizar(Modulo.Facturacion, Accion.Leer))
            encontrados.AddRange(UoW.Facturas.Listar().Where(f =>
                Coincide(f.Numero, f.ClienteNombre, f.Observaciones))
                .Select(f => new Resultado(Modulo.Facturacion, "Factura", f.Id, f.Numero,
                    f.ClienteNombre + " · " + f.Estado + " · " + f.Total.ToString("C2"), f.Fecha)));

        if (Autorizar(Modulo.Compras, Accion.Leer))
            encontrados.AddRange(UoW.Compras.Listar().Where(c =>
                Coincide(c.Numero, c.ProveedorNombre, c.Observaciones))
                .Select(c => new Resultado(Modulo.Compras, "Compra", c.Id, c.Numero,
                    c.ProveedorNombre + " · " + c.Estado + " · " + c.Total.ToString("C2"), c.Fecha)));

        if (Autorizar(Modulo.Contabilidad, Accion.Leer))
            encontrados.AddRange(UoW.Asientos.Listar().Where(a =>
                Coincide(a.Numero, a.Concepto, a.Origen))
                .Select(a => new Resultado(Modulo.Contabilidad, "Asiento", a.Id,
                    a.Numero, a.Concepto + " · " + a.Origen, a.Fecha)));

        if (Autorizar(Modulo.Usuarios, Accion.Leer))
            encontrados.AddRange(UoW.Usuarios.Listar().Where(u =>
                Coincide(u.NombreUsuario, u.Nombre))
                .Select(u => new Resultado(Modulo.Usuarios, "Usuario", u.Id, u.Nombre,
                    u.NombreUsuario + " · " + u.Rol, null)));

        return encontrados
            .OrderByDescending(r => r.Fecha ?? DateTime.MinValue)
            .ThenBy(r => r.Tipo, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Titulo, StringComparer.OrdinalIgnoreCase)
            .Take(Math.Clamp(limite, 1, 500))
            .ToList();
    }
}

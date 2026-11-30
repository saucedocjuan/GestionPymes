using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

/// <summary>Stock consolidado de un producto en un depósito, con el stock base ya imputado.</summary>
public sealed record StockDeposito(int DepositoId, string DepositoNombre, decimal Cantidad);

/// <summary>Conteo físico de un producto en un depósito.</summary>
public sealed record ConteoProducto(int ProductoId, decimal Cantidad);

public sealed record AjusteConteo(int ProductoId, string Codigo, string Nombre,
    decimal Anterior, decimal Conteo, decimal Diferencia);

public sealed record ResultadoToma(string Documento, int DepositoId,
    IReadOnlyList<AjusteConteo> Ajustes);

public sealed class InventarioService : ServicioBase
{
    public InventarioService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj) : base(uow, usuario, reloj) { }

    public IReadOnlyList<MovimientoStock> ListarMovimientos(int? productoId = null, DateTime? desde = null, DateTime? hasta = null) =>
        !Autorizar(Modulo.Inventario, Accion.Leer) ? Array.Empty<MovimientoStock>() :
        UoW.MovimientosStock.Listar()
            .Where(m => !productoId.HasValue || m.ProductoId == productoId.Value)
            .Where(m => !desde.HasValue || m.Fecha >= desde.Value.Date)
            .Where(m => !hasta.HasValue || m.Fecha < hasta.Value.Date.AddDays(1))
            .OrderByDescending(m => m.Fecha).ThenByDescending(m => m.Id).ToList();

    public Result Registrar(int productoId, TipoMovimientoStock tipo, decimal cantidad, string motivo, string documento)
    {
        var autorizacion = Autorizar(Modulo.Inventario, Accion.Crear);
        if (!autorizacion) return autorizacion;
        if (productoId <= 0) return Result.Fallo("Debe seleccionar un producto.");
        if (cantidad < 0 || (tipo != TipoMovimientoStock.Ajuste && cantidad == 0))
            return Result.Fallo("La cantidad debe ser mayor que cero.");

        try
        {
            MovimientosHelper.RegistrarMovimientoStock(UoW, productoId, tipo, cantidad,
                (motivo ?? string.Empty).Trim(), (documento ?? string.Empty).Trim(), Reloj.Ahora, UsuarioId);
            Auditar(Modulo.Inventario, Accion.Crear, "MovimientoStock", productoId,
                tipo + " " + cantidad.ToString("N2") + " · " + motivo);
            UoW.GuardarCambios();
            return Result.Ok();
        }
        catch (InvalidOperationException ex)
        {
            UoW.DescartarCambios();
            return Result.Fallo(ex.Message);
        }
    }

    /// <summary>
    /// Redistribuye stock entre depósitos. No modifica Producto.Stock: el stock global
    /// queda intacto y sólo se generan dos movimientos con DepositoId distinto y signos opuestos.
    /// </summary>
    public Result Transferir(int productoId, int desdeId, int hastaId, decimal cantidad, string motivo)
    {
        var autorizacion = Autorizar(Modulo.Inventario, Accion.Crear);
        if (!autorizacion) return autorizacion;
        if (productoId <= 0) return Result.Fallo("Debe seleccionar un producto.");
        if (cantidad <= 0) return Result.Fallo("La cantidad debe ser mayor que cero.");
        if (desdeId == hastaId) return Result.Fallo("Los depósitos de origen y destino deben ser distintos.");

        try
        {
            _ = UoW.Productos.ObtenerBloqueado(productoId)
                ?? throw new InvalidOperationException("No se encontró el producto.");
            var desde = UoW.Depositos.ObtenerBloqueado(desdeId)
                ?? throw new InvalidOperationException("No se encontró el depósito de origen.");
            var hasta = UoW.Depositos.ObtenerBloqueado(hastaId)
                ?? throw new InvalidOperationException("No se encontró el depósito de destino.");
            if (!desde.Activo) throw new InvalidOperationException("El depósito de origen no está activo.");
            if (!hasta.Activo) throw new InvalidOperationException("El depósito de destino no está activo.");

            var saldos = SaldosPorDeposito(productoId);
            var disponible = saldos.GetValueOrDefault(desdeId);
            if (disponible < R2(cantidad))
                throw new InvalidOperationException($"Stock insuficiente en '{desde.Nombre}'. Disponible: {disponible:N2}.");

            var importe = R2(cantidad);
            var documento = (motivo ?? string.Empty).Trim();
            var fecha = Reloj.Ahora;
            var salidaAnterior = saldos.GetValueOrDefault(desdeId);
            var entradaAnterior = saldos.GetValueOrDefault(hastaId);

            UoW.MovimientosStock.Agregar(new MovimientoStock
            {
                ProductoId = productoId, Fecha = fecha, Tipo = TipoMovimientoStock.Salida,
                Cantidad = importe, StockAnterior = R2(salidaAnterior),
                StockPosterior = R2(salidaAnterior - importe), Motivo = "Transferencia salida",
                Documento = documento, DepositoId = desdeId, UsuarioId = UsuarioId
            });
            UoW.MovimientosStock.Agregar(new MovimientoStock
            {
                ProductoId = productoId, Fecha = fecha, Tipo = TipoMovimientoStock.Entrada,
                Cantidad = importe, StockAnterior = R2(entradaAnterior),
                StockPosterior = R2(entradaAnterior + importe), Motivo = "Transferencia entrada",
                Documento = documento, DepositoId = hastaId, UsuarioId = UsuarioId
            });

            Auditar(Modulo.Inventario, Accion.Crear, "MovimientoStock", productoId,
                $"Transferencia {desde.Codigo} → {hasta.Codigo}: {importe:N2} · {documento}");
            UoW.GuardarCambios();
            return Result.Ok();
        }
        catch (InvalidOperationException ex)
        {
            UoW.DescartarCambios();
            return Result.Fallo(ex.Message);
        }
    }

    /// <summary>
    /// Da de alta un lote con su movimiento de entrada vinculado por LoteId.
    /// A diferencia de Transferir, sí incrementa Producto.Stock.
    /// </summary>
    public Result IngresarLote(int productoId, int depositoId, string codigo, decimal cantidad,
        decimal costo, DateTime? vencimiento)
    {
        var autorizacion = Autorizar(Modulo.Inventario, Accion.Crear);
        if (!autorizacion) return autorizacion;
        if (productoId <= 0) return Result.Fallo("Debe seleccionar un producto.");
        if (cantidad <= 0) return Result.Fallo("La cantidad debe ser mayor que cero.");
        if (costo < 0) return Result.Fallo("El costo no puede ser negativo.");

        try
        {
            var producto = UoW.Productos.ObtenerBloqueado(productoId)
                ?? throw new InvalidOperationException("No se encontró el producto.");
            var deposito = UoW.Depositos.ObtenerBloqueado(depositoId)
                ?? throw new InvalidOperationException("No se encontró el depósito.");
            if (!deposito.Activo) throw new InvalidOperationException("El depósito no está activo.");

            var importe = R2(cantidad);
            var lote = UoW.Lotes.Agregar(new Lote
            {
                ProductoId = productoId, DepositoId = depositoId,
                Codigo = (codigo ?? string.Empty).Trim(), Cantidad = importe,
                Costo = R2(costo), Vencimiento = vencimiento
            });

            var anterior = R2(producto.Stock);
            var posterior = R2(anterior + importe);
            producto.Stock = posterior;
            UoW.Productos.Actualizar(producto);
            UoW.MovimientosStock.Agregar(new MovimientoStock
            {
                ProductoId = productoId, Fecha = Reloj.Ahora, Tipo = TipoMovimientoStock.Entrada,
                Cantidad = importe, StockAnterior = anterior, StockPosterior = posterior,
                Motivo = "Ingreso de lote " + lote.Codigo, Documento = lote.Codigo,
                DepositoId = depositoId, LoteId = lote.Id, UsuarioId = UsuarioId
            });

            Auditar(Modulo.Inventario, Accion.Crear, "Lote", lote.Id,
                $"{lote.Codigo} · {importe:N2} en {deposito.Nombre}");
            UoW.GuardarCambios();
            return Result.Ok();
        }
        catch (InvalidOperationException ex)
        {
            UoW.DescartarCambios();
            return Result.Fallo(ex.Message);
        }
    }

    /// <summary>
    /// Toma física: compara el conteo declarado con el saldo del depósito y genera un
    /// ajuste por diferencia en una sola transacción. El stock global se corrige por la
    /// misma diferencia, de modo que el depósito y el maestro sigan cuadrando.
    /// Repetir la misma toma no genera movimientos nuevos (diferencia cero).
    /// </summary>
    public Result<ResultadoToma> TomarInventario(int depositoId, IReadOnlyList<ConteoProducto> conteos,
        string documento)
    {
        var autorizacion = Autorizar(Modulo.Inventario, Accion.Crear);
        if (!autorizacion) return Result<ResultadoToma>.Fallo(autorizacion.Error);
        if (conteos.Count == 0)
            return Result<ResultadoToma>.Fallo("Cargue al menos un producto en el conteo.");
        if (conteos.Any(c => c.Cantidad < 0))
            return Result<ResultadoToma>.Fallo("Los conteos no pueden ser negativos.");
        if (conteos.Select(c => c.ProductoId).Distinct().Count() != conteos.Count)
            return Result<ResultadoToma>.Fallo("Hay productos repetidos en el conteo.");

        try
        {
            var deposito = UoW.Depositos.ObtenerBloqueado(depositoId)
                ?? throw new InvalidOperationException("No se encontró el depósito.");
            if (!deposito.Activo) throw new InvalidOperationException("El depósito no está activo.");

            string doc = string.IsNullOrWhiteSpace(documento)
                ? "INV-" + Reloj.Hoy.ToString("yyyyMMdd")
                : documento.Trim();
            var ajustes = new List<AjusteConteo>();

            foreach (var conteo in conteos)
            {
                var producto = UoW.Productos.ObtenerBloqueado(conteo.ProductoId)
                    ?? throw new InvalidOperationException("Uno de los productos no existe.");
                if (!producto.Activo)
                    throw new InvalidOperationException("El producto " + producto.Nombre + " está inactivo.");

                decimal anterior = SaldosPorDeposito(producto.Id).GetValueOrDefault(depositoId);
                decimal diferencia = R2(conteo.Cantidad - anterior);
                if (diferencia == 0m)
                {
                    ajustes.Add(new AjusteConteo(producto.Id, producto.Codigo, producto.Nombre,
                        anterior, anterior, 0m));
                    continue;
                }

                UoW.MovimientosStock.Agregar(new MovimientoStock
                {
                    ProductoId = producto.Id, Fecha = Reloj.Ahora,
                    Tipo = diferencia > 0 ? TipoMovimientoStock.Entrada : TipoMovimientoStock.Salida,
                    Cantidad = Math.Abs(diferencia), StockAnterior = R2(anterior),
                    StockPosterior = R2(conteo.Cantidad),
                    Motivo = "Toma física (" + (diferencia > 0 ? "sobrante" : "faltante") + ")",
                    Documento = doc, DepositoId = depositoId, UsuarioId = UsuarioId
                });
                decimal global = R2(producto.Stock + diferencia);
                if (global < 0m) throw new InvalidOperationException("El ajuste dejaría stock global negativo.");
                producto.Stock = global;
                UoW.Productos.Actualizar(producto);

                ajustes.Add(new AjusteConteo(producto.Id, producto.Codigo, producto.Nombre,
                    anterior, conteo.Cantidad, diferencia));
            }

            Auditar(Modulo.Inventario, Accion.Crear, "TomaInventario", depositoId,
                doc + " · " + ajustes.Count(a => a.Diferencia != 0) + " ajustes en " + deposito.Nombre);
            UoW.GuardarCambios();
            return Result<ResultadoToma>.Ok(new ResultadoToma(doc, depositoId, ajustes));
        }
        catch (InvalidOperationException ex)
        {
            UoW.DescartarCambios();
            return Result<ResultadoToma>.Fallo(ex.Message);
        }
    }

    /// <summary>
    /// LIMITACIÓN HONESTA: los lotes se registran para trazabilidad pero NO se descuentan
    /// automáticamente de las ventas. El stock global sigue gobernado por MovimientoStock;
    /// consumir un lote concreto requiere una decisión explícita (FEFO) aún no implementada.
    /// </summary>
    public IReadOnlyList<Deposito> Depositos() => Autorizar(Modulo.Inventario, Accion.Leer)
        ? UoW.Depositos.Listar().OrderBy(d => d.Codigo).ToList() : Array.Empty<Deposito>();

    public IReadOnlyList<Lote> Lotes(int? productoId) =>
        !Autorizar(Modulo.Inventario, Accion.Leer) ? Array.Empty<Lote>() :
        UoW.Lotes.Listar()
            .Where(l => !productoId.HasValue || l.ProductoId == productoId.Value)
            .OrderBy(l => l.Codigo).ThenBy(l => l.Id).ToList();

    public IReadOnlyList<StockDeposito> StockPorDeposito(int productoId) =>
        !Autorizar(Modulo.Inventario, Accion.Leer) ? Array.Empty<StockDeposito>() :
        SaldosPorDeposito(productoId)
            .OrderBy(par => par.Key)
            .Select(par => new StockDeposito(par.Key,
                UoW.Depositos.Obtener(par.Key)?.Nombre ?? "(depósito desconocido)", par.Value))
            .ToList();

    /// <summary>
    /// Entradas y ajustes suman; salidas restan. Si el stock del maestro supera lo que
    /// explican los movimientos (datos heredados), el excedente se imputa al depósito principal.
    /// </summary>
    private Dictionary<int, decimal> SaldosPorDeposito(int productoId)
    {
        var saldos = new Dictionary<int, decimal>();
        var movimientos = UoW.MovimientosStock.Listar()
            .Where(m => m.ProductoId == productoId)
            .ToList();

        foreach (var movimiento in movimientos)
        {
            var signo = movimiento.Tipo == TipoMovimientoStock.Salida ? -1m : 1m;
            saldos.TryGetValue(movimiento.DepositoId, out var actual);
            saldos[movimiento.DepositoId] = R2(actual + signo * movimiento.Cantidad);
        }

        var producto = UoW.Productos.Obtener(productoId);
        var totalMovimientos = R2(saldos.Values.Sum());
        var stockBase = producto == null ? 0m : R2(producto.Stock - totalMovimientos);
        if (stockBase > 0m)
        {
            var principal = DepositoPrincipal();
            if (principal != null)
                saldos[principal.Id] = R2(saldos.GetValueOrDefault(principal.Id) + stockBase);
        }
        return saldos;
    }

    private Deposito? DepositoPrincipal()
    {
        var activos = UoW.Depositos.Listar().Where(d => d.Activo).ToList();
        return activos.FirstOrDefault(d => d.Codigo.Equals("PRINCIPAL", StringComparison.OrdinalIgnoreCase))
            ?? activos.OrderBy(d => d.Id).FirstOrDefault();
    }
}

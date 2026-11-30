using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

/// <summary>
/// Ciclo de ventas: presupuesto → pedido → factura → remito.
/// La factura se delega a <see cref="FacturaService"/> para que el stock, la
/// cuenta de cliente, el asiento y la numeración legacy se registren una sola vez.
/// Los documentos sólo agregan trazabilidad: presupuestos y pedidos no mueven
/// stock, y el remito acompaña a una factura ya emitida.
/// </summary>
public sealed class DocumentosService : ServicioBase
{
    private static readonly object CandadoNumeracion = new();
    private readonly FacturaService _facturas;

    public DocumentosService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj,
        FacturaService facturas) : base(uow, usuario, reloj) => _facturas = facturas;

    public IReadOnlyList<DocumentoComercial> Listar(TipoDocumento? tipo = null, string? filtro = null)
    {
        if (!Autorizar(Modulo.Facturacion, Accion.Leer)) return Array.Empty<DocumentoComercial>();
        string texto = (filtro ?? string.Empty).Trim();
        return UoW.Documentos.Listar()
            .Where(d => !tipo.HasValue || d.Tipo == tipo.Value)
            .Where(d => texto.Length == 0 || d.Numero.Contains(texto, StringComparison.OrdinalIgnoreCase)
                || d.ClienteNombre.Contains(texto, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(d => d.Fecha).ThenByDescending(d => d.Id).ToList();
    }

    public DocumentoComercial? Obtener(int id) =>
        Autorizar(Modulo.Facturacion, Accion.Leer) ? UoW.Documentos.Obtener(id) : null;

    public DocumentoComercial? RemitoDeFactura(int facturaId) => UoW.Documentos.Listar()
        .FirstOrDefault(d => d.Tipo == TipoDocumento.Remito && d.FacturaId == facturaId
            && d.Estado != EstadoDocumento.Anulado);

    public Result<DocumentoComercial> Crear(DocumentoComercial documento, string clienteNombre)
    {
        var autorizacion = Autorizar(Modulo.Facturacion, Accion.Crear);
        if (!autorizacion) return Result<DocumentoComercial>.Fallo(autorizacion.Error);

        if (documento.Tipo == TipoDocumento.Remito)
            return Result<DocumentoComercial>.Fallo(
                "El remito se genera desde una factura; use la opción correspondiente.");
        if (UoW.Clientes.Obtener(documento.ClienteId) == null)
            return Result<DocumentoComercial>.Fallo("Debe seleccionar un cliente válido.");
        if (!CondicionesPago.Existe(documento.CondicionPago))
            return Result<DocumentoComercial>.Fallo("La condición de pago seleccionada no es válida.");
        if (documento.Items.Count == 0)
            return Result<DocumentoComercial>.Fallo("El documento debe tener al menos un ítem.");
        if (documento.Fecha.Date > Reloj.Hoy)
            return Result<DocumentoComercial>.Fallo("No se puede emitir con fecha futura.");
        if (documento.Vencimiento.HasValue && documento.Vencimiento.Value.Date < documento.Fecha.Date)
            return Result<DocumentoComercial>.Fallo("El vencimiento no puede ser anterior a la fecha.");

        var validacion = CalcularTotales(documento);
        if (!validacion) return Result<DocumentoComercial>.Fallo(validacion.Error);

        UoW.BloquearNumeracion("documento-" + documento.Tipo + "-" + Reloj.Hoy.Year);
        documento.Numero = SiguienteNumero(documento.Tipo);
        documento.Fecha = documento.Fecha.Date;
        documento.ClienteNombre = clienteNombre;
        documento.Estado = documento.Tipo == TipoDocumento.Presupuesto
            ? EstadoDocumento.Vigente : EstadoDocumento.Pendiente;
        documento.OrigenId = null;
        documento.FacturaId = null;

        try
        {
            UoW.Documentos.Agregar(documento);
            Auditar(Modulo.Facturacion, Accion.Crear, documento.Tipo.ToString(), documento.Id,
                documento.Numero + " · " + documento.Total.ToString("C2"));
            UoW.GuardarCambios();
            return Result<DocumentoComercial>.Ok(documento);
        }
        catch (InvalidOperationException ex)
        {
            UoW.DescartarCambios();
            return Result<DocumentoComercial>.Fallo(ex.Message);
        }
    }

    public Result<DocumentoComercial> Aceptar(int id)
    {
        var autorizacion = Autorizar(Modulo.Facturacion, Accion.Editar);
        if (!autorizacion) return Result<DocumentoComercial>.Fallo(autorizacion.Error);

        var presupuesto = UoW.Documentos.Obtener(id);
        if (presupuesto == null)
            return Result<DocumentoComercial>.Fallo("No se encontró el presupuesto.");
        if (presupuesto.Tipo != TipoDocumento.Presupuesto)
            return Result<DocumentoComercial>.Fallo("Sólo se pueden aceptar presupuestos.");
        if (presupuesto.Estado != EstadoDocumento.Vigente)
            return Result<DocumentoComercial>.Fallo("El presupuesto ya fue aceptado, rechazado o anulado.");

        UoW.BloquearNumeracion("documento-" + TipoDocumento.Pedido + "-" + Reloj.Hoy.Year);
        var pedido = Copiar(presupuesto, TipoDocumento.Pedido);
        pedido.Estado = EstadoDocumento.Pendiente;
        pedido.OrigenId = presupuesto.Id;
        pedido.Vencimiento = null;
        pedido.Numero = SiguienteNumero(TipoDocumento.Pedido);

        try
        {
            presupuesto.Estado = EstadoDocumento.Aceptado;
            UoW.Documentos.Actualizar(presupuesto);
            UoW.Documentos.Agregar(pedido);
            Auditar(Modulo.Facturacion, Accion.Crear, TipoDocumento.Pedido.ToString(), pedido.Id,
                "Desde presupuesto " + presupuesto.Numero);
            UoW.GuardarCambios();
            return Result<DocumentoComercial>.Ok(pedido);
        }
        catch (InvalidOperationException ex)
        {
            UoW.DescartarCambios();
            return Result<DocumentoComercial>.Fallo(ex.Message);
        }
    }

    public Result<Factura> Facturar(int id)
    {
        var autorizacion = Autorizar(Modulo.Facturacion, Accion.Crear);
        if (!autorizacion) return Result<Factura>.Fallo(autorizacion.Error);

        var pedido = UoW.Documentos.Obtener(id);
        if (pedido == null) return Result<Factura>.Fallo("No se encontró el pedido.");
        if (pedido.Tipo != TipoDocumento.Pedido)
            return Result<Factura>.Fallo("Sólo se pueden facturar pedidos.");
        if (pedido.Estado != EstadoDocumento.Pendiente)
            return Result<Factura>.Fallo("El pedido ya fue facturado, rechazado o anulado.");
        var cliente = UoW.Clientes.Obtener(pedido.ClienteId);
        if (cliente == null) return Result<Factura>.Fallo("El cliente del pedido ya no existe.");

        var factura = new Factura
        {
            ClienteId = pedido.ClienteId,
            ClienteNombre = pedido.ClienteNombre,
            Fecha = Reloj.Hoy,
            CondicionPago = pedido.CondicionPago,
            FormaPago = pedido.FormaPago,
            Observaciones = "Pedido " + pedido.Numero
                + (string.IsNullOrWhiteSpace(pedido.Observaciones) ? string.Empty : " · " + pedido.Observaciones)
        };
        foreach (var item in pedido.Items)
            factura.Items.Add(new FacturaItem
            {
                ProductoId = item.ProductoId, Codigo = item.Codigo, Descripcion = item.Descripcion,
                Cantidad = item.Cantidad, PrecioUnitario = item.PrecioUnitario,
                Descuento = item.Descuento, AlicuotaIva = item.AlicuotaIva
            });

        // Estado anticipado: FacturaService guarda toda la unidad de trabajo en
        // una sola transacción. Si falla, se restaura antes de devolver el error.
        pedido.Estado = EstadoDocumento.Facturado;
        var resultado = _facturas.Crear(factura, pedido.ClienteNombre);
        if (!resultado)
        {
            pedido.Estado = EstadoDocumento.Pendiente;
            return Result<Factura>.Fallo(resultado.Error);
        }

        pedido.FacturaId = factura.Id;
        UoW.Documentos.Actualizar(pedido);
        Auditar(Modulo.Facturacion, Accion.Editar, TipoDocumento.Pedido.ToString(), pedido.Id,
            "Facturado con " + factura.Numero);
        UoW.GuardarCambios();
        return Result<Factura>.Ok(factura);
    }

    public Result<DocumentoComercial> GenerarRemito(int facturaId)
    {
        var autorizacion = Autorizar(Modulo.Facturacion, Accion.Crear);
        if (!autorizacion) return Result<DocumentoComercial>.Fallo(autorizacion.Error);

        var existente = RemitoDeFactura(facturaId);
        if (existente != null) return Result<DocumentoComercial>.Ok(existente);

        var factura = UoW.Facturas.Obtener(facturaId);
        if (factura == null) return Result<DocumentoComercial>.Fallo("No se encontró la factura.");
        if (factura.Estado == EstadoComprobante.Anulada)
            return Result<DocumentoComercial>.Fallo("No se puede remitir una factura anulada.");

        UoW.BloquearNumeracion("documento-" + TipoDocumento.Remito + "-" + Reloj.Hoy.Year);
        var remito = new DocumentoComercial
        {
            Tipo = TipoDocumento.Remito, Fecha = Reloj.Hoy, ClienteId = factura.ClienteId,
            ClienteNombre = factura.ClienteNombre, Estado = EstadoDocumento.Pendiente,
            FacturaId = factura.Id, CondicionPago = factura.CondicionPago,
            FormaPago = factura.FormaPago,
            Observaciones = "Entrega de la factura " + factura.Numero
        };
        foreach (var item in factura.Items)
            remito.Items.Add(new DocumentoItem
            {
                ProductoId = item.ProductoId, Codigo = item.Codigo, Descripcion = item.Descripcion,
                Cantidad = item.Cantidad, PrecioUnitario = item.PrecioUnitario,
                Descuento = item.Descuento, AlicuotaIva = item.AlicuotaIva
            });
        var validacion = CalcularTotales(remito);
        if (!validacion) return Result<DocumentoComercial>.Fallo(validacion.Error);
        remito.Numero = SiguienteNumero(TipoDocumento.Remito);

        try
        {
            UoW.Documentos.Agregar(remito);
            Auditar(Modulo.Facturacion, Accion.Crear, TipoDocumento.Remito.ToString(), remito.Id,
                "Factura " + factura.Numero);
            UoW.GuardarCambios();
            return Result<DocumentoComercial>.Ok(remito);
        }
        catch (InvalidOperationException ex)
        {
            UoW.DescartarCambios();
            return Result<DocumentoComercial>.Fallo(ex.Message);
        }
    }

    public Result Rechazar(int id)
    {
        var autorizacion = Autorizar(Modulo.Facturacion, Accion.Editar);
        if (!autorizacion) return autorizacion;

        var documento = UoW.Documentos.Obtener(id);
        if (documento == null) return Result.Fallo("No se encontró el documento.");
        if (documento.Estado != EstadoDocumento.Vigente && documento.Estado != EstadoDocumento.Pendiente)
            return Result.Fallo("El documento ya está cerrado.");
        documento.Estado = EstadoDocumento.Rechazado;
        UoW.Documentos.Actualizar(documento);
        Auditar(Modulo.Facturacion, Accion.Editar, documento.Tipo.ToString(), documento.Id,
            "Rechazo de " + documento.Numero);
        UoW.GuardarCambios();
        return Result.Ok();
    }

    public Result Anular(int id)
    {
        var autorizacion = Autorizar(Modulo.Facturacion, Accion.Anular);
        if (!autorizacion) return autorizacion;

        var documento = UoW.Documentos.Obtener(id);
        if (documento == null) return Result.Fallo("No se encontró el documento.");
        if (documento.Estado == EstadoDocumento.Anulado) return Result.Fallo("El documento ya está anulado.");
        if (documento.Estado == EstadoDocumento.Facturado)
        {
            var aprobacion = Autorizar(Modulo.Facturacion, Accion.Aprobar);
            if (!aprobacion) return aprobacion;
            Auditar(Modulo.Facturacion, Accion.Aprobar, documento.Tipo.ToString(), documento.Id,
                "Aprobación para anular el documento facturado " + documento.Numero);
        }
        // Ningún documento mueve stock por sí mismo: el remito acompaña a la
        // factura y el pedido fue facturado por FacturaService. Anular aquí no
        // revierte inventario; se hace desde la factura correspondiente.
        documento.Estado = EstadoDocumento.Anulado;
        UoW.Documentos.Actualizar(documento);
        Auditar(Modulo.Facturacion, Accion.Anular, documento.Tipo.ToString(), documento.Id,
            "Anulación de " + documento.Numero);
        UoW.GuardarCambios();
        return Result.Ok();
    }

    private Result CalcularTotales(DocumentoComercial documento)
    {
        foreach (var item in documento.Items)
        {
            if (item.Cantidad <= 0) return Result.Fallo("La cantidad de cada ítem debe ser mayor que cero.");
            if (item.PrecioUnitario < 0) return Result.Fallo("El precio unitario no puede ser negativo.");
            item.Subtotal = R2(item.Cantidad * item.PrecioUnitario - item.Descuento);
        }
        documento.Subtotal = R2(documento.Items.Sum(i => i.Subtotal));
        documento.Descuento = R2(documento.Items.Sum(i => i.Descuento));
        documento.TotalIva = R2(documento.Items.Sum(i => i.Subtotal * i.AlicuotaIva / 100m));
        documento.Total = R2(documento.Subtotal + documento.TotalIva);
        if (documento.Total <= 0) return Result.Fallo("El total del documento debe ser mayor que cero.");
        return Result.Ok();
    }

    private static DocumentoComercial Copiar(DocumentoComercial origen, TipoDocumento tipo)
    {
        var copia = new DocumentoComercial
        {
            Tipo = tipo, Fecha = origen.Fecha, ClienteId = origen.ClienteId,
            ClienteNombre = origen.ClienteNombre, CondicionPago = origen.CondicionPago,
            FormaPago = origen.FormaPago, Observaciones = origen.Observaciones,
            Subtotal = origen.Subtotal, Descuento = origen.Descuento,
            TotalIva = origen.TotalIva, Total = origen.Total
        };
        foreach (var item in origen.Items)
            copia.Items.Add(new DocumentoItem
            {
                ProductoId = item.ProductoId, Codigo = item.Codigo, Descripcion = item.Descripcion,
                Cantidad = item.Cantidad, PrecioUnitario = item.PrecioUnitario,
                Descuento = item.Descuento, AlicuotaIva = item.AlicuotaIva, Subtotal = item.Subtotal
            });
        return copia;
    }

    /// <summary>Secuencia por tipo y año; no afecta la numeración histórica de facturas.</summary>
    private string SiguienteNumero(TipoDocumento tipo)
    {
        lock (CandadoNumeracion)
        {
            string prefijo = tipo switch
            {
                TipoDocumento.Presupuesto => "PRES-",
                TipoDocumento.Pedido => "PED-",
                _ => "REM-"
            };
            prefijo += Reloj.Hoy.Year + "-";
            int maximo = UoW.Documentos.Listar()
                .Where(d => d.Tipo == tipo && d.Numero.StartsWith(prefijo, StringComparison.Ordinal))
                .Select(d => d.Numero[prefijo.Length..])
                .Where(s => int.TryParse(s, out _))
                .Select(int.Parse)
                .DefaultIfEmpty(0).Max();
            return prefijo + (maximo + 1).ToString("D4");
        }
    }
}

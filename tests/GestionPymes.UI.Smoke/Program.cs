using System.Collections;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using GestionPymes.Application.Abstractions;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain;
using GestionPymes.Domain.Common;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;
using GestionPymes.Infrastructure.Persistencia;
using GestionPymes.Infrastructure.Seguridad;
using GestionPymes.Infrastructure.Tiempo;
using GestionPymes.UI;
using GestionPymes.UI.Impresion;

int fallos = 0;
ContextoEmpresa.Restablecer();
string archivo = Path.Combine(Path.GetTempPath(), "gp-smoke-" + Guid.NewGuid().ToString("N") + ".json");
IUnitOfWork uow = new UnidadDeTrabajoMemoria(archivo);
IClock reloj = new RelojSistema();
IPasswordHasher hasher = new PasswordHasher();
var sesion = new SesionActual();
var app = new ServiciosApp(uow, sesion, reloj, hasher);
sesion.Iniciar(new Usuario { Id = 1, Nombre = "Smoke", Rol = Rol.Administrador });

void Verificar(string nombre, bool condicion)
{
    Console.WriteLine((condicion ? "PASS  " : "FAIL  ") + nombre);
    if (!condicion) fallos++;
}

try
{
    var hilo = new Thread(() =>
    {
        void Probar(string nombre, Func<Control> fabrica)
        {
            try
            {
                using var control = fabrica();
                control.CreateControl();
                Console.WriteLine("PASS  " + nombre);
            }
            catch (Exception ex)
            {
                fallos++;
                Console.WriteLine("FAIL  " + nombre + " -> " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        Probar("DashboardControl", () => new DashboardControl(app));
        Probar("CrudControl<Cliente>", () => CrudControl<Cliente>.ParaClientes(app));
        Probar("CrudControl<Proveedor>", () => CrudControl<Proveedor>.ParaProveedores(app));
        Probar("CrudControl<Producto>", () => CrudControl<Producto>.ParaProductos(app));
        Probar("InventarioControl", () => new InventarioControl(app));
        Probar("TomaInventarioControl", () => new TomaInventarioControl(app));
        Probar("FacturasControl", () => new FacturasControl(app));
        Probar("DocumentosControl", () => new DocumentosControl(app));
        Probar("MostradorControl", () => new MostradorControl(app));
        Probar("ComprasControl", () => new ComprasControl(app));
        Probar("CuentasControl", () => new CuentasControl(app));
        Probar("ReportesControl", () => new ReportesControl(app));
        Probar("BusquedaGlobalControl", () => new BusquedaGlobalControl(app));
        Probar("ExportacionControl", () => new ExportacionControl(app));
        Probar("ImportacionControl", () => new ImportacionControl(app));
        Probar("UsuariosControl", () => new UsuariosControl(app));
        Probar("AuditoriaControl", () => new AuditoriaControl(app));
        Probar("ConfiguracionControl", () => new ConfiguracionControl(app));
        Probar("EmpresasControl", () => new EmpresasControl(app));
        Probar("ElectronicaControl", () => new ElectronicaControl(app));
        Probar("ContabilidadControl", () => new ContabilidadControl(app));
        Probar("TesoreriaControl", () => new TesoreriaControl(app));
        Probar("SucursalesControl", () => new SucursalesControl(app));
        Probar("ReportesAvanzadosControl", () => new ReportesAvanzadosControl(app));
        Probar("FormBackupProgramado", () => new FormBackupProgramado(app));
        Probar("FacturaEditor", () => new FacturaEditor(app));
        Probar("CompraEditor", () => new CompraEditor(app));
        Probar("FormPrincipal", () => new FormPrincipal(app));

        void VerificarEstilo(string nombre, Func<Control> fabrica, params string[] campos)
        {
            using var control = fabrica();
            control.CreateControl();
            bool ok = campos.All(campo =>
            {
                var grilla = (DataGridView)Campo(control, campo);
                return grilla.ReadOnly
                    && !grilla.RowHeadersVisible
                    && !grilla.AllowUserToAddRows
                    && grilla.SelectionMode == DataGridViewSelectionMode.FullRowSelect
                    && grilla.ColumnHeadersDefaultCellStyle.BackColor != System.Drawing.Color.White
                    && grilla.AlternatingRowsDefaultCellStyle.BackColor != System.Drawing.Color.White;
            });
            Verificar("Estilo grilla " + nombre, ok);
        }

        VerificarEstilo("DashboardControl", () => new DashboardControl(app), "_grilla");
        VerificarEstilo("CrudControl<Cliente>", () => CrudControl<Cliente>.ParaClientes(app), "_grid");
        VerificarEstilo("CrudControl<Producto>", () => CrudControl<Producto>.ParaProductos(app), "_grid");
        VerificarEstilo("FacturasControl", () => new FacturasControl(app), "_grilla");
        VerificarEstilo("MostradorControl", () => new MostradorControl(app), "_grilla");
        VerificarEstilo("ComprasControl", () => new ComprasControl(app), "_grilla");
        VerificarEstilo("InventarioControl", () => new InventarioControl(app), "_grilla");
        VerificarEstilo("TomaInventarioControl", () => new TomaInventarioControl(app), "_grilla");
        VerificarEstilo("CuentasControl", () => new CuentasControl(app), "_grilla", "_vencimientos", "_antiguedad");
        VerificarEstilo("UsuariosControl", () => new UsuariosControl(app), "_grilla");
        VerificarEstilo("AuditoriaControl", () => new AuditoriaControl(app), "_grilla");
        VerificarEstilo("ElectronicaControl", () => new ElectronicaControl(app), "_grilla");
        VerificarEstilo("ContabilidadControl", () => new ContabilidadControl(app), "_grilla");
        VerificarEstilo("TesoreriaControl", () => new TesoreriaControl(app),
            "_grillaCajas", "_grillaMovimientos", "_grillaArqueos", "_grillaBancos", "_grillaTarjetas");
        VerificarEstilo("SucursalesControl", () => new SucursalesControl(app), "_grilla");
        VerificarEstilo("ReportesControl", () => new ReportesControl(app), "_grilla");
        VerificarEstilo("ReportesAvanzadosControl", () => new ReportesAvanzadosControl(app), "_resultados", "_guardados");
        VerificarEstilo("FacturaEditor", () => new FacturaEditor(app), "_items");
        VerificarEstilo("CompraEditor", () => new CompraEditor(app), "_items");

        // --- Flujo E2E: interacción real con los controles ---
        using var clientesUi = CrudControl<Cliente>.ParaClientes(app);
        clientesUi.CreateControl();
        var camposCliente = Campos(clientesUi);
        Escribir(camposCliente["RazonSocial"], "Cliente QA E2E");
        Escribir(camposCliente["Documento"], "DOC-E2E-001");
        Escribir(camposCliente["Telefono"], "555-0100");
        Escribir(camposCliente["Activo"], "true");
        boton(clientesUi, "Guardar").PerformClick();
        var cliente = app.Clientes.Listar().FirstOrDefault(c => c.RazonSocial == "Cliente QA E2E");

        using var productosUi = CrudControl<Producto>.ParaProductos(app);
        productosUi.CreateControl();
        var camposProducto = Campos(productosUi);
        Escribir(camposProducto["Codigo"], "SKU-E2E-001");
        Escribir(camposProducto["Nombre"], "Producto QA E2E");
        Escribir(camposProducto["PrecioVenta"], "150");
        Escribir(camposProducto["Stock"], "10");
        Escribir(camposProducto["AlicuotaIva"], "21");
        Escribir(camposProducto["Activo"], "true");
        boton(productosUi, "Guardar").PerformClick();
        var producto = app.Productos.Listar().FirstOrDefault(p => p.Codigo == "SKU-E2E-001");

        Verificar("E2E alta de cliente y producto desde la UI", cliente != null && producto != null);
        if (cliente == null || producto == null) return;

        using (var empresasUi = new EmpresasControl(app))
        {
            empresasUi.Show(); // fuerza el binding de la lista antes de crear
            Escribir((Control)Campo(empresasUi, "_nombre"), "Empresa Smoke");
            ((Button)Campo(empresasUi, "_crear")).PerformClick();
        }
        Verificar("E2E alta de empresa desde la UI",
            app.Empresas.ListarActivas().Any(e => e.Nombre == "Empresa Smoke"));

        using (var busquedaUi = new BusquedaGlobalControl(app))
        {
            busquedaUi.Show();
            Escribir((Control)Campo(busquedaUi, "_texto"), "E2E");
            boton(busquedaUi, "Buscar").PerformClick();
            var grillaBusqueda = (DataGridView)Campo(busquedaUi, "_grilla");
            Verificar("E2E búsqueda global desde la UI", grillaBusqueda.Rows.Count > 0);
        }

        using var editor = new FacturaEditor(app);
        editor.Show(); // fuerza el binding del DataSource antes de seleccionar
        ((ComboBox)Campo(editor, "_cliente")).SelectedIndex = 0;
        ((ComboBox)Campo(editor, "_producto")).SelectedIndex = 0;
        ((NumericUpDown)Campo(editor, "_cantidad")).Value = 2m;
        ((NumericUpDown)Campo(editor, "_precio")).Value = 150m;
        ((NumericUpDown)Campo(editor, "_iva")).Value = 21m;
        var botonAgregar = boton(editor, "Agregar ítem");
        botonAgregar.CreateControl();
        botonAgregar.PerformClick();
        boton(editor, "Guardar factura").PerformClick();
        var factura = app.Facturas.Listar().FirstOrDefault(f => f.ClienteId == cliente.Id);
        Verificar("E2E factura creada desde FacturaEditor", factura != null && factura.Items.Count == 1);
        Verificar("E2E stock descontado por la factura", app.Productos.Obtener(producto.Id)!.Stock == 8m);
        if (factura == null) return;

        var emision = app.Electronica.EmitirFactura(factura.Id);
        var comprobante = app.Electronica.Listar().FirstOrDefault(c => c.FacturaId == factura.Id);
        var matrizQr = QrComprobante.Matriz(comprobante?.QR);
        Verificar("E2E factura electrónica con letra y QR imprimible",
            emision.Exito && comprobante?.Letra == LetraComprobante.C
            && matrizQr != null && matrizQr.Length > 0);

        using var cerrador = new CerradorMensajes("Facturación");
        using var contenedor = new Form { Size = new Size(1000, 700) };
        contenedor.Show();
        using var facturasUi = new FacturasControl(app); // se crea con la factura ya persistida
        contenedor.Controls.Add(facturasUi);
        contenedor.Controls.Add(facturasUi);
        facturasUi.CreateControl();
        contenedor.PerformLayout();
        facturasUi.PerformLayout();
        facturasUi.Refresh();
        Application.DoEvents();
        var grilla = (DataGridView)Campo(facturasUi, "_grilla");
        var fila = grilla.Rows.Cast<DataGridViewRow>()
            .FirstOrDefault(r => r.Cells["Id"].Value is int id && id == factura.Id);
        if (fila != null) grilla.CurrentCell = fila.Cells["Id"];
        boton(facturasUi, "Marcar pagada").PerformClick();
        Verificar("E2E cobro desde FacturasControl",
            app.Facturas.Obtener(factura.Id)!.Estado == EstadoComprobante.Pagada);
        boton(facturasUi, "Anular").PerformClick();
        Verificar("E2E anulación desde FacturasControl",
            app.Facturas.Obtener(factura.Id)!.Estado == EstadoComprobante.Anulada);
        Verificar("E2E stock restaurado tras anulación", app.Productos.Obtener(producto.Id)!.Stock == 10m);

        using var clave = new FormCambiarClave(app, obligatorio: false);
        clave.Show();
        Escribir((Control)Campo(clave, "_actual"), "Admin1234!");
        Escribir((Control)Campo(clave, "_nueva"), "Nueva12345!");
        Escribir((Control)Campo(clave, "_confirmar"), "Nueva12345!");
        boton(clave, "Guardar contraseña").PerformClick();
        Verificar("E2E cambio de contraseña desde FormCambiarClave",
            app.Auth.Iniciar("admin", "Nueva12345!") && !app.Auth.Iniciar("admin", "Admin1234!"));

        string rutaImport = Path.Combine(Path.GetTempPath(), "gp-smoke-" + Guid.NewGuid().ToString("N") + ".xlsx");
        try
        {
            XlsxSimple.Guardar(rutaImport, "Clientes", new List<IReadOnlyList<object?>>
            {
                new object?[] { "Razón social", "Documento" },
                new object?[] { "Cliente importado XLSX", "20-99999999-9" }
            });
            using var importacionUi = new ImportacionControl(app);
            importacionUi.Show();
            Escribir((Control)Campo(importacionUi, "_ruta"), rutaImport);
            boton(importacionUi, "Vista previa").PerformClick();
            boton(importacionUi, "Importar").PerformClick();
            Verificar("E2E importación de XLSX desde la UI",
                app.Clientes.Listar().Any(c => c.RazonSocial == "Cliente importado XLSX"));
        }
        finally
        {
            try { File.Delete(rutaImport); } catch (IOException) { }
        }

        string rutaPdf = Path.Combine(Path.GetTempPath(), "gp-smoke-" + Guid.NewGuid().ToString("N") + ".pdf");
        string rutaXlsx = Path.Combine(Path.GetTempPath(), "gp-smoke-" + Guid.NewGuid().ToString("N") + ".xlsx");
        try
        {
            PdfSimple.Guardar(rutaPdf, "Prueba", new[] { "Línea 1", "Línea 2" });
            XlsxSimple.Guardar(rutaXlsx, "Reporte", new List<IReadOnlyList<object?>>
            {
                new object?[] { "Producto", "Stock" },
                new object?[] { "QA E2E", 10m }
            });
            bool pdfOk = Encoding.ASCII.GetString(File.ReadAllBytes(rutaPdf), 0, 5) == "%PDF-";
            bool xlsxOk;
            using (var zip = ZipFile.OpenRead(rutaXlsx))
                xlsxOk = zip.GetEntry("xl/worksheets/sheet1.xml") != null;
            Verificar("E2E generación de PDF y Excel válidos", pdfOk && xlsxOk);
        }
        finally
        {
            try { File.Delete(rutaPdf); } catch (IOException) { }
            try { File.Delete(rutaXlsx); } catch (IOException) { }
        }

        string rutaFacturaPdf = Path.Combine(Path.GetTempPath(), "gp-smoke-" + Guid.NewGuid().ToString("N") + ".pdf");
        try
        {
            using var impresor = new ImpresorFactura(factura, app.Configuracion.Obtener(), comprobante);
            PdfSimple.Guardar(rutaFacturaPdf, factura.Numero, impresor.Lineas,
                QrComprobante.Matriz(comprobante?.QR));
            string contenido = Encoding.Latin1.GetString(File.ReadAllBytes(rutaFacturaPdf));
            Verificar("E2E PDF de factura con letra y QR vectorial",
                contenido.Contains(" re f", StringComparison.Ordinal)
                && impresor.Lineas.Any(l => l.Contains("Factura C", StringComparison.Ordinal)));
        }
        finally
        {
            try { File.Delete(rutaFacturaPdf); } catch (IOException) { }
        }

        using (var cerradorDocumentos = new CerradorMensajes("Documentos"))
        {
            using (var editorDocumento = new DocumentoEditor(app))
            {
                editorDocumento.Show();
                ((ComboBox)Campo(editorDocumento, "_cliente")).SelectedIndex = 0;
                ((ComboBox)Campo(editorDocumento, "_producto")).SelectedIndex = 0;
                ((NumericUpDown)Campo(editorDocumento, "_cantidad")).Value = 3m;
                ((NumericUpDown)Campo(editorDocumento, "_precio")).Value = 60m;
                ((NumericUpDown)Campo(editorDocumento, "_iva")).Value = 21m;
                var agregarItem = boton(editorDocumento, "Agregar ítem");
                agregarItem.CreateControl();
                agregarItem.PerformClick();
                boton(editorDocumento, "Guardar documento").PerformClick();
            }
            var presupuestoUi = app.Documentos.Listar(TipoDocumento.Presupuesto).FirstOrDefault();
            Verificar("E2E presupuesto creado desde DocumentoEditor", presupuestoUi != null);
            if (presupuestoUi == null) return;

            using var contenedorDocumentos = new Form { Size = new Size(1000, 700) };
            contenedorDocumentos.Show();
            using var documentosUi = new DocumentosControl(app);
            contenedorDocumentos.Controls.Add(documentosUi);
            documentosUi.CreateControl();
            contenedorDocumentos.PerformLayout();
            documentosUi.PerformLayout();
            Application.DoEvents();

            var grillaDocumentos = (DataGridView)Campo(documentosUi, "_grilla");
            void SeleccionarDocumento(int id)
            {
                var fila = grillaDocumentos.Rows.Cast<DataGridViewRow>()
                    .FirstOrDefault(r => r.Cells["Id"].Value is int valor && valor == id);
                if (fila != null) grillaDocumentos.CurrentCell = fila.Cells["Id"];
                Application.DoEvents();
            }

            SeleccionarDocumento(presupuestoUi.Id);
            boton(documentosUi, "Aceptar presupuesto").PerformClick();
            var pedidoUi = app.Documentos.Listar(TipoDocumento.Pedido).LastOrDefault();
            Verificar("E2E pedido generado desde DocumentosControl", pedidoUi != null
                && pedidoUi.OrigenId == presupuestoUi.Id);
            if (pedidoUi == null) return;

            SeleccionarDocumento(pedidoUi.Id);
            boton(documentosUi, "Facturar pedido").PerformClick();
            var pedidoFacturado = app.UoW.Documentos.Obtener(pedidoUi.Id);
            Verificar("E2E pedido facturado desde DocumentosControl",
                pedidoFacturado?.Estado == EstadoDocumento.Facturado && pedidoFacturado.FacturaId.HasValue);

            SeleccionarDocumento(pedidoUi.Id);
            boton(documentosUi, "Generar remito").PerformClick();
            var remitosUi = app.Documentos.Listar(TipoDocumento.Remito);
            Verificar("E2E remito generado sin descontar stock dos veces",
                remitosUi.Count == 1 && remitosUi[0].FacturaId == pedidoFacturado?.FacturaId
                && app.Productos.Obtener(producto.Id)!.Stock == 7m);
        }

        using (var cerradorMostrador = new CerradorMensajes("Mostrador"))
        {
            using var contenedorMostrador = new Form { Size = new Size(1000, 700) };
            contenedorMostrador.Show();
            using var mostradorUi = new MostradorControl(app);
            contenedorMostrador.Controls.Add(mostradorUi);
            mostradorUi.CreateControl();
            contenedorMostrador.PerformLayout();
            Application.DoEvents();

            Escribir((Control)Campo(mostradorUi, "_lector"), "SKU-E2E-001");
            boton(mostradorUi, "Leer código").PerformClick();
            var grillaMostrador = (DataGridView)Campo(mostradorUi, "_grilla");
            Verificar("E2E lector de códigos del mostrador", grillaMostrador.Rows.Count == 1);

            boton(mostradorUi, "Cobrar ticket").PerformClick();
            var ticketFactura = mostradorUi.UltimaFactura;
            Verificar("E2E venta de mostrador cobrada como factura C",
                ticketFactura != null && ticketFactura.Estado == EstadoComprobante.Pagada
                && ticketFactura.Letra == LetraComprobante.C
                && ticketFactura.CondicionPago == "Contado");
            Verificar("E2E mostrador descuenta el stock una sola vez",
                app.Productos.Obtener(producto.Id)!.Stock == 6m);

            string rutaTicket = Path.Combine(Path.GetTempPath(), "gp-smoke-ticket-" + Guid.NewGuid().ToString("N") + ".pdf");
            try
            {
                ImpresorTicket.GuardarPdf(ticketFactura!, rutaTicket);
                string contenidoTicket = Encoding.ASCII.GetString(File.ReadAllBytes(rutaTicket));
                var lineasTicket = ReglasTicket.LineasPara(ticketFactura!, "Empresa Smoke");
                Verificar("E2E ticket 80 mm con líneas del comprobante",
                    contenidoTicket.StartsWith("%PDF-", StringComparison.Ordinal)
                    && contenidoTicket.Contains("/MediaBox [0 0 250 560]", StringComparison.Ordinal)
                    && lineasTicket.Any(l => l.Contains("TOTAL", StringComparison.Ordinal))
                    && lineasTicket.All(l => l.Length <= ReglasTicket.Ancho));
            }
            finally
            {
                try { File.Delete(rutaTicket); } catch (IOException) { }
            }
        }

        using (var cuentasUi = new CuentasControl(app))
        {
            cuentasUi.CreateControl();
            var grillaAntiguedad = (DataGridView)Campo(cuentasUi, "_antiguedad");
            Verificar("E2E antigüedad de deuda desde CuentasControl", grillaAntiguedad.Rows.Count > 0);
        }

        using (var cerradorInventario = new CerradorMensajes("Inventario"))
        {
            using var tomaUi = new TomaInventarioControl(app);
            tomaUi.Show();
            ((ComboBox)Campo(tomaUi, "_deposito")).SelectedIndex = 0;
            var selectorProducto = (ComboBox)Campo(tomaUi, "_producto");
            selectorProducto.SelectedIndex = Enumerable.Range(0, selectorProducto.Items.Count)
                .First(i => ((Producto)selectorProducto.Items[i]!).Id == producto.Id);
            ((NumericUpDown)Campo(tomaUi, "_conteo")).Value = 4m;
            boton(tomaUi, "Agregar al conteo").PerformClick();
            var grillaConteo = (DataGridView)Campo(tomaUi, "_grilla");
            Verificar("E2E conteo físico cargado en TomaInventarioControl", grillaConteo.Rows.Count == 1);

            boton(tomaUi, "Aplicar toma").PerformClick();
            var toma = tomaUi.UltimaToma;
            Verificar("E2E toma física ajusta el stock desde la UI",
                toma != null && toma.Ajustes.Count == 1 && toma.Ajustes[0].Diferencia == -2m
                && app.Productos.Obtener(producto.Id)!.Stock == 4m);
        }

        using (var cerradorCompras = new CerradorMensajes("Compras"))
        {
            var proveedor = new Proveedor { RazonSocial = "Proveedor Smoke", Documento = "30-22222222-2" };
            var altaProveedor = app.Proveedores.Guardar(proveedor);
            Verificar("E2E alta de proveedor para retenciones", altaProveedor);
            if (altaProveedor)
            {
                var compra = new Compra
                {
                    ProveedorId = proveedor.Id, ProveedorNombre = proveedor.RazonSocial, Fecha = app.Reloj.Hoy
                };
                compra.Items.Add(new CompraItem
                {
                    ProductoId = producto.Id, Codigo = producto.Codigo, Descripcion = producto.Nombre,
                    Cantidad = 1m, PrecioUnitario = 100m
                });
                var altaCompra = app.Compras.Crear(compra, proveedor.RazonSocial);
                Verificar("E2E compra creada para pagar con retenciones", altaCompra);

                using var comprasUi = new ComprasControl(app);
                comprasUi.Show();
                var grillaCompras = (DataGridView)Campo(comprasUi, "_grilla");
                Verificar("E2E compra visible en ComprasControl",
                    grillaCompras.Rows.Count > 0
                    && grillaCompras.Rows[0].Cells["Id"].Value is int idCompra && idCompra == compra.Id);
                grillaCompras.CurrentCell = grillaCompras.Rows[0].Cells["Id"];
                ((CheckBox)Campo(comprasUi, "_retIva")).Checked = true;
                ((CheckBox)Campo(comprasUi, "_retIibb")).Checked = true;
                boton(comprasUi, "Pagar con retenciones").PerformClick();

                var compraPagada = app.Compras.Obtener(compra.Id)!;
                var retenidos = uow.MovimientosCuenta.Listar()
                    .Where(m => m.Comprobante == compra.Numero + "-RET").ToList();
                Verificar("E2E compra pagada con retenciones desde la UI",
                    compraPagada.Estado == EstadoComprobante.Pagada
                    && retenidos.Count == 2
                    && app.Cuentas.Saldo(TipoCuenta.Proveedor, proveedor.Id) == 0m);
            }
        }

        var cobro = app.Cuentas.Registrar(TipoCuenta.Cliente, cliente.Id, 25m,
            "Cobro smoke con recibo", "Efectivo", esCredito: true, comprobante: "RC-SMOKE-001");
        Verificar("E2E cobro registrado para el recibo", cobro);
        if (cobro)
        {
            using var cuentasReciboUi = new CuentasControl(app);
            cuentasReciboUi.Show();
            ((ComboBox)Campo(cuentasReciboUi, "_entidad")).SelectedValue = cliente.Id;
            Application.DoEvents();
            var grillaMovimientos = (DataGridView)Campo(cuentasReciboUi, "_grilla");
            var filaRecibo = grillaMovimientos.Rows.Cast<DataGridViewRow>()
                .FirstOrDefault(r => r.Cells["Comprobante"].Value as string == "RC-SMOKE-001");
            Verificar("E2E movimiento del recibo visible en CuentasControl", filaRecibo != null);
            if (filaRecibo != null)
            {
                grillaMovimientos.CurrentCell = filaRecibo.Cells["Id"];
                string rutaRecibo = Path.Combine(Path.GetTempPath(), "gp-smoke-recibo-"
                    + Guid.NewGuid().ToString("N") + ".pdf");
                try
                {
                    bool guardado = cuentasReciboUi.ImprimirReciboSeleccionado(rutaRecibo);
                    string contenidoRecibo = Encoding.ASCII.GetString(File.ReadAllBytes(rutaRecibo));
                    Verificar("E2E recibo 80 mm generado desde CuentasControl",
                        guardado && cuentasReciboUi.UltimoRecibo != null
                        && cuentasReciboUi.UltimoRecibo.Importe == 25m
                        && contenidoRecibo.StartsWith("%PDF-", StringComparison.Ordinal)
                        && contenidoRecibo.Contains("/MediaBox [0 0 250 560]", StringComparison.Ordinal)
                        && cuentasReciboUi.UltimoRecibo.Lineas.All(l => l.Length <= ReglasRecibo.Ancho));
                }
                finally
                {
                    try { File.Delete(rutaRecibo); } catch (IOException) { }
                }
            }
        }
    });
    hilo.SetApartmentState(ApartmentState.STA);
    hilo.Start();
    hilo.Join();
}
catch (Exception ex)
{
    fallos++;
    Console.WriteLine("FAIL  E2E -> " + ex.GetType().Name + ": " + ex.Message);
}
finally
{
    try { File.Delete(archivo); } catch (IOException) { }
}

Console.WriteLine("RESULTADO: " + (fallos == 0 ? "OK" : fallos + " fallos"));
return fallos == 0 ? 0 : 1;

static object Campo(object objeto, string nombre) =>
    objeto.GetType().GetField(nombre, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(objeto)!;

static Dictionary<string, Control> Campos(object crud) => (Dictionary<string, Control>)Campo(crud, "_controles");

static void Escribir(Control control, string valor)
{
    switch (control)
    {
        case TextBox texto: texto.Text = valor; break;
        case NumericUpDown numero: numero.Value = decimal.Parse(valor, System.Globalization.CultureInfo.InvariantCulture); break;
        case ComboBox combo: combo.Text = valor; break;
        case CheckBox casilla: casilla.Checked = bool.Parse(valor); break;
        default: throw new InvalidOperationException("Control no soportado: " + control.GetType().Name);
    }
}

static IEnumerable<Button> TodosLosBotones(Control raiz)
{
    foreach (Control control in raiz.Controls)
    {
        if (control is Button b) yield return b;
        foreach (var hijo in TodosLosBotones(control)) yield return hijo;
    }
}

static Button boton(Control raiz, string texto)
{
    foreach (Control control in raiz.Controls)
    {
        if (control is Button b && b.Text == texto) return b;
        try
        {
            var encontrado = boton(control, texto);
            if (encontrado != null) return encontrado;
        }
        catch (InvalidOperationException) { }
    }
    throw new InvalidOperationException("No se encontró el botón: " + texto);
}

/// <summary>Cierra los MessageBox modales que surgen al cobrar o anular, para que el flujo no se detenga.</summary>
internal sealed class CerradorMensajes : IDisposable
{
    private readonly Thread _hilo;
    private volatile bool _activo = true;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? clase, string? titulo);

    [DllImport("user32.dll")]
    private static extern IntPtr PostMessage(IntPtr ventana, uint mensaje, IntPtr w, IntPtr l);

    public CerradorMensajes(string titulo)
    {
        _hilo = new Thread(() =>
        {
            while (_activo)
            {
                IntPtr ventana = FindWindow("#32770", titulo);
                if (ventana != IntPtr.Zero) PostMessage(ventana, 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
                Thread.Sleep(25);
            }
        });
        _hilo.IsBackground = true;
        _hilo.Start();
    }

    public void Dispose()
    {
        _activo = false;
        _hilo.Join(1000);
    }
}

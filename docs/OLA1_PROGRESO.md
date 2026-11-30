# Ola 1 — esencial operativo: estado de la Ola 1

Fecha: 2026-11-30
Repositorio: `https://github.com/saucedocjuan/GestionPymes`
Rama local: `master`

Este documento registra el avance de la Ola 1 de `docs/GAP_SPEC_MODULOS.md`.
Todo se hizo en GestionPymes con PostgreSQL aislado en `127.0.0.1:55432`; no se
tocó GestionLogistica ni su rama de auditoría.

## Alcance completado

| Bloque | Resultado | Commit |
|---|---|---|
| Letras A/B/C derivadas de la condición fiscal del cliente | Implementado | `153e4c7` |
| Condiciones de pago Contado/30/60/90 días y vencimiento | Implementado | `153e4c7` |
| QR de AFIP impreso en comprobante y PDF vectorial | Implementado | `153e4c7` |
| Presupuesto → pedido → factura → remito con trazabilidad | Implementado | `fce4cc6` |
| Mostrador con lector de códigos y ticket 80 mm | Implementado | `87c23c5` |
| Límite de crédito y antigüedad de deuda por buckets | Implementado | `774bbfe` |
| Toma de inventario con conteo físico y ajustes | Implementado | `27c7b80` |
| Retenciones de ganancias, IVA e IIBB en pagos | Implementado | `7f53256` |
| Recibos de cobro/pago con impresión en 80 mm | Implementado | (este corte) |

La matriz de brechas pasó de **24 OK / 38 PARCIAL / 32 NO** a
**36 OK / 29 PARCIAL / 28 NO**.

## Decisiones respetadas

- La numeración histórica `2026-0001` no se tocó: la letra es una columna nueva,
  no un prefijo del número. Los tests existentes siguen pasando sin cambios.
- Los códigos AFIP por letra son 1 (A), 6 (B) y 11 (C), con desplazamiento análogo
  para notas de crédito y débito. Se usan tanto en el QR como en WSFEv1.
- Las migraciones `011` y `012` son aditivas: columnas con valores por defecto, tabla nueva,
  constraints e índices. No hay `UPDATE`, `DROP` ni borrado de filas.
- Presupuestos y pedidos no mueven stock. `Facturar` delega en `FacturaService`,
  así que el descuento de inventario, la cuenta de cliente y la letra se registran
  una sola vez. El remito acompaña a una factura ya emitida y no descuenta stock.
- La doble facturación y el doble remito están bloqueados por estado y por
  `FacturaId`. Anular un documento facturado exige `Aprobar`, igual que una factura.
- Los documentos comparten `Modulo.Facturacion`: no se crearon módulos nuevos,
  no se ocultó ningún menú y todos siguen activos por defecto.
- Los ítems se persisten como JSON: nunca se consultan de forma aislada y evitan
  un segundo repositorio con sincronización de filas.
- El mostrador no agregó tablas: reutiliza `FacturaService`, toma precios del
  maestro y factura de contado a un cliente `Consumidor Final` implícito que se da
  de alta una sola vez por empresa. El vendedor no necesita permiso de *Clientes*.
- El ticket se genera con reglas puras en Application (`ReglasTicket`) y se imprime
  en papel de 80 mm; el PDF usa una página estrecha y no incrusta imágenes.
- El límite de crédito no agregó columnas: se usa `Cliente.LimiteCredito`. Cero
  significa "sin límite" para no cambiar el comportamiento de datos existentes;
  la validación se hace antes del lock de numeración y se libera al cobrar.
- La antigüedad reutiliza los vencimientos existentes; los buckets respetan la
  fecha de corte y el permiso `Cuentas/Leer`.
- La toma física no agregó tablas: usa `MovimientoStock`, corrige el maestro por la
  diferencia y vuelca el saldo del depósito para que ambos queden cuadrados. Los
  faltantes se registran como `Salida` y los sobrantes como `Entrada`, porque el
  tipo `Ajuste` histórico siempre suma. Repetir el conteo no genera movimientos.
- Las retenciones no agregaron tablas ni columnas: se imputan como movimientos de
  cuenta con comprobante `-RET` y alícuota editable en la UI. La base es IVA para
  el IVA, total para Ganancias y subtotal para IIBB; se rechaza si la suma excede
  el saldo. Al anular una compra pagada se revierten también esos asientos y sigue
  rigiendo el doble control de `Aprobar`.
- Los recibos no crearon entidad ni tabla: se derivan de un movimiento de cobro o
  pago ya registrado. Sólo se imprimen movimientos de cobro/pago (no deudas), con
  `Cuentas/Leer`, líneas de hasta 32 caracteres y el mismo PDF estrecho del ticket.
- Ninguna contraseña, clave API ni cadena de conexión se escribió en el repo ni en
  la evidencia.

## Verificación

```powershell
dotnet build GestionPymes.slnx -c Release --nologo
dotnet test  GestionPymes.slnx -c Release --no-build --nologo
dotnet run --project tests/GestionPymes.UI.Smoke -c Release --no-build
dotnet run --project tests/GestionPymes.DB.Check -c Release --no-build   # GESTIONPYMES_DB del entorno aislado
```

Resultados: build 0 errores/0 advertencias; 93/93 tests; smoke `RESULTADO: OK`;
`GestionPymes.DB.Check` `RESULTADO BD: OK`. El detalle está en
`docs/evidencia/ola1-facturacion-documentos.txt`.

## Queda pendiente de la Ola 1

Costeo, apertura y cierre de caja con conciliación,
plan de cuentas y cierre de períodos, y stock valorizado.
Las Olas 2 y 3 siguen según `docs/GAP_SPEC_MODULOS.md`.

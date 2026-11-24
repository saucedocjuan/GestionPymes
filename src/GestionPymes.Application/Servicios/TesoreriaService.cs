using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

/// <summary>Cajas, movimientos de efectivo, arqueos y medios de pago.</summary>
public sealed class TesoreriaService : ServicioBase
{
    public TesoreriaService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj) : base(uow, usuario, reloj) { }

    public Result CrearCaja(string nombre)
    {
        var autorizacion = Autorizar(Modulo.Tesoreria, Accion.Crear);
        if (!autorizacion) return autorizacion;

        nombre = (nombre ?? string.Empty).Trim();
        if (nombre.Length == 0) return Result.Fallo("El nombre de la caja es obligatorio.");

        var caja = new Caja { Nombre = nombre, Saldo = 0m, Activo = true };
        UoW.Cajas.Agregar(caja);
        Auditar(Modulo.Tesoreria, Accion.Crear, "Caja", caja.Id, nombre);
        UoW.GuardarCambios();
        return Result.Ok();
    }

    public Result Ingresar(int cajaId, decimal monto, MedioPago medio, string concepto) =>
        RegistrarMovimiento(cajaId, monto, medio, concepto, TipoMovimientoCaja.Ingreso, "IN-");

    public Result Egresar(int cajaId, decimal monto, MedioPago medio, string concepto) =>
        RegistrarMovimiento(cajaId, monto, medio, concepto, TipoMovimientoCaja.Egreso, "EG-");

    public Result RegistrarArqueo(int cajaId, decimal saldoFisico, string observaciones)
    {
        var autorizacion = Autorizar(Modulo.Tesoreria, Accion.Crear);
        if (!autorizacion) return autorizacion;

        var caja = UoW.Cajas.ObtenerBloqueado(cajaId);
        if (caja == null) return Result.Fallo("No se encontró la caja.");

        decimal saldoSistema = R2(caja.Saldo);
        saldoFisico = R2(saldoFisico);
        decimal diferencia = R2(saldoFisico - saldoSistema);

        UoW.ArqueosCaja.Agregar(new ArqueoCaja
        {
            CajaId = cajaId,
            Fecha = Reloj.Hoy,
            SaldoSistema = saldoSistema,
            SaldoFisico = saldoFisico,
            Diferencia = diferencia,
            Observaciones = (observaciones ?? string.Empty).Trim(),
            UsuarioId = UsuarioId
        });

        Auditar(Modulo.Tesoreria, Accion.Crear, "ArqueoCaja", cajaId,
            "Arqueo " + caja.Nombre + " · Sistema " + saldoSistema.ToString("C2")
            + " · Físico " + saldoFisico.ToString("C2") + " · Diferencia " + diferencia.ToString("C2"));

        // ARQ-05: sin el movimiento de ajuste el saldo del sistema seguía mal
        // después de detectar el faltante/sobrante.
        if (diferencia != 0m)
        {
            string observacion = (observaciones ?? string.Empty).Trim();
            var ajuste = RegistrarMovimiento(cajaId, diferencia, MedioPago.Efectivo,
                "Ajuste por arqueo" + (observacion.Length > 0 ? " · " + observacion : string.Empty),
                TipoMovimientoCaja.Arqueo, "AJ-", guardar: false);
            if (!ajuste)
            {
                UoW.DescartarCambios();
                return ajuste;
            }
        }

        UoW.GuardarCambios();
        return Result.Ok();
    }

    public Result CrearCuentaBancaria(string nombre, string banco, string numero)
    {
        var autorizacion = Autorizar(Modulo.Tesoreria, Accion.Crear);
        if (!autorizacion) return autorizacion;

        nombre = (nombre ?? string.Empty).Trim();
        banco = (banco ?? string.Empty).Trim();
        numero = (numero ?? string.Empty).Trim();
        if (nombre.Length == 0) return Result.Fallo("El nombre de la cuenta es obligatorio.");
        if (banco.Length == 0) return Result.Fallo("El banco es obligatorio.");
        if (numero.Length == 0) return Result.Fallo("El número de cuenta es obligatorio.");

        var cuenta = new CuentaBancaria
        {
            Nombre = nombre, Banco = banco, Numero = numero, Saldo = 0m, Activo = true
        };
        UoW.CuentasBancarias.Agregar(cuenta);
        Auditar(Modulo.Tesoreria, Accion.Crear, "CuentaBancaria", cuenta.Id, nombre + " · " + banco);
        UoW.GuardarCambios();
        return Result.Ok();
    }

    public Result CrearTarjeta(string nombre, string marca, MedioPago medio)
    {
        var autorizacion = Autorizar(Modulo.Tesoreria, Accion.Crear);
        if (!autorizacion) return autorizacion;

        nombre = (nombre ?? string.Empty).Trim();
        marca = (marca ?? string.Empty).Trim();
        if (nombre.Length == 0) return Result.Fallo("El nombre de la tarjeta es obligatorio.");
        if (marca.Length == 0) return Result.Fallo("La marca es obligatoria.");

        var tarjeta = new Tarjeta
        {
            Nombre = nombre, Marca = marca, Medio = medio, Saldo = 0m, Activo = true
        };
        UoW.Tarjetas.Agregar(tarjeta);
        Auditar(Modulo.Tesoreria, Accion.Crear, "Tarjeta", tarjeta.Id, nombre + " · " + marca);
        UoW.GuardarCambios();
        return Result.Ok();
    }

    public IReadOnlyList<MovimientoCaja> Movimientos(int? cajaId)
    {
        var autorizacion = Autorizar(Modulo.Tesoreria, Accion.Leer);
        if (!autorizacion) return Array.Empty<MovimientoCaja>();

        return UoW.MovimientosCaja.Listar()
            .Where(m => !cajaId.HasValue || m.CajaId == cajaId.Value)
            .OrderByDescending(m => m.Fecha).ThenByDescending(m => m.Id)
            .ToList();
    }

    public IReadOnlyList<ArqueoCaja> Arqueos(int? cajaId = null)
    {
        var autorizacion = Autorizar(Modulo.Tesoreria, Accion.Leer);
        if (!autorizacion) return Array.Empty<ArqueoCaja>();

        return UoW.ArqueosCaja.Listar()
            .Where(a => !cajaId.HasValue || a.CajaId == cajaId.Value)
            .OrderByDescending(a => a.Fecha).ThenByDescending(a => a.Id)
            .ToList();
    }

    public IReadOnlyList<Caja> Cajas() => Autorizar(Modulo.Tesoreria, Accion.Leer)
        ? UoW.Cajas.Listar().OrderBy(c => c.Nombre).ToList() : Array.Empty<Caja>();

    public IReadOnlyList<CuentaBancaria> CuentasBancarias() => Autorizar(Modulo.Tesoreria, Accion.Leer)
        ? UoW.CuentasBancarias.Listar().OrderBy(c => c.Nombre).ToList() : Array.Empty<CuentaBancaria>();

    public IReadOnlyList<Tarjeta> Tarjetas() => Autorizar(Modulo.Tesoreria, Accion.Leer)
        ? UoW.Tarjetas.Listar().OrderBy(t => t.Nombre).ToList() : Array.Empty<Tarjeta>();

    private Result RegistrarMovimiento(int cajaId, decimal monto, MedioPago medio, string concepto,
        TipoMovimientoCaja tipo, string prefijo, bool guardar = true)
    {
        var autorizacion = Autorizar(Modulo.Tesoreria, Accion.Crear);
        if (!autorizacion) return autorizacion;

        var caja = UoW.Cajas.ObtenerBloqueado(cajaId);
        if (caja == null) return Result.Fallo("No se encontró la caja.");

        monto = R2(monto);
        // Los arqueos admiten monto con signo: positivo = sobrante, negativo = faltante.
        if (tipo == TipoMovimientoCaja.Arqueo ? monto == 0m : monto <= 0)
            return Result.Fallo("El monto debe ser mayor que cero.");

        bool suma = tipo == TipoMovimientoCaja.Ingreso || (tipo == TipoMovimientoCaja.Arqueo && monto > 0m);
        decimal saldoAnterior = R2(caja.Saldo);
        decimal saldoPosterior = R2(suma ? saldoAnterior + Math.Abs(monto) : saldoAnterior - Math.Abs(monto));
        if (saldoPosterior < 0)
            return Result.Fallo("Saldo insuficiente en la caja.");

        caja.Saldo = saldoPosterior;
        UoW.Cajas.Actualizar(caja);
        UoW.MovimientosCaja.Agregar(new MovimientoCaja
        {
            CajaId = cajaId,
            Fecha = Reloj.Hoy,
            Tipo = tipo,
            Monto = monto,
            Medio = medio,
            Concepto = (concepto ?? string.Empty).Trim(),
            Comprobante = prefijo + Reloj.Ahora.ToString("yyyyMMddHHmmss"),
            UsuarioId = UsuarioId
        });

        Auditar(Modulo.Tesoreria, Accion.Crear, "MovimientoCaja", cajaId,
            tipo + " " + monto.ToString("C2") + " · " + caja.Nombre);
        if (guardar) UoW.GuardarCambios();
        return Result.Ok();
    }
}

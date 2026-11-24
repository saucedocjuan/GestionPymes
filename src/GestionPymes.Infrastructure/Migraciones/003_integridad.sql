-- Idempotencia contable ante concurrencia (ARQ-01).
-- La lectura de asientos existentes se hace dentro del lock advisory, pero un
-- índice único es la última línea de defensa: dos transacciones con snapshots
-- distintos no pueden persistir dos asientos del mismo comprobante de origen.
-- Si una base ya contiene duplicados, la migración falla a propósito: hay que
-- depurarlos manualmente antes de seguir, no borrarlos en silencio.
CREATE UNIQUE INDEX IF NOT EXISTS ux_asientos_origen
    ON public.asientos (origen, origen_id);

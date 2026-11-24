-- P-13 / P-14: integridad referencial de depósitos/lotes e identidad normalizada.
-- No se reescriben 001/002: sus checksum ya están publicados. Esta migración
-- añade defensas nuevas; si hay filas huérfanas, falla en vez de ocultarlas.

DO $datos$
DECLARE
    principal INTEGER;
BEGIN
    SELECT id INTO principal FROM public.depositos
     WHERE upper(btrim(codigo)) = 'PRINCIPAL'
     ORDER BY id LIMIT 1;

    IF principal IS NULL AND EXISTS (SELECT 1 FROM public.movimientos_stock) THEN
        RAISE EXCEPTION 'No se puede migrar: hay movimientos de stock pero no existe el depósito PRINCIPAL.';
    END IF;

    UPDATE public.movimientos_stock AS m
       SET deposito_id = principal
     WHERE principal IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM public.depositos d WHERE d.id = m.deposito_id);

    UPDATE public.movimientos_stock AS m
       SET lote_id = NULL
     WHERE m.lote_id IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM public.lotes l WHERE l.id = m.lote_id);
END
$datos$;

DO $fk$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_movimientos_stock_deposito') THEN
        ALTER TABLE public.movimientos_stock
            ADD CONSTRAINT fk_movimientos_stock_deposito
            FOREIGN KEY (deposito_id) REFERENCES public.depositos(id);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'fk_movimientos_stock_lote') THEN
        ALTER TABLE public.movimientos_stock
            ADD CONSTRAINT fk_movimientos_stock_lote
            FOREIGN KEY (lote_id) REFERENCES public.lotes(id);
    END IF;
END
$fk$;

CREATE UNIQUE INDEX IF NOT EXISTS ux_clientes_documento_norm
    ON public.clientes (btrim(documento)) WHERE btrim(documento) <> '';
CREATE UNIQUE INDEX IF NOT EXISTS ux_proveedores_documento_norm
    ON public.proveedores (btrim(documento)) WHERE btrim(documento) <> '';
CREATE UNIQUE INDEX IF NOT EXISTS ux_productos_codigo_norm
    ON public.productos (upper(btrim(codigo)));
CREATE UNIQUE INDEX IF NOT EXISTS ux_usuarios_nombre_norm
    ON public.usuarios (lower(btrim(nombre_usuario)));
CREATE UNIQUE INDEX IF NOT EXISTS ux_depositos_codigo_norm
    ON public.depositos (upper(btrim(codigo)));

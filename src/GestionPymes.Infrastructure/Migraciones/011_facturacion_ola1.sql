-- OLA-01: letras A/B/C y condiciones de pago.
-- Aditiva: no cambia números, no borra filas y no reescribe comprobantes.
-- Las facturas existentes conservan letra A y condición Contado; su
-- vencimiento historico no se toca.

ALTER TABLE public.facturas
    ADD COLUMN IF NOT EXISTS letra TEXT NOT NULL DEFAULT 'A',
    ADD COLUMN IF NOT EXISTS condicion_pago TEXT NOT NULL DEFAULT 'Contado';

ALTER TABLE public.comprobantes_fe
    ADD COLUMN IF NOT EXISTS letra TEXT NOT NULL DEFAULT 'A';

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'ck_facturas_letra'
    ) THEN
        ALTER TABLE public.facturas
            ADD CONSTRAINT ck_facturas_letra CHECK (letra IN ('A', 'B', 'C'));
    END IF;
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'ck_facturas_condicion_pago'
    ) THEN
        ALTER TABLE public.facturas
            ADD CONSTRAINT ck_facturas_condicion_pago
            CHECK (condicion_pago IN ('Contado', '30 dias', '60 dias', '90 dias'));
    END IF;
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'ck_comprobantes_fe_letra'
    ) THEN
        ALTER TABLE public.comprobantes_fe
            ADD CONSTRAINT ck_comprobantes_fe_letra CHECK (letra IN ('A', 'B', 'C'));
    END IF;
END $$;

CREATE INDEX IF NOT EXISTS ix_facturas_letra ON public.facturas (letra);
CREATE INDEX IF NOT EXISTS ix_facturas_condicion_pago ON public.facturas (condicion_pago);

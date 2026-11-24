-- ARQ-06: exigir que todo asiento esté balanceado también en PostgreSQL.
-- CONSTRAINT TRIGGER diferido: se evalúa al confirmar la transacción, cuando
-- todas las filas de asiento_items ya fueron insertadas.
CREATE OR REPLACE FUNCTION public.verificar_balance_asiento()
RETURNS trigger
LANGUAGE plpgsql
AS $func$
DECLARE
    total_debito  NUMERIC(16,2);
    total_credito NUMERIC(16,2);
    asiento       INTEGER;
BEGIN
    IF TG_OP = 'DELETE' THEN
        asiento := OLD.asiento_id;
    ELSE
        asiento := NEW.asiento_id;
    END IF;
    SELECT COALESCE(SUM(debito), 0), COALESCE(SUM(credito), 0)
      INTO total_debito, total_credito
      FROM public.asiento_items
     WHERE asiento_id = asiento;
    IF total_debito <> total_credito THEN
        RAISE EXCEPTION 'Asiento % desbalanceado: débito % / crédito %',
            asiento, total_debito, total_credito;
    END IF;
    RETURN NULL;
END;
$func$;

DROP TRIGGER IF EXISTS trg_verificar_balance_asiento ON public.asiento_items;
CREATE CONSTRAINT TRIGGER trg_verificar_balance_asiento
    AFTER INSERT OR UPDATE OR DELETE ON public.asiento_items
    DEFERRABLE INITIALLY DEFERRED
    FOR EACH ROW EXECUTE FUNCTION public.verificar_balance_asiento();

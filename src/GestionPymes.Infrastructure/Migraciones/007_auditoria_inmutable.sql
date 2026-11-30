-- AUD-02: la auditoría es append-only también en la base de datos.
-- No se tocan ni se reescriben las migraciones 001-006 (sus checksum están publicados).
-- CREATE OR REPLACE permite reapply sin borrar triggers existentes y es compatible
-- con PostgreSQL 14+, versión mínima declarada en docs/INSTALACION.md.

CREATE OR REPLACE FUNCTION public.gp_auditoria_inmutable()
RETURNS trigger
LANGUAGE plpgsql
AS $func$
BEGIN
    RAISE EXCEPTION 'La auditoría es inmutable: no se permite % de registros.', TG_OP;
END;
$func$;

CREATE OR REPLACE TRIGGER trg_auditoria_no_update
BEFORE UPDATE ON public.auditoria
FOR EACH ROW EXECUTE FUNCTION public.gp_auditoria_inmutable();

CREATE OR REPLACE TRIGGER trg_auditoria_no_delete
BEFORE DELETE ON public.auditoria
FOR EACH ROW EXECUTE FUNCTION public.gp_auditoria_inmutable();

-- Índices para el visor por rango de fechas y por usuario/módulo.
CREATE INDEX IF NOT EXISTS ix_auditoria_fecha ON public.auditoria (fecha DESC);
CREATE INDEX IF NOT EXISTS ix_auditoria_usuario_modulo ON public.auditoria (usuario_nombre, modulo);

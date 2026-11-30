-- PER-04: activación/desactivación de módulos por instalación.
-- Cadena vacía significa "todos los módulos activos" para instalaciones previas.
-- ALTER ... IF NOT EXISTS evita fallar si la columna ya existe.

ALTER TABLE public.empresa_config
    ADD COLUMN IF NOT EXISTS modulos_activos TEXT NOT NULL DEFAULT '';

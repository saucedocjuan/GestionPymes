-- SEC-02: bloqueo temporal de cuentas tras intentos fallidos de inicio de sesión.
-- Las columnas son aditivas; las cuentas existentes arrancan sin bloqueo.
ALTER TABLE public.usuarios
    ADD COLUMN IF NOT EXISTS intentos_fallidos INTEGER NOT NULL DEFAULT 0,
    ADD COLUMN IF NOT EXISTS bloqueado_hasta TIMESTAMP NULL,
    ADD COLUMN IF NOT EXISTS ultimo_intento_fallido TIMESTAMP NULL;

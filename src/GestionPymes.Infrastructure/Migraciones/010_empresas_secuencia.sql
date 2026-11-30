-- La migración 009 sembró la empresa 1 con id explícito. La identidad sigue
-- empezando en 1, así que la primera empresa nueva chocaría con la clave
-- primaria. Esta migración alinea la secuencia sin tocar ninguna fila.

SELECT setval(
    pg_get_serial_sequence('public.empresas', 'id'),
    GREATEST((SELECT COALESCE(MAX(id), 1) FROM public.empresas), 1),
    true
);

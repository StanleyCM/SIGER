-- Ejecución manual en ventana de mantenimiento, previa aprobación para Supabase.
BEGIN;
SET LOCAL lock_timeout = '5s';
SET LOCAL statement_timeout = '60s';

CREATE INDEX IF NOT EXISTS ix_pago_completado_fecha_reporte
    ON public.pago (fecha_pago) INCLUDE (monto, id_orden)
    WHERE estado = 'Completado';

CREATE INDEX IF NOT EXISTS ix_auditoria_entidad_fecha_id
    ON public.auditoria (entidad, fecha_hora DESC, id_auditoria DESC);

COMMIT;

# Data Warehouse de Analytics

Las vistas residen en el esquema interno `analytics`. Cada consulta sobre hechos y agregados debe aplicar el alcance de empresa y las reglas de acceso del origen antes de publicar datos en la API.

| Objeto | Grano |
| --- | --- |
| `warehouse_pricing_sale_fact` | Una venta vigente por empresa y venta, con indicador de reportabilidad |
| `warehouse_operations_case_fact` | Un expediente vigente por empresa y expediente |
| `warehouse_calendar_dimension` | Una fecha de Costa Rica presente en los hechos, con semana ISO, mes y trimestre |
| `warehouse_operations_case_dimension_history` | Un cambio efectivo de atributos por empresa y expediente, con vigencia semiabierta |
| `warehouse_pricing_sales_monthly` | Una empresa y mes de aceptación, con ventas reportables y sumas separadas por moneda |

Los intervalos de Operations se calculan a partir de las revisiones recibidas. Si dos versiones comparten la misma hora de negocio, prevalece la versión de agregado más alta. Una revisión tardía puede ajustar límites históricos. Las revisiones que conservan todos los atributos de la dimensión mantienen el intervalo existente.

La vista materializada se puebla al migrar. El worker la refresca cada 15 minutos por defecto. Analytics__WarehouseRefresh__IntervalMinutes acepta 0 para desactivar el refresco o entre 1 y 1440 minutos. Para un refresco manual, el propietario de la vista debe ejecutar `REFRESH MATERIALIZED VIEW CONCURRENTLY analytics.warehouse_pricing_sales_monthly` fuera del flujo de consulta. El indicador de ingestión de la vista corresponde a las filas incluidas en su último refresco.

La retención de hechos y revisiones queda abierta hasta acordar los períodos de conservación y recuperación con los propietarios. La migración conserva las tablas de proyección existentes. CRM y SRM requieren contratos de hechos y reconciliación con sus fuentes.

El worker copia hasta 10.000 revisiones faltantes por ciclo a una tabla analítica separada con ocho particiones por empresa. El avance se determina por empresa, venta y versión, incluidas revisiones tardías. El histórico original sigue atendiendo las consultas durante la carga.

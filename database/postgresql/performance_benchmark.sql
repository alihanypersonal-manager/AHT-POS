-- Synthetic performance acceptance workload; run only in disposable CI/test databases.
-- Creates 100,000 inventory ledger rows for one deterministic fixture product.
\set ON_ERROR_STOP on
DO $$
DECLARE c uuid; b uuid; w uuid; p uuid;
BEGIN
 SELECT id INTO c FROM core_company WHERE name='Backup Restore Fixture';
 SELECT id INTO b FROM core_branch WHERE company_id=c AND code='MAIN';
 SELECT id INTO w FROM core_warehouse WHERE company_id=c AND branch_id=b AND code='MAIN';
 SELECT id INTO p FROM pos_products WHERE company_id=c AND name='Backup Restore Product';
 IF c IS NULL OR b IS NULL OR w IS NULL OR p IS NULL THEN
   RAISE EXCEPTION 'Backup fixture must be loaded before performance benchmark';
 END IF;
 INSERT INTO pos_stock_movements(
   id,company_id,branch_id,warehouse_id,product_id,movement_type,quantity_delta,unit_cost,occurred_at,idempotency_key
 )
 SELECT gen_random_uuid(),c,b,w,p,
        CASE WHEN g % 2=0 THEN 1 ELSE 2 END,
        CASE WHEN g % 2=0 THEN 1 ELSE -1 END,
        12.5000,
        now() - ((g % 365)::text || ' days')::interval,
        'PERF-FIXTURE-' || g::text
 FROM generate_series(1,100000) AS g;
END $$;
ANALYZE pos_stock_movements;
\echo '--- Inventory ledger lookup plan (100,000 synthetic rows) ---'
EXPLAIN (ANALYZE, BUFFERS, FORMAT TEXT)
SELECT id, movement_type, quantity_delta, occurred_at
FROM pos_stock_movements
WHERE company_id = (SELECT id FROM core_company WHERE name='Backup Restore Fixture')
  AND product_id = (SELECT id FROM pos_products WHERE name='Backup Restore Product')
  AND occurred_at >= now() - interval '30 days'
ORDER BY occurred_at DESC
LIMIT 100;
\echo '--- Synthetic benchmark row count ---'
SELECT count(*) AS benchmark_movements
FROM pos_stock_movements
WHERE idempotency_key LIKE 'PERF-FIXTURE-%';

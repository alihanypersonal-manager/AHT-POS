-- Verify that a freshly migrated AHT POS database contains schema only.
-- Run immediately after migrations and before any fixtures or application writes.
DO $$
DECLARE
    r record;
    n bigint;
BEGIN
    FOR r IN
        SELECT table_schema, table_name
        FROM information_schema.tables
        WHERE table_schema = current_schema()
          AND table_type = 'BASE TABLE'
          AND (
            table_name LIKE 'pos\_%' ESCAPE '\'
            OR table_name IN ('core_company','core_branch','core_warehouse')
          )
        ORDER BY table_name
    LOOP
        EXECUTE format('SELECT count(*) FROM %I.%I', r.table_schema, r.table_name) INTO n;
        IF n <> 0 THEN
            RAISE EXCEPTION 'Fresh database is not empty: %.% contains % rows',
                r.table_schema, r.table_name, n;
        END IF;
    END LOOP;
END $$;

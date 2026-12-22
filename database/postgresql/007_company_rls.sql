-- AHT POS PostgreSQL company-level row security v1.
-- Every POS business table is default-deny unless a trusted request scope sets
-- transaction-local aht.current_company_id. The application must derive this
-- value from authenticated membership, never from an untrusted request field.

DO $$
DECLARE r record;
BEGIN
 FOR r IN
  SELECT c.relname
  FROM pg_class c
  JOIN pg_namespace n ON n.oid=c.relnamespace
  WHERE n.nspname=current_schema() AND c.relkind='r' AND c.relname LIKE 'pos\_%' ESCAPE '\'
 LOOP
  IF NOT EXISTS (
   SELECT 1 FROM information_schema.columns
   WHERE table_schema=current_schema() AND table_name=r.relname AND column_name='company_id'
  ) THEN
   RAISE EXCEPTION 'Cannot enable tenant RLS: table % has no company_id column',r.relname;
  END IF;

  EXECUTE format('ALTER TABLE %I ENABLE ROW LEVEL SECURITY',r.relname);
  EXECUTE format('ALTER TABLE %I FORCE ROW LEVEL SECURITY',r.relname);

  IF NOT EXISTS (
   SELECT 1 FROM pg_policy
   WHERE polrelid=to_regclass(format('%I',r.relname)) AND polname='aht_company_isolation_v1'
  ) THEN
   EXECUTE format(
    'CREATE POLICY aht_company_isolation_v1 ON %I FOR ALL
     USING (company_id = NULLIF(current_setting(''aht.current_company_id'', true), '''')::uuid)
     WITH CHECK (company_id = NULLIF(current_setting(''aht.current_company_id'', true), '''')::uuid)',
    r.relname
   );
  END IF;
 END LOOP;
END $$;

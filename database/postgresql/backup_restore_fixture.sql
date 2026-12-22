-- Deterministic, non-production rows used to prove populated PostgreSQL backup/restore.
-- CI database only. Safe to run once against a clean CI database.
BEGIN;
DO $$
DECLARE
 c uuid := gen_random_uuid();
 b uuid := gen_random_uuid();
 w uuid := gen_random_uuid();
 u uuid := gen_random_uuid();
 p uuid := gen_random_uuid();
BEGIN
 INSERT INTO core_company(id,code,name,currency_code,time_zone_id,is_active,created_at_utc)
 VALUES(c,'BKR-'||left(c::text,8),'Backup Restore Fixture','EGP','Africa/Cairo',true,now());
 INSERT INTO core_branch(id,company_id,code,name,is_active,created_at_utc)
 VALUES(b,c,'MAIN','Main Branch',true,now());
 INSERT INTO core_warehouse(id,company_id,branch_id,code,name,is_active)
 VALUES(w,c,b,'MAIN','Main Warehouse',true);
 INSERT INTO pos_units(id,company_id,code,name,decimal_places,is_active)
 VALUES(u,c,'EA','Each',0,true);
 INSERT INTO pos_products(id,company_id,base_unit_id,sku,name,product_type,track_inventory,is_active)
 VALUES(p,c,u,'BKR-'||left(p::text,8),'Backup Restore Product',1,true,true);
 INSERT INTO pos_product_units(id,company_id,product_id,unit_id,conversion_to_base,is_base,is_active)
 VALUES(gen_random_uuid(),c,p,u,1,true,true);
END $$;
COMMIT;

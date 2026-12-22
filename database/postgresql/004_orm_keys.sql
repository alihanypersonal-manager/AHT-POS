-- AHT POS PostgreSQL ORM compatibility keys v4.
-- Add surrogate primary keys to tables that intentionally began with natural/composite keys.
ALTER TABLE pos_stock_balances ADD COLUMN IF NOT EXISTS id uuid DEFAULT gen_random_uuid();
UPDATE pos_stock_balances SET id=gen_random_uuid() WHERE id IS NULL;
ALTER TABLE pos_stock_balances ALTER COLUMN id SET NOT NULL;
DO $$
BEGIN
 IF EXISTS (SELECT 1 FROM pg_constraint WHERE conname='pos_stock_balances_pkey') THEN
  ALTER TABLE pos_stock_balances DROP CONSTRAINT pos_stock_balances_pkey;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='pos_stock_balances_pkey') THEN
  ALTER TABLE pos_stock_balances ADD CONSTRAINT pos_stock_balances_pkey PRIMARY KEY(id);
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='uq_pos_stock_balance_natural_key') THEN
  ALTER TABLE pos_stock_balances ADD CONSTRAINT uq_pos_stock_balance_natural_key UNIQUE(company_id,warehouse_id,product_id);
 END IF;
END $$;

ALTER TABLE pos_product_modifier_groups ADD COLUMN IF NOT EXISTS id uuid DEFAULT gen_random_uuid();
UPDATE pos_product_modifier_groups SET id=gen_random_uuid() WHERE id IS NULL;
ALTER TABLE pos_product_modifier_groups ALTER COLUMN id SET NOT NULL;
DO $$
BEGIN
 IF EXISTS (SELECT 1 FROM pg_constraint WHERE conname='pos_product_modifier_groups_pkey') THEN
  ALTER TABLE pos_product_modifier_groups DROP CONSTRAINT pos_product_modifier_groups_pkey;
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='pos_product_modifier_groups_pkey') THEN
  ALTER TABLE pos_product_modifier_groups ADD CONSTRAINT pos_product_modifier_groups_pkey PRIMARY KEY(id);
 END IF;
 IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname='uq_pos_product_modifier_group_natural_key') THEN
  ALTER TABLE pos_product_modifier_groups ADD CONSTRAINT uq_pos_product_modifier_group_natural_key UNIQUE(company_id,product_id,modifier_group_id);
 END IF;
END $$;
CREATE UNIQUE INDEX IF NOT EXISTS uq_pos_stock_balance_company_id ON pos_stock_balances(company_id,id);
CREATE UNIQUE INDEX IF NOT EXISTS uq_pos_product_modifier_company_id ON pos_product_modifier_groups(company_id,id);

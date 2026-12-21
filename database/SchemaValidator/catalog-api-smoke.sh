#!/usr/bin/env bash
set -euxo pipefail

: "${AHT_POS_TEST_CONNECTION_STRING:?AHT_POS_TEST_CONNECTION_STRING is required}"
export ASPNETCORE_ENVIRONMENT=Development
export ConnectionStrings__AhtPos="$AHT_POS_TEST_CONNECTION_STRING"

dotnet run --project backend/AhtPos.Api/AhtPos.Api.csproj --configuration Release --no-launch-profile --urls http://127.0.0.1:5081 > /tmp/aht-pos-catalog-api.log 2>&1 &
API_PID=$!
cleanup() { kill "$API_PID" 2>/dev/null || true; wait "$API_PID" 2>/dev/null || true; }
trap cleanup EXIT

ready=0
for attempt in $(seq 1 45); do
  if curl --silent --fail http://127.0.0.1:5081/health/live >/dev/null; then ready=1; break; fi
  sleep 2
done
if [ "$ready" -ne 1 ]; then cat /tmp/aht-pos-catalog-api.log; exit 1; fi

api=http://127.0.0.1:5081
suffix="$(date +%s)-$RANDOM"
post_json() {
  curl --silent --show-error --fail-with-body -H 'Content-Type: application/json' -d "$2" "$api$1"
}
status_json() {
  curl --silent --output /tmp/aht-pos-catalog-response.json --write-out '%{http_code}' \
    --silent --show-error -H 'Content-Type: application/json' -d "$2" "$api$1"
}
status_put() {
  curl --silent --output /tmp/aht-pos-catalog-response.json --write-out '%{http_code}' \
    --silent --show-error -X PUT -H 'Content-Type: application/json' -d "$2" "$api$1"
}
company_a="$(post_json /api/companies "{\"code\":\"CAT-$suffix\",\"name\":\"Catalog Company\",\"currencyCode\":\"EGP\",\"timeZoneId\":\"Egypt Standard Time\"}" | jq -r '.id')"
company_b="$(post_json /api/companies "{\"code\":\"CATB-$suffix\",\"name\":\"Other Catalog Company\",\"currencyCode\":\"EGP\",\"timeZoneId\":\"Egypt Standard Time\"}" | jq -r '.id')"
base="/api/companies/$company_a/catalog"
category_root="$(post_json "$base/categories" '{"code":"FOOD","name":"Food","parentCategoryId":null}' | jq -r '.id')"
category_child="$(post_json "$base/categories" "{\"code\":\"DRINKS\",\"name\":\"Drinks\",\"parentCategoryId\":\"$category_root\"}" | jq -r '.id')"

cycle_status="$(status_put "$base/categories/$category_root" '{"code":"FOOD","name":"Food","parentCategoryId":"'"$category_child"'"}')"
test "$cycle_status" = "400"

unit_piece="$(post_json "$base/units" '{"code":"PCS","name":"Piece","decimalPlaces":0}' | jq -r '.id')"
unit_carton="$(post_json "$base/units" '{"code":"CTN","name":"Carton","decimalPlaces":0}' | jq -r '.id')"
product_body="{\"categoryId\":\"$category_child\",\"unitId\":\"$unit_piece\",\"taxProfileId\":null,\"sku\":\"SKU-$suffix\",\"name\":\"Water Bottle\",\"description\":\"500 ml bottle\",\"productType\":1,\"trackInventory\":true}"
product_id="$(post_json "$base/products" "$product_body" | jq -r '.id')"

product_unit_body="{\"unitId\":\"$unit_carton\",\"conversionToBase\":12}"
post_json "$base/products/$product_id/units" "$product_unit_body" >/dev/null
unit_count="$(curl --silent --show-error --fail-with-body "$api$base/products/$product_id/units" | jq 'length')"
test "$unit_count" -eq 2
product_unit_id="$(curl --silent --show-error --fail-with-body "$api$base/products/$product_id/units" | jq -r --arg id "$unit_carton" '.[] | select(.unitId == $id) | .id')"

category_update_status="$(status_put "$base/categories/$category_child" '{"code":"DRINKS","name":"Beverages","parentCategoryId":"'"$category_root"'"}')"
test "$category_update_status" = "204"
unit_update_status="$(status_put "$base/units/$unit_carton" '{"code":"CTN","name":"Carton Updated","decimalPlaces":0}')"
test "$unit_update_status" = "204"
product_update_body="$(jq -n --arg categoryId "$category_child" --arg unitId "$unit_piece" --arg sku "SKU-$suffix" '{categoryId:$categoryId,unitId:$unitId,taxProfileId:null,sku:$sku,name:"Updated Water Bottle",description:"Updated description",productType:1,trackInventory:true}')"
product_update_status="$(status_put "$base/products/$product_id" "$product_update_body")"
test "$product_update_status" = "204"
product_unit_update_body="$(jq -n --arg unitId "$unit_carton" '{unitId:$unitId,conversionToBase:24}')"
product_unit_update_status="$(status_put "$base/products/$product_id/units/$product_unit_id" "$product_unit_update_body")"
test "$product_unit_update_status" = "204"
updated_factor_matches="$(curl --silent --show-error --fail-with-body "$api$base/products/$product_id/units" | jq -r --arg id "$product_unit_id" '.[] | select(.id == $id) | (.conversionToBase == 24)')"
test "$updated_factor_matches" = "true"
curl --silent --show-error --fail-with-body -X DELETE "$api$base/products/$product_id/units/$product_unit_id" >/dev/null

post_json "$base/products/$product_id/barcodes" '{"barcode":"622100000001","isPrimary":true}' >/dev/null
post_json "$base/products/$product_id/barcodes" '{"barcode":"622100000002","isPrimary":true}' >/dev/null
primary_count="$(curl --silent --show-error --fail-with-body "$api$base/products/$product_id/barcodes" | jq '[.[] | select(.isPrimary == true)] | length')"
test "$primary_count" -eq 1
secondary_barcode_id="$(curl --silent --show-error --fail-with-body "$api$base/products/$product_id/barcodes" | jq -r '.[] | select(.barcode == "622100000001") | .id')"
curl --silent --show-error --fail-with-body -X DELETE "$api$base/products/$product_id/barcodes/$secondary_barcode_id" >/dev/null

second_product_body="{\"categoryId\":null,\"unitId\":\"$unit_piece\",\"taxProfileId\":null,\"sku\":\"SKU2-$suffix\",\"name\":\"Second Product\",\"description\":null,\"productType\":1,\"trackInventory\":true}"
second_product="$(post_json "$base/products" "$second_product_body" | jq -r '.id')"
duplicate_barcode_status="$(status_json "$base/products/$second_product/barcodes" '{"barcode":"622100000002","isPrimary":true}')"
test "$duplicate_barcode_status" = "409"
duplicate_sku_status="$(status_json "$base/products" "$product_body")"
test "$duplicate_sku_status" = "409"
invalid_service_body="$(jq -n --arg unitId "$unit_piece" --arg sku "SERVICE-$suffix" '{categoryId:null,unitId:$unitId,taxProfileId:null,sku:$sku,name:"Invalid Service",description:null,productType:2,trackInventory:true}')"
invalid_service_status="$(status_json "$base/products" "$invalid_service_body")"
test "$invalid_service_status" = "400"

cross_tenant_product_body="{\"categoryId\":null,\"unitId\":\"$unit_piece\",\"taxProfileId\":null,\"sku\":\"CROSS-$suffix\",\"name\":\"Cross Tenant\",\"description\":null,\"productType\":1,\"trackInventory\":true}"
cross_tenant_status="$(status_json "/api/companies/$company_b/catalog/products" "$cross_tenant_product_body")"
test "$cross_tenant_status" = "400"

category_in_use_status="$(curl --silent --output /tmp/aht-pos-category-response.json --write-out '%{http_code}' -X DELETE "$api$base/categories/$category_child")"
test "$category_in_use_status" = "409"
unit_in_use_status="$(curl --silent --output /tmp/aht-pos-unit-response.json --write-out '%{http_code}' -X DELETE "$api$base/units/$unit_piece")"
test "$unit_in_use_status" = "409"

curl --silent --show-error --fail-with-body -X DELETE "$api$base/products/$product_id" >/dev/null
curl --silent --show-error --fail-with-body -X DELETE "$api$base/products/$second_product" >/dev/null

echo "Catalog API smoke tests passed: category hierarchy/cycle guard, unit precision and conversion, product CRUD, barcode uniqueness/primary, tenant isolation, and in-use lifecycle guards."

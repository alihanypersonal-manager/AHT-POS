#!/usr/bin/env bash
set -euxo pipefail

: "${AHT_POS_TEST_CONNECTION_STRING:?AHT_POS_TEST_CONNECTION_STRING is required}"
export ASPNETCORE_ENVIRONMENT=Development
export ConnectionStrings__AhtPos="$AHT_POS_TEST_CONNECTION_STRING"

dotnet run --project backend/AhtPos.Api/AhtPos.Api.csproj --configuration Release --no-launch-profile --urls http://127.0.0.1:5082 > /tmp/aht-pos-inventory-api.log 2>&1 &
API_PID=$!
cleanup() { kill "$API_PID" 2>/dev/null || true; wait "$API_PID" 2>/dev/null || true; }
trap cleanup EXIT
ready=0
for attempt in $(seq 1 45); do
  if curl --silent --fail http://127.0.0.1:5082/health/live >/dev/null; then ready=1; break; fi
  sleep 2
done
if [ "$ready" -ne 1 ]; then cat /tmp/aht-pos-inventory-api.log; exit 1; fi

api=http://127.0.0.1:5082
suffix="$(date +%s)-$RANDOM"
post_json() {
  local status
  status="$(curl --silent --show-error --output /tmp/aht-pos-inventory-response.json --write-out '%{http_code}' -H 'Content-Type: application/json' -d "$2" "$api$1")"
  if [[ "$status" -lt 200 || "$status" -ge 300 ]]; then
    cat /tmp/aht-pos-inventory-response.json >&2
    cat /tmp/aht-pos-inventory-api.log >&2
    return 1
  fi
  cat /tmp/aht-pos-inventory-response.json
}
status_json() { curl --silent --output /tmp/aht-pos-inventory-response.json --write-out '%{http_code}' --silent --show-error -H 'Content-Type: application/json' -d "$2" "$api$1"; }

company="$(post_json /api/companies "$(jq -n --arg code "INV-$suffix" '{code:$code,name:"Inventory Company",currencyCode:"EGP",timeZoneId:"Egypt Standard Time"}')" | jq -r '.id')"
branch="$(post_json "/api/companies/$company/branches" '{"code":"MAIN","name":"Main Branch"}' | jq -r '.id')"
warehouse="$(post_json "/api/companies/$company/branches/$branch/warehouses" '{"code":"MAIN","name":"Main Warehouse"}' | jq -r '.id')"
other_warehouse="$(post_json "/api/companies/$company/branches/$branch/warehouses" '{"code":"SECOND","name":"Second Warehouse"}' | jq -r '.id')"
catalog="/api/companies/$company/catalog"
piece="$(post_json "$catalog/units" '{"code":"PCS","name":"Piece","decimalPlaces":0}' | jq -r '.id')"
carton="$(post_json "$catalog/units" '{"code":"CTN","name":"Carton","decimalPlaces":0}' | jq -r '.id')"
post_json "$catalog/products" "$(jq -n --arg unit "$piece" --arg sku "INVSKU-$suffix" '{categoryId:null,unitId:$unit,taxProfileId:null,sku:$sku,name:"Inventory Item",description:null,productType:1,trackInventory:true}')" >/tmp/aht-pos-product.json
product="$(jq -r '.id' /tmp/aht-pos-product.json)"
post_json "$catalog/products/$product/units" "$(jq -n --arg unit "$carton" '{unitId:$unit,conversionToBase:12}')" >/dev/null

documents="/api/companies/$company/branches/$branch/warehouses/$warehouse/stock-documents"
today="$(date -u +%F)"
now="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
receipt_key="receipt-$suffix"
receipt="$(post_json "$documents" "$(jq -n --arg no "RC-$suffix" --arg date "$today" --arg now "$now" --arg key "$receipt_key" '{documentType:1,documentNo:$no,businessDate:$date,occurredAtUtc:$now,notes:"Opening receipt",idempotencyKey:$key}')" | jq -r '.id')"
post_json "$documents/$receipt/lines" "$(jq -n --arg product "$product" --arg unit "$piece" '{productId:$product,unitId:$unit,quantity:10,unitCost:12.5,description:"Initial stock"}')" >/dev/null
curl --silent --show-error --fail-with-body -X POST "$api$documents/$receipt/post" >/dev/null
balance_url="$api/api/companies/$company/branches/$branch/warehouses/$warehouse/stock-balances"
qty="$(curl --silent --show-error --fail-with-body "$balance_url" | jq -r --arg id "$product" '.[] | select(.productId==$id) | .quantityOnHand')"
avg="$(curl --silent --show-error --fail-with-body "$balance_url" | jq -r --arg id "$product" '.[] | select(.productId==$id) | .averageUnitCost')"
test "$(jq -n --argjson qty "$qty" '$qty == 10')" = "true"
test "$(jq -n --argjson avg "$avg" '$avg == 12.5')" = "true"
deactivate_stocked_product_status="$(curl --silent --output /tmp/aht-pos-deactivate-stocked.json --write-out '%{http_code}' -X DELETE "$api$catalog/products/$product")"
test "$deactivate_stocked_product_status" = "409"

issue="$(post_json "$documents" "$(jq -n --arg no "IS-$suffix" --arg date "$today" --arg now "$now" --arg key "issue-$suffix" '{documentType:2,documentNo:$no,businessDate:$date,occurredAtUtc:$now,notes:"Test issue",idempotencyKey:$key}')" | jq -r '.id')"
post_json "$documents/$issue/lines" "$(jq -n --arg product "$product" --arg unit "$piece" '{productId:$product,unitId:$unit,quantity:4,unitCost:null,description:"Issue"}')" >/dev/null
curl --silent --show-error --fail-with-body -X POST "$api$documents/$issue/post" >/dev/null
curl --silent --show-error --fail-with-body -X POST "$api$documents/$issue/post" >/dev/null
qty="$(curl --silent --show-error --fail-with-body "$balance_url" | jq -r --arg id "$product" '.[] | select(.productId==$id) | .quantityOnHand')"
avg="$(curl --silent --show-error --fail-with-body "$balance_url" | jq -r --arg id "$product" '.[] | select(.productId==$id) | .averageUnitCost')"
test "$(jq -n --argjson qty "$qty" '$qty == 6')" = "true"
test "$(jq -n --argjson avg "$avg" '$avg == 12.5')" = "true"

overissue="$(post_json "$documents" "$(jq -n --arg no "OV-$suffix" --arg date "$today" --arg now "$now" --arg key "over-$suffix" '{documentType:2,documentNo:$no,businessDate:$date,occurredAtUtc:$now,notes:"Over issue",idempotencyKey:$key}')" | jq -r '.id')"
post_json "$documents/$overissue/lines" "$(jq -n --arg product "$product" --arg unit "$piece" '{productId:$product,unitId:$unit,quantity:7,unitCost:null,description:"Should fail"}')" >/dev/null
overissue_status="$(curl --silent --output /tmp/aht-pos-overissue.json --write-out '%{http_code}' -X POST "$api$documents/$overissue/post")"
test "$overissue_status" = "409"
overissue_state="$(curl --silent --show-error --fail-with-body "$api$documents" | jq -r --arg id "$overissue" '.[] | select(.id==$id) | .status')"
test "$overissue_state" = "0"
qty_after_reject="$(curl --silent --show-error --fail-with-body "$balance_url" | jq -r --arg id "$product" '.[] | select(.productId==$id) | .quantityOnHand')"
test "$(jq -n --argjson qty "$qty_after_reject" '$qty == 6')" = "true"

weighted_receipt="$(post_json "$documents" "$(jq -n --arg no "WR-$suffix" --arg date "$today" --arg now "$now" --arg key "weighted-$suffix" '{documentType:1,documentNo:$no,businessDate:$date,occurredAtUtc:$now,notes:"Weighted average receipt",idempotencyKey:$key}')" | jq -r '.id')"
post_json "$documents/$weighted_receipt/lines" "$(jq -n --arg product "$product" --arg unit "$carton" '{productId:$product,unitId:$unit,quantity:2,unitCost:120,description:"Two cartons"}')" >/dev/null
curl --silent --show-error --fail-with-body -X POST "$api$documents/$weighted_receipt/post" >/dev/null
qty="$(curl --silent --show-error --fail-with-body "$balance_url" | jq -r --arg id "$product" '.[] | select(.productId==$id) | .quantityOnHand')"
avg="$(curl --silent --show-error --fail-with-body "$balance_url" | jq -r --arg id "$product" '.[] | select(.productId==$id) | .averageUnitCost')"
test "$(jq -n --argjson qty "$qty" '$qty == 30')" = "true"
test "$(jq -n --argjson avg "$avg" '$avg == 10.5')" = "true"

transfers="/api/companies/$company/stock-transfers"
transfer="$(post_json "$transfers" "$(jq -n --arg fb "$branch" --arg fw "$warehouse" --arg tb "$branch" --arg tw "$other_warehouse" --arg no "TR-$suffix" --arg date "$today" --arg now "$now" --arg key "transfer-$suffix" '{fromBranchId:$fb,fromWarehouseId:$fw,toBranchId:$tb,toWarehouseId:$tw,documentNo:$no,businessDate:$date,occurredAtUtc:$now,notes:"Warehouse transfer",idempotencyKey:$key}')" | jq -r '.id')"
post_json "$transfers/$transfer/lines" "$(jq -n --arg product "$product" --arg unit "$piece" '{productId:$product,unitId:$unit,quantity:5,description:"Transfer five"}')" >/dev/null
curl --silent --show-error --fail-with-body -X POST "$api$transfers/$transfer/post" >/dev/null
curl --silent --show-error --fail-with-body -X POST "$api$transfers/$transfer/post" >/dev/null
source_qty="$(curl --silent --show-error --fail-with-body "$balance_url" | jq -r --arg id "$product" '.[] | select(.productId==$id) | .quantityOnHand')"
destination_url="$api/api/companies/$company/branches/$branch/warehouses/$other_warehouse/stock-balances"
destination_qty="$(curl --silent --show-error --fail-with-body "$destination_url" | jq -r --arg id "$product" '.[] | select(.productId==$id) | .quantityOnHand')"
destination_avg="$(curl --silent --show-error --fail-with-body "$destination_url" | jq -r --arg id "$product" '.[] | select(.productId==$id) | .averageUnitCost')"
test "$(jq -n --argjson qty "$source_qty" '$qty == 25')" = "true"
test "$(jq -n --argjson qty "$destination_qty" '$qty == 5')" = "true"
test "$(jq -n --argjson avg "$destination_avg" '$avg == 10.5')" = "true"

overtransfer="$(post_json "$transfers" "$(jq -n --arg fb "$branch" --arg fw "$warehouse" --arg tb "$branch" --arg tw "$other_warehouse" --arg no "OT-$suffix" --arg date "$today" --arg now "$now" --arg key "over-transfer-$suffix" '{fromBranchId:$fb,fromWarehouseId:$fw,toBranchId:$tb,toWarehouseId:$tw,documentNo:$no,businessDate:$date,occurredAtUtc:$now,notes:null,idempotencyKey:$key}')" | jq -r '.id')"
post_json "$transfers/$overtransfer/lines" "$(jq -n --arg product "$product" --arg unit "$piece" '{productId:$product,unitId:$unit,quantity:100,description:null}')" >/dev/null
overtransfer_status="$(curl --silent --output /tmp/aht-pos-overtransfer.json --write-out '%{http_code}' -X POST "$api$transfers/$overtransfer/post")"
test "$overtransfer_status" = "409"

count_product="$(post_json "$catalog/products" "$(jq -n --arg unit "$piece" --arg sku "COUNT-$suffix" '{categoryId:null,unitId:$unit,taxProfileId:null,sku:$sku,name:"Count Only Item",description:null,productType:1,trackInventory:true}')" | jq -r '.id')"

counts="/api/companies/$company/branches/$branch/warehouses/$warehouse/stock-counts"
count="$(post_json "$counts" "$(jq -n --arg no "CNT-$suffix" --arg date "$today" --arg key "count-$suffix" '{documentNo:$no,businessDate:$date,notes:"Cycle count",idempotencyKey:$key}')" | jq -r '.id')"
post_json "$counts/$count/lines" "$(jq -n --arg product "$product" '{productId:$product}')" >/dev/null
post_json "$counts/$count/lines" "$(jq -n --arg product "$count_product" '{productId:$product}')" >/dev/null
curl --silent --show-error --fail-with-body -X POST "$api$counts/$count/submit" >/dev/null
locked_issue="$(post_json "$documents" "$(jq -n --arg no "LOCK-$suffix" --arg date "$today" --arg now "$now" --arg key "locked-$suffix" '{documentType:2,documentNo:$no,businessDate:$date,occurredAtUtc:$now,notes:null,idempotencyKey:$key}')" | jq -r '.id')"
post_json "$documents/$locked_issue/lines" "$(jq -n --arg product "$product" --arg unit "$piece" '{productId:$product,unitId:$unit,quantity:1,unitCost:null,description:null}')" >/dev/null
locked_post_status="$(curl --silent --output /tmp/aht-pos-count-lock.json --write-out '%{http_code}' -X POST "$api$documents/$locked_issue/post")"
test "$locked_post_status" = "409"
count_line="$(curl --silent --show-error --fail-with-body "$api$counts/$count/lines" | jq -r --arg product "$product" '.[] | select(.productId==$product) | .id')"
count_line2="$(curl --silent --show-error --fail-with-body "$api$counts/$count/lines" | jq -r --arg product "$count_product" '.[] | select(.productId==$product) | .id')"
curl --silent --show-error --fail-with-body -H 'Content-Type: application/json' -d '{"countedQuantity":20}' -X PUT "$api$counts/$count/lines/$count_line" >/dev/null
curl --silent --show-error --fail-with-body -H 'Content-Type: application/json' -d '{"countedQuantity":3}' -X PUT "$api$counts/$count/lines/$count_line2" >/dev/null
curl --silent --show-error --fail-with-body -X POST "$api$counts/$count/approve" >/dev/null
curl --silent --show-error --fail-with-body -X POST "$api$counts/$count/approve" >/dev/null
count_status="$(curl --silent --show-error --fail-with-body "$api$counts" | jq -r --arg id "$count" '.[] | select(.id==$id) | .status')"
test "$count_status" = "2"
cancel_count="$(post_json "$counts" "$(jq -n --arg no "CANCEL-CNT-$suffix" --arg date "$today" --arg key "cancel-count-$suffix" '{documentNo:$no,businessDate:$date,notes:"Cancel test",idempotencyKey:$key}')" | jq -r '.id')"
post_json "$counts/$cancel_count/lines" "$(jq -n --arg product "$product" '{productId:$product}')" >/dev/null
curl --silent --show-error --fail-with-body -X POST "$api$counts/$cancel_count/submit" >/dev/null
curl --silent --show-error --fail-with-body -X DELETE "$api$counts/$cancel_count" >/dev/null
cancel_status="$(curl --silent --show-error --fail-with-body "$api$counts" | jq -r --arg id "$cancel_count" '.[] | select(.id==$id) | .status')"
test "$cancel_status" = "3"
count_variance="$(curl --silent --show-error --fail-with-body "$api$counts/$count/lines" | jq -r --arg product "$product" '.[] | select(.productId==$product) | .variance')"
count_positive_variance="$(curl --silent --show-error --fail-with-body "$api$counts/$count/lines" | jq -r --arg product "$count_product" '.[] | select(.productId==$product) | .variance')"
test "$(jq -n --argjson variance "$count_variance" '$variance == -5')" = "true"
test "$(jq -n --argjson variance "$count_positive_variance" '$variance == 3')" = "true"
count_product_qty="$(curl --silent --show-error --fail-with-body "$balance_url" | jq -r --arg id "$count_product" '.[] | select(.productId==$id) | .quantityOnHand')"
test "$(jq -n --argjson qty "$count_product_qty" '$qty == 3')" = "true"
source_after_count="$(curl --silent --show-error --fail-with-body "$balance_url" | jq -r --arg id "$product" '.[] | select(.productId==$id) | .quantityOnHand')"
test "$(jq -n --argjson qty "$source_after_count" '$qty == 20')" = "true"
after_count_issue="$(post_json "$documents" "$(jq -n --arg no "AFTER-CNT-$suffix" --arg date "$today" --arg now "$now" --arg key "after-count-$suffix" '{documentType:2,documentNo:$no,businessDate:$date,occurredAtUtc:$now,notes:null,idempotencyKey:$key}')" | jq -r '.id')"
post_json "$documents/$after_count_issue/lines" "$(jq -n --arg product "$product" --arg unit "$piece" '{productId:$product,unitId:$unit,quantity:1,unitCost:null,description:null}')" >/dev/null
curl --silent --show-error --fail-with-body -X POST "$api$documents/$after_count_issue/post" >/dev/null
source_after_unlock="$(curl --silent --show-error --fail-with-body "$balance_url" | jq -r --arg id "$product" '.[] | select(.productId==$id) | .quantityOnHand')"
test "$(jq -n --argjson qty "$source_after_unlock" '$qty == 19')" = "true"

concurrent_a="$(post_json "$documents" "$(jq -n --arg no "CON-A-$suffix" --arg date "$today" --arg now "$now" --arg key "con-a-$suffix" '{documentType:2,documentNo:$no,businessDate:$date,occurredAtUtc:$now,notes:null,idempotencyKey:$key}')" | jq -r '.id')"
concurrent_b="$(post_json "$documents" "$(jq -n --arg no "CON-B-$suffix" --arg date "$today" --arg now "$now" --arg key "con-b-$suffix" '{documentType:2,documentNo:$no,businessDate:$date,occurredAtUtc:$now,notes:null,idempotencyKey:$key}')" | jq -r '.id')"
post_json "$documents/$concurrent_a/lines" "$(jq -n --arg product "$product" --arg unit "$piece" '{productId:$product,unitId:$unit,quantity:12,unitCost:null,description:null}')" >/dev/null
post_json "$documents/$concurrent_b/lines" "$(jq -n --arg product "$product" --arg unit "$piece" '{productId:$product,unitId:$unit,quantity:12,unitCost:null,description:null}')" >/dev/null
post_status() { curl --silent --output "$2" --write-out '%{http_code}' -X POST "$1"; }
post_status "$api$documents/$concurrent_a/post" /tmp/aht-pos-concurrent-a.json > /tmp/aht-pos-concurrent-a.status &
pid_a=$!
post_status "$api$documents/$concurrent_b/post" /tmp/aht-pos-concurrent-b.json > /tmp/aht-pos-concurrent-b.status &
pid_b=$!
wait "$pid_a"
wait "$pid_b"
status_a="$(cat /tmp/aht-pos-concurrent-a.status)"
status_b="$(cat /tmp/aht-pos-concurrent-b.status)"
if ! { [[ "$status_a" = "204" && "$status_b" = "409" ]] || [[ "$status_a" = "409" && "$status_b" = "204" ]]; }; then
  echo "Concurrent issue statuses were $status_a and $status_b; expected one 204 and one 409." >&2
  exit 1
fi
final_qty="$(curl --silent --show-error --fail-with-body "$balance_url" | jq -r --arg id "$product" '.[] | select(.productId==$id) | .quantityOnHand')"
test "$(jq -n --argjson qty "$final_qty" '$qty == 7')" = "true"

movement_url="$api/api/companies/$company/branches/$branch/warehouses/$warehouse/stock-movements?productId=$product"
movement_count="$(curl --silent --show-error --fail-with-body "$movement_url" | jq 'length')"
test "$movement_count" -eq 6
movement_sum="$(curl --silent --show-error --fail-with-body "$movement_url" | jq '[.[].quantityDelta] | add')"
test "$(jq -n --argjson total "$movement_sum" '$total == 19')" = "true"

duplicate_key_status="$(status_json "$documents" "$(jq -n --arg no "DUP-$suffix" --arg date "$today" --arg now "$now" --arg key "$receipt_key" '{documentType:1,documentNo:$no,businessDate:$date,occurredAtUtc:$now,notes:null,idempotencyKey:$key}')")"
test "$duplicate_key_status" = "409"

service="$(post_json "$catalog/products" "$(jq -n --arg unit "$piece" --arg sku "SERVICE-$suffix" '{categoryId:null,unitId:$unit,taxProfileId:null,sku:$sku,name:"Service",description:null,productType:2,trackInventory:false}')" | jq -r '.id')"
service_doc="$(post_json "$documents" "$(jq -n --arg no "SV-$suffix" --arg date "$today" --arg now "$now" --arg key "service-$suffix" '{documentType:1,documentNo:$no,businessDate:$date,occurredAtUtc:$now,notes:null,idempotencyKey:$key}')" | jq -r '.id')"
service_line_status="$(status_json "$documents/$service_doc/lines" "$(jq -n --arg product "$service" --arg unit "$piece" '{productId:$product,unitId:$unit,quantity:1,unitCost:1,description:null}')")"
test "$service_line_status" = "400"

other_company="$(post_json /api/companies "$(jq -n --arg code "OTHER-$suffix" '{code:$code,name:"Other Company",currencyCode:"EGP",timeZoneId:"Egypt Standard Time"}')" | jq -r '.id')"
other_branch="$(post_json "/api/companies/$other_company/branches" '{"code":"MAIN","name":"Other Branch"}' | jq -r '.id')"
other_wh="$(post_json "/api/companies/$other_company/branches/$other_branch/warehouses" '{"code":"MAIN","name":"Other Warehouse"}' | jq -r '.id')"
other_docs="/api/companies/$other_company/branches/$other_branch/warehouses/$other_wh/stock-documents"
cross_doc="$(post_json "$other_docs" "$(jq -n --arg no "CROSS-$suffix" --arg date "$today" --arg now "$now" --arg key "cross-$suffix" '{documentType:1,documentNo:$no,businessDate:$date,occurredAtUtc:$now,notes:null,idempotencyKey:$key}')" | jq -r '.id')"
cross_line_status="$(status_json "$other_docs/$cross_doc/lines" "$(jq -n --arg product "$product" --arg unit "$piece" '{productId:$product,unitId:$unit,quantity:1,unitCost:1,description:null}')")"
test "$cross_line_status" = "400"

echo "Inventory API smoke tests passed: receipt, weighted-average costing, issue, idempotent posting, negative-stock rejection with rollback, unit conversion, movement history, service exclusion, and tenant isolation."

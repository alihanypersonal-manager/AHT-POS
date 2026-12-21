#!/usr/bin/env bash
set -euo pipefail

: "${AHT_POS_TEST_CONNECTION_STRING:?AHT_POS_TEST_CONNECTION_STRING is required}"
export ASPNETCORE_ENVIRONMENT=Development
export ConnectionStrings__AhtPos="$AHT_POS_TEST_CONNECTION_STRING"

dotnet run --project backend/AhtPos.Api/AhtPos.Api.csproj --configuration Release --no-launch-profile --urls http://127.0.0.1:5084 > /tmp/aht-pos-purchasing-api.log 2>&1 &
API_PID=$!
cleanup() { kill "$API_PID" 2>/dev/null || true; wait "$API_PID" 2>/dev/null || true; }
trap cleanup EXIT
ready=0
for attempt in $(seq 1 45); do
  if curl --silent --fail http://127.0.0.1:5084/health/live >/dev/null; then ready=1; break; fi
  sleep 2
done
if [ "$ready" -ne 1 ]; then cat /tmp/aht-pos-purchasing-api.log; exit 1; fi

api=http://127.0.0.1:5084
suffix="$(date +%s)-$RANDOM"
post_json() {
  local status
  status="$(curl --silent --show-error --output /tmp/aht-pos-purchasing-response.json --write-out '%{http_code}' -H 'Content-Type: application/json' -d "$2" "$api$1")"
  if [[ "$status" -lt 200 || "$status" -ge 300 ]]; then cat /tmp/aht-pos-purchasing-response.json >&2; cat /tmp/aht-pos-purchasing-api.log >&2; return 1; fi
  cat /tmp/aht-pos-purchasing-response.json
}
status_json() { curl --silent --output /tmp/aht-pos-purchasing-response.json --write-out '%{http_code}' --silent --show-error -H 'Content-Type: application/json' -d "$2" "$api$1"; }

company="$(post_json /api/companies "$(jq -n --arg code "BUY-$suffix" '{code:$code,name:"Purchasing Company",currencyCode:"EGP",timeZoneId:"Egypt Standard Time"}')" | jq -r '.id')"
branch="$(post_json "/api/companies/$company/branches" '{"code":"MAIN","name":"Main Branch"}' | jq -r '.id')"
warehouse="$(post_json "/api/companies/$company/branches/$branch/warehouses" '{"code":"MAIN","name":"Main Warehouse"}' | jq -r '.id')"
supplier="$(post_json "/api/companies/$company/suppliers" '{"code":"SUP-01","name":"Test Supplier","phone":null,"email":"supplier@example.test","address":null,"taxRegistrationNo":null,"notes":null}' | jq -r '.id')"
payment_method="$(post_json "/api/companies/$company/payment-methods" '{"code":"CASH","name":"Cash","isCash":true}' | jq -r '.id')"
tax_exclusive="$(post_json "/api/companies/$company/tax-profiles" '{"code":"VAT14-EX","name":"VAT 14% Exclusive","rate":14,"isInclusive":false}' | jq -r '.id')"
tax_inclusive="$(post_json "/api/companies/$company/tax-profiles" '{"code":"VAT14-IN","name":"VAT 14% Inclusive","rate":14,"isInclusive":true}' | jq -r '.id')"
catalog="/api/companies/$company/catalog"
piece="$(post_json "$catalog/units" '{"code":"PCS","name":"Piece","decimalPlaces":0}' | jq -r '.id')"
carton="$(post_json "$catalog/units" '{"code":"CTN","name":"Carton","decimalPlaces":0}' | jq -r '.id')"
product="$(post_json "$catalog/products" "$(jq -n --arg unit "$piece" --arg sku "PURSKU-$suffix" '{categoryId:null,unitId:$unit,taxProfileId:null,sku:$sku,name:"Purchasing Item",description:null,productType:1,trackInventory:true}')" | jq -r '.id')"
post_json "$catalog/products/$product/units" "$(jq -n --arg unit "$carton" '{unitId:$unit,conversionToBase:12}')" >/dev/null

invoices="/api/companies/$company/branches/$branch/purchase-invoices"
today="$(date -u +%F)"
invoice="$(post_json "$invoices" "$(jq -n --arg supplier "$supplier" --arg warehouse "$warehouse" --arg no "PI-$suffix" --arg date "$today" --arg key "invoice-$suffix" '{supplierId:$supplier,warehouseId:$warehouse,documentNo:$no,supplierInvoiceNo:"SUP-INV-100",businessDate:$date,dueDate:null,notes:"Purchase smoke test",idempotencyKey:$key}')" | jq -r '.id')"
line1="$(post_json "$invoices/$invoice/lines" "$(jq -n --arg product "$product" --arg unit "$piece" --arg tax "$tax_exclusive" '{productId:$product,unitId:$unit,quantity:2,unitCost:100,discountAmount:0,taxProfileId:$tax,description:"Exclusive VAT line"}')" | jq -r '.id')"
line2="$(post_json "$invoices/$invoice/lines" "$(jq -n --arg product "$product" --arg unit "$piece" --arg tax "$tax_inclusive" '{productId:$product,unitId:$unit,quantity:1,unitCost:114,discountAmount:0,taxProfileId:$tax,description:"Inclusive VAT line"}')" | jq -r '.id')"
lines_url="$api$invoices/$invoice/lines"
line1_net="$(curl --silent --show-error --fail-with-body "$lines_url" | jq -r --arg id "$line1" '.[] | select(.id==$id) | .lineNet')"
line1_tax="$(curl --silent --show-error --fail-with-body "$lines_url" | jq -r --arg id "$line1" '.[] | select(.id==$id) | .taxAmount')"
line2_net="$(curl --silent --show-error --fail-with-body "$lines_url" | jq -r --arg id "$line2" '.[] | select(.id==$id) | .lineNet')"
line2_tax="$(curl --silent --show-error --fail-with-body "$lines_url" | jq -r --arg id "$line2" '.[] | select(.id==$id) | .taxAmount')"
test "$(jq -n --argjson x "$line1_net" '$x==200')" = "true"
test "$(jq -n --argjson x "$line1_tax" '$x==28')" = "true"
test "$(jq -n --argjson x "$line2_net" '$x==100')" = "true"
test "$(jq -n --argjson x "$line2_tax" '$x==14')" = "true"
invoice_row="$(curl --silent --show-error --fail-with-body "$api$invoices" | jq -c --arg id "$invoice" '.[] | select(.id==$id)')"
test "$(printf '%s' "$invoice_row" | jq -e '.subtotal == 314 and .taxTotal == 42 and .grandTotal == 342')" = "true"
product_deactivate_draft_status="$(curl --silent --output /tmp/aht-pos-product-draft.json --write-out '%{http_code}' -X DELETE "$api$catalog/products/$product")"
supplier_deactivate_draft_status="$(curl --silent --output /tmp/aht-pos-supplier-draft.json --write-out '%{http_code}' -X DELETE "$api/api/companies/$company/suppliers/$supplier")"
test "$product_deactivate_draft_status" = "409"
test "$supplier_deactivate_draft_status" = "409"
curl --silent --show-error --fail-with-body -X POST "$api$invoices/$invoice/post" >/dev/null
curl --silent --show-error --fail-with-body -X POST "$api$invoices/$invoice/post" >/dev/null
balance_url="$api/api/companies/$company/branches/$branch/warehouses/$warehouse/stock-balances"
qty="$(curl --silent --show-error --fail-with-body "$balance_url" | jq -r --arg id "$product" '.[] | select(.productId==$id) | .quantityOnHand')"
avg="$(curl --silent --show-error --fail-with-body "$balance_url" | jq -r --arg id "$product" '.[] | select(.productId==$id) | .averageUnitCost')"
test "$(jq -n --argjson x "$qty" '$x==3')" = "true"
test "$(jq -n --argjson x "$avg" '$x==100')" = "true"

invoice2="$(post_json "$invoices" "$(jq -n --arg supplier "$supplier" --arg warehouse "$warehouse" --arg no "PI2-$suffix" --arg date "$today" --arg key "invoice2-$suffix" '{supplierId:$supplier,warehouseId:$warehouse,documentNo:$no,supplierInvoiceNo:null,businessDate:$date,dueDate:null,notes:null,idempotencyKey:$key}')" | jq -r '.id')"
post_json "$invoices/$invoice2/lines" "$(jq -n --arg product "$product" --arg unit "$carton" '{productId:$product,unitId:$unit,quantity:1,unitCost:120,discountAmount:0,taxProfileId:null,description:"Carton receipt"}')" >/dev/null
curl --silent --show-error --fail-with-body -X POST "$api$invoices/$invoice2/post" >/dev/null
qty="$(curl --silent --show-error --fail-with-body "$balance_url" | jq -r --arg id "$product" '.[] | select(.productId==$id) | .quantityOnHand')"
avg="$(curl --silent --show-error --fail-with-body "$balance_url" | jq -r --arg id "$product" '.[] | select(.productId==$id) | .averageUnitCost')"
test "$(jq -n --argjson x "$qty" '$x==15')" = "true"
test "$(jq -n --argjson x "$avg" '$x==28')" = "true"

payments="/api/companies/$company/supplier-payments"
payment1="$(post_json "$payments" "$(jq -n --arg supplier "$supplier" --arg invoice "$invoice" --arg method "$payment_method" --arg date "$today" --arg key "pay1-$suffix" '{supplierId:$supplier,purchaseInvoiceId:$invoice,paymentMethodId:$method,paymentDate:$date,amount:100,reference:"PAY-001",notes:null,idempotencyKey:$key}')" | jq -r '.id')"
payment_method_deactivate_status="$(curl --silent --output /tmp/aht-pos-method-draft.json --write-out '%{http_code}' -X DELETE "$api/api/companies/$company/payment-methods/$payment_method")"
test "$payment_method_deactivate_status" = "409"
curl --silent --show-error --fail-with-body -X POST "$api$payments/$payment1/post" >/dev/null
payment2="$(post_json "$payments" "$(jq -n --arg supplier "$supplier" --arg method "$payment_method" --arg date "$today" --arg key "pay2-$suffix" '{supplierId:$supplier,purchaseInvoiceId:null,paymentMethodId:$method,paymentDate:$date,amount:200,reference:"UNALLOCATED",notes:null,idempotencyKey:$key}')" | jq -r '.id')"
curl --silent --show-error --fail-with-body -X POST "$api$payments/$payment2/post" >/dev/null
overpay="$(post_json "$payments" "$(jq -n --arg supplier "$supplier" --arg invoice "$invoice" --arg method "$payment_method" --arg date "$today" --arg key "overpay-$suffix" '{supplierId:$supplier,purchaseInvoiceId:$invoice,paymentMethodId:$method,paymentDate:$date,amount:250,reference:"OVERPAY",notes:null,idempotencyKey:$key}')" | jq -r '.id')"
overpay_status="$(curl --silent --output /tmp/aht-pos-overpay.json --write-out '%{http_code}' -X POST "$api$payments/$overpay/post")"
test "$overpay_status" = "409"

returns="/api/companies/$company/branches/$branch/purchase-returns"
return1="$(post_json "$returns" "$(jq -n --arg supplier "$supplier" --arg warehouse "$warehouse" --arg invoice "$invoice" --arg no "PR-$suffix" --arg date "$today" --arg key "return-$suffix" '{supplierId:$supplier,warehouseId:$warehouse,purchaseInvoiceId:$invoice,documentNo:$no,businessDate:$date,notes:"Return one item",idempotencyKey:$key}')" | jq -r '.id')"
post_json "$returns/$return1/lines" "$(jq -n --arg line "$line1" '{purchaseInvoiceLineId:$line,productId:null,unitId:null,quantity:1,returnUnitPrice:null,description:"Return one"}')" >/dev/null
curl --silent --show-error --fail-with-body -X POST "$api$returns/$return1/post" >/dev/null
qty="$(curl --silent --show-error --fail-with-body "$balance_url" | jq -r --arg id "$product" '.[] | select(.productId==$id) | .quantityOnHand')"
avg="$(curl --silent --show-error --fail-with-body "$balance_url" | jq -r --arg id "$product" '.[] | select(.productId==$id) | .averageUnitCost')"
test "$(jq -n --argjson x "$qty" '$x==14')" = "true"
test "$(jq -n --argjson x "$avg" '$x==28')" = "true"

overreturn="$(post_json "$returns" "$(jq -n --arg supplier "$supplier" --arg warehouse "$warehouse" --arg invoice "$invoice" --arg no "PR2-$suffix" --arg date "$today" --arg key "return2-$suffix" '{supplierId:$supplier,warehouseId:$warehouse,purchaseInvoiceId:$invoice,documentNo:$no,businessDate:$date,notes:null,idempotencyKey:$key}')" | jq -r '.id')"
post_json "$returns/$overreturn/lines" "$(jq -n --arg line "$line1" '{purchaseInvoiceLineId:$line,productId:null,unitId:null,quantity:2,returnUnitPrice:null,description:null}')" >/dev/null
overreturn_status="$(curl --silent --output /tmp/aht-pos-overreturn.json --write-out '%{http_code}' -X POST "$api$returns/$overreturn/post")"
test "$overreturn_status" = "409"

statement_url="$api/api/companies/$company/suppliers/$supplier/statement"
statement="$(curl --silent --show-error --fail-with-body "$statement_url")"
final_balance="$(printf '%s' "$statement" | jq -r '.[-1].runningBalance')"
test "$(jq -n --argjson x "$final_balance" '$x==48')" = "true"
movement_url="$api/api/companies/$company/branches/$branch/warehouses/$warehouse/stock-movements?productId=$product"
purchase_movement_count="$(curl --silent --show-error --fail-with-body "$movement_url" | jq '[.[] | select(.sourceDocumentType==5 or .sourceDocumentType==6)] | length')"
test "$purchase_movement_count" -eq 4

echo "Purchasing API smoke tests passed: tax inclusive/exclusive snapshots, purchase receipt weighted-average cost, partial/unallocated supplier payments, overpayment rejection, purchase return valuation at current average cost, return quantity limits, and supplier statement."

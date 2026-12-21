#!/usr/bin/env bash
set -euo pipefail

: "${AHT_POS_TEST_CONNECTION_STRING:?AHT_POS_TEST_CONNECTION_STRING is required}"
export ASPNETCORE_ENVIRONMENT=Development
export ConnectionStrings__AhtPos="$AHT_POS_TEST_CONNECTION_STRING"

dotnet run --project backend/AhtPos.Api/AhtPos.Api.csproj --configuration Release --no-launch-profile --urls http://127.0.0.1:5085 > /tmp/aht-pos-sales-api.log 2>&1 &
API_PID=$!
cleanup(){ kill "$API_PID" 2>/dev/null || true; wait "$API_PID" 2>/dev/null || true; }
trap cleanup EXIT
ready=0
for attempt in $(seq 1 45); do
  if curl --silent --fail http://127.0.0.1:5085/health/live >/dev/null; then ready=1; break; fi
  sleep 2
done
if [ "$ready" -ne 1 ]; then cat /tmp/aht-pos-sales-api.log; exit 1; fi

api=http://127.0.0.1:5085
suffix="$(date +%s)-$RANDOM"
post_json(){
  local status
  status="$(curl --silent --show-error --output /tmp/aht-pos-sales-response.json --write-out '%{http_code}' -H 'Content-Type: application/json' -d "$2" "$api$1")"
  if [[ "$status" -lt 200 || "$status" -ge 300 ]]; then cat /tmp/aht-pos-sales-response.json >&2; cat /tmp/aht-pos-sales-api.log >&2; return 1; fi
  cat /tmp/aht-pos-sales-response.json
}
company="$(post_json /api/companies "$(jq -n --arg code "SALE-$suffix" '{code:$code,name:"Sales Company",currencyCode:"EGP",timeZoneId:"Egypt Standard Time"}')" | jq -r '.id')"
branch="$(post_json "/api/companies/$company/branches" '{"code":"MAIN","name":"Main Branch"}' | jq -r '.id')"
warehouse="$(post_json "/api/companies/$company/branches/$branch/warehouses" '{"code":"MAIN","name":"Main Warehouse"}' | jq -r '.id')"
customer="$(post_json "/api/companies/$company/customers" '{"code":"C-001","name":"Test Customer","phone":"01000000000","email":"customer@example.test","address":"Cairo","taxRegistrationNo":null,"notes":null,"creditLimit":5000}' | jq -r '.id')"
payment_method="$(post_json "/api/companies/$company/payment-methods" '{"code":"CASH","name":"Cash","isCash":true}' | jq -r '.id')"
tax_exclusive="$(post_json "/api/companies/$company/tax-profiles" '{"code":"VAT14-EX","name":"VAT 14% Exclusive","rate":14,"isInclusive":false}' | jq -r '.id')"
tax_inclusive="$(post_json "/api/companies/$company/tax-profiles" '{"code":"VAT14-IN","name":"VAT 14% Inclusive","rate":14,"isInclusive":true}' | jq -r '.id')"
catalog="/api/companies/$company/catalog"
piece="$(post_json "$catalog/units" '{"code":"PCS","name":"Piece","decimalPlaces":0}' | jq -r '.id')"
product="$(post_json "$catalog/products" "$(jq -n --arg unit "$piece" --arg sku "SALES-$suffix" '{categoryId:null,unitId:$unit,taxProfileId:null,sku:$sku,name:"POS Sales Item",description:null,productType:1,trackInventory:true}')" | jq -r '.id')"

stock_docs="/api/companies/$company/branches/$branch/warehouses/$warehouse/stock-documents"
receipt="$(post_json "$stock_docs" "$(jq -n --arg no "OPEN-$suffix" --arg date "$(date -u +%F)" --arg key "open-$suffix" '{documentType:1,documentNo:$no,businessDate:$date,occurredAtUtc:"2026-12-21T00:00:00Z",notes:"Opening stock for POS test",idempotencyKey:$key}')" | jq -r '.id')"
post_json "$stock_docs/$receipt/lines" "$(jq -n --arg product "$product" --arg unit "$piece" '{productId:$product,unitId:$unit,quantity:10,unitCost:50,description:"Opening stock"}')" >/dev/null
curl --silent --show-error --fail-with-body -X POST "$api$stock_docs/$receipt/post" >/dev/null

sales="/api/companies/$company/branches/$branch/sales-invoices"
today="$(date -u +%F)"
invoice="$(post_json "$sales" "$(jq -n --arg warehouse "$warehouse" --arg customer "$customer" --arg no "SI-$suffix" --arg date "$today" --arg key "sale-$suffix" '{warehouseId:$warehouse,customerId:$customer,documentNo:$no,businessDate:$date,currencyCode:"EGP",notes:"Sales smoke test",customerNameSnapshot:null,idempotencyKey:$key}')" | jq -r '.id')"
line1="$(post_json "$sales/$invoice/lines" "$(jq -n --arg product "$product" --arg unit "$piece" --arg tax "$tax_exclusive" '{productId:$product,unitId:$unit,quantity:2,unitPrice:100,discountAmount:0,taxProfileId:$tax,description:"Exclusive VAT sale"}')" | jq -r '.id')"
line2="$(post_json "$sales/$invoice/lines" "$(jq -n --arg product "$product" --arg unit "$piece" --arg tax "$tax_inclusive" '{productId:$product,unitId:$unit,quantity:1,unitPrice:114,discountAmount:0,taxProfileId:$tax,description:"Inclusive VAT sale"}')" | jq -r '.id')"
invoice_row="$(curl --silent --show-error --fail-with-body "$api$sales" | jq -c --arg id "$invoice" '.[] | select(.id==$id)')"
test "$(printf '%s' "$invoice_row" | jq -e '.subtotal==314 and .taxTotal==42 and .grandTotal==342')" = "true"
line1_cogs_before="$(curl --silent --show-error --fail-with-body "$api$sales/$invoice/lines" | jq -r --arg id "$line1" '.[]|select(.id==$id)|.cogsAmount')"
test "$(jq -n --argjson x "$line1_cogs_before" '$x==0')" = "true"
product_deactivate_status="$(curl --silent --output /tmp/aht-pos-sales-product-draft.json --write-out '%{http_code}' -X DELETE "$api$catalog/products/$product")"
customer_deactivate_status="$(curl --silent --output /tmp/aht-pos-sales-customer-draft.json --write-out '%{http_code}' -X DELETE "$api/api/companies/$company/customers/$customer")"
test "$product_deactivate_status" = "409"
test "$customer_deactivate_status" = "409"
curl --silent --show-error --fail-with-body -X POST "$api$sales/$invoice/post" >/dev/null
curl --silent --show-error --fail-with-body -X POST "$api$sales/$invoice/post" >/dev/null
lines="$(curl --silent --show-error --fail-with-body "$api$sales/$invoice/lines")"
test "$(printf '%s' "$lines" | jq -e --arg id "$line1" '.[]|select(.id==$id)|.cogsUnitCost==50 and .cogsAmount==100')" = "true"
test "$(printf '%s' "$lines" | jq -e --arg id "$line2" '.[]|select(.id==$id)|.cogsUnitCost==50 and .cogsAmount==50')" = "true"
balance_url="$api/api/companies/$company/branches/$branch/warehouses/$warehouse/stock-balances"
qty="$(curl --silent --show-error --fail-with-body "$balance_url" | jq -r --arg id "$product" '.[]|select(.productId==$id)|.quantityOnHand')"
avg="$(curl --silent --show-error --fail-with-body "$balance_url" | jq -r --arg id "$product" '.[]|select(.productId==$id)|.averageUnitCost')"
test "$(jq -n --argjson x "$qty" '$x==7')" = "true"
test "$(jq -n --argjson x "$avg" '$x==50')" = "true"

payments="/api/companies/$company/payments"
payment1="$(post_json "$payments" "$(jq -n --arg branch "$branch" --arg customer "$customer" --arg invoice "$invoice" --arg method "$payment_method" '{branchId:$branch,customerId:$customer,salesInvoiceId:$invoice,salesReturnId:null,paymentMethodId:$method,amount:100,direction:1,referenceNo:"RCPT-001",notes:null,idempotencyKey:"receipt-one"}')" | jq -r '.id')"
curl --silent --show-error --fail-with-body -X POST "$api$payments/$payment1/post" >/dev/null
payment2="$(post_json "$payments" "$(jq -n --arg branch "$branch" --arg customer "$customer" --arg method "$payment_method" '{branchId:$branch,customerId:$customer,salesInvoiceId:null,salesReturnId:null,paymentMethodId:$method,amount:200,direction:1,referenceNo:"UNALLOCATED",notes:null,idempotencyKey:"receipt-two"}')" | jq -r '.id')"
method_draft_status="$(curl --silent --output /tmp/aht-pos-sales-method-draft.json --write-out '%{http_code}' -X DELETE "$api/api/companies/$company/payment-methods/$payment_method")"
test "$method_draft_status" = "409"
curl --silent --show-error --fail-with-body -X POST "$api$payments/$payment2/post" >/dev/null
over_receipt="$(post_json "$payments" "$(jq -n --arg branch "$branch" --arg customer "$customer" --arg invoice "$invoice" --arg method "$payment_method" '{branchId:$branch,customerId:$customer,salesInvoiceId:$invoice,salesReturnId:null,paymentMethodId:$method,amount:50,direction:1,referenceNo:"OVER-RECEIPT",notes:null,idempotencyKey:"receipt-over"}')" | jq -r '.id')"
over_receipt_status="$(curl --silent --output /tmp/aht-pos-sales-overreceipt.json --write-out '%{http_code}' -X POST "$api$payments/$over_receipt/post")"
test "$over_receipt_status" = "409"

returns="/api/companies/$company/branches/$branch/sales-returns"
return1="$(post_json "$returns" "$(jq -n --arg invoice "$invoice" --arg warehouse "$warehouse" --arg no "SR-$suffix" --arg date "$today" --arg key "return-$suffix" '{salesInvoiceId:$invoice,warehouseId:$warehouse,documentNo:$no,businessDate:$date,notes:"Return one item",idempotencyKey:$key}')" | jq -r '.id')"
post_json "$returns/$return1/lines" "$(jq -n --arg line "$line1" '{salesInvoiceLineId:$line,quantity:1}')" >/dev/null
curl --silent --show-error --fail-with-body -X POST "$api$returns/$return1/post" >/dev/null
qty="$(curl --silent --show-error --fail-with-body "$balance_url" | jq -r --arg id "$product" '.[]|select(.productId==$id)|.quantityOnHand')"
avg="$(curl --silent --show-error --fail-with-body "$balance_url" | jq -r --arg id "$product" '.[]|select(.productId==$id)|.averageUnitCost')"
test "$(jq -n --argjson x "$qty" '$x==8')" = "true"
test "$(jq -n --argjson x "$avg" '$x==50')" = "true"

overreturn="$(post_json "$returns" "$(jq -n --arg invoice "$invoice" --arg warehouse "$warehouse" --arg no "SR2-$suffix" --arg date "$today" --arg key "return2-$suffix" '{salesInvoiceId:$invoice,warehouseId:$warehouse,documentNo:$no,businessDate:$date,notes:null,idempotencyKey:$key}')" | jq -r '.id')"
post_json "$returns/$overreturn/lines" "$(jq -n --arg line "$line1" '{salesInvoiceLineId:$line,quantity:2}')" >/dev/null
overreturn_status="$(curl --silent --output /tmp/aht-pos-sales-overreturn.json --write-out '%{http_code}' -X POST "$api$returns/$overreturn/post")"
test "$overreturn_status" = "409"

refund="$(post_json "$payments" "$(jq -n --arg branch "$branch" --arg customer "$customer" --arg invoice "$invoice" --arg ret "$return1" --arg method "$payment_method" '{branchId:$branch,customerId:$customer,salesInvoiceId:$invoice,salesReturnId:$ret,paymentMethodId:$method,amount:50,direction:2,referenceNo:"REFUND-001",notes:null,idempotencyKey:"refund-one"}')" | jq -r '.id')"
curl --silent --show-error --fail-with-body -X POST "$api$payments/$refund/post" >/dev/null
over_refund="$(post_json "$payments" "$(jq -n --arg branch "$branch" --arg customer "$customer" --arg invoice "$invoice" --arg ret "$return1" --arg method "$payment_method" '{branchId:$branch,customerId:$customer,salesInvoiceId:$invoice,salesReturnId:$ret,paymentMethodId:$method,amount:70,direction:2,referenceNo:"REFUND-OVER",notes:null,idempotencyKey:"refund-over"}')" | jq -r '.id')"
over_refund_status="$(curl --silent --output /tmp/aht-pos-sales-overrefund.json --write-out '%{http_code}' -X POST "$api$payments/$over_refund/post")"
test "$over_refund_status" = "409"

statement="$(curl --silent --show-error --fail-with-body "$api/api/companies/$company/customers/$customer/statement")"
final_balance="$(printf '%s' "$statement" | jq -r '.[-1].runningBalance')"
test "$(jq -n --argjson x "$final_balance" '$x==-22')" = "true"
movement_url="$api/api/companies/$company/branches/$branch/warehouses/$warehouse/stock-movements?productId=$product"
sales_movement_count="$(curl --silent --show-error --fail-with-body "$movement_url" | jq '[.[]|select(.sourceDocumentType==7 or .sourceDocumentType==8)]|length')"
test "$sales_movement_count" -eq 3

echo "Sales API smoke tests passed: tax totals, stock/COGS posting, partial and unallocated receipts, supplier-wide over-receipt protection, original-cost returns, quantity limits, refunds, and customer statement."

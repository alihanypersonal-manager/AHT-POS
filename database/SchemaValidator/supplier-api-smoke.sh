#!/usr/bin/env bash
set -euo pipefail

: "${AHT_POS_TEST_CONNECTION_STRING:?AHT_POS_TEST_CONNECTION_STRING is required}"
export ASPNETCORE_ENVIRONMENT=Development
export ConnectionStrings__AhtPos="$AHT_POS_TEST_CONNECTION_STRING"

dotnet run --project backend/AhtPos.Api/AhtPos.Api.csproj --configuration Release --no-launch-profile --urls http://127.0.0.1:5083 > /tmp/aht-pos-purchasing-api.log 2>&1 &
API_PID=$!
cleanup() { kill "$API_PID" 2>/dev/null || true; wait "$API_PID" 2>/dev/null || true; }
trap cleanup EXIT
ready=0
for attempt in $(seq 1 45); do
  if curl --silent --fail http://127.0.0.1:5083/health/live >/dev/null; then ready=1; break; fi
  sleep 2
done
if [ "$ready" -ne 1 ]; then cat /tmp/aht-pos-purchasing-api.log; exit 1; fi

api=http://127.0.0.1:5083
suffix="$(date +%s)-$RANDOM"
post_json() {
  local status
  status="$(curl --silent --show-error --output /tmp/aht-pos-purchasing-response.json --write-out '%{http_code}' -H 'Content-Type: application/json' -d "$2" "$api$1")"
  if [[ "$status" -lt 200 || "$status" -ge 300 ]]; then cat /tmp/aht-pos-purchasing-response.json >&2; cat /tmp/aht-pos-purchasing-api.log >&2; return 1; fi
  cat /tmp/aht-pos-purchasing-response.json
}
status_json() { curl --silent --output /tmp/aht-pos-purchasing-response.json --write-out '%{http_code}' --silent --show-error -H 'Content-Type: application/json' -d "$2" "$api$1"; }
company="$(post_json /api/companies "$(jq -n --arg code "SUP-$suffix" '{code:$code,name:"Supplier Company",currencyCode:"EGP",timeZoneId:"Egypt Standard Time"}')" | jq -r '.id')"
suppliers="/api/companies/$company/suppliers"
supplier_body="$(jq -n --arg code "SUP-001" '{code:$code,name:"Alpha Supplier",phone:"01000000000",email:"alpha@example.test",address:"Cairo",taxRegistrationNo:"TAX-001",notes:"Supplier smoke test"}')"
supplier="$(post_json "$suppliers" "$supplier_body" | jq -r '.id')"
list_count="$(curl --silent --show-error --fail-with-body "$api$suppliers" | jq 'length')"
test "$list_count" -eq 1
updated_body="$(jq -n --arg code "SUP-001" '{code:$code,name:"Alpha Supplier Updated",phone:"01000000001",email:"updated@example.test",address:"Giza",taxRegistrationNo:"TAX-002",notes:null}')"
update_status="$(curl --silent --output /tmp/aht-pos-supplier-update.json --write-out '%{http_code}' -X PUT -H 'Content-Type: application/json' -d "$updated_body" "$api$suppliers/$supplier")"
test "$update_status" = "204"
duplicate_status="$(status_json "$suppliers" "$supplier_body")"
test "$duplicate_status" = "409"
invalid_email_body="$(jq -n '{code:"BAD-EMAIL",name:"Bad Email",phone:null,email:"not-an-email",address:null,taxRegistrationNo:null,notes:null}')"
invalid_email_status="$(status_json "$suppliers" "$invalid_email_body")"
test "$invalid_email_status" = "400"
other_company="$(post_json /api/companies "$(jq -n --arg code "SUPB-$suffix" '{code:$code,name:"Other Supplier Company",currencyCode:"EGP",timeZoneId:"Egypt Standard Time"}')" | jq -r '.id')"
other_suppliers="/api/companies/$other_company/suppliers"
same_code_other_company="$(post_json "$other_suppliers" "$supplier_body" | jq -r '.id')"
cross_tenant_status="$(curl --silent --output /tmp/aht-pos-supplier-cross.json --write-out '%{http_code}' -X PUT -H 'Content-Type: application/json' -d "$updated_body" "$api$other_suppliers/$supplier")"
test "$cross_tenant_status" = "404"
deactivate_status="$(curl --silent --output /tmp/aht-pos-supplier-deactivate.json --write-out '%{http_code}' -X DELETE "$api$suppliers/$supplier")"
test "$deactivate_status" = "204"
active_flag="$(curl --silent --show-error --fail-with-body "$api$suppliers" | jq -r --arg id "$supplier" '.[] | select(.id==$id) | .isActive')"
test "$active_flag" = "false"

echo "Supplier API smoke tests passed: CRUD, email validation, company-scoped uniqueness, tenant isolation, and safe deactivation."

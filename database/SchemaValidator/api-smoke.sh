#!/usr/bin/env bash
set -euo pipefail

: "${AHT_POS_TEST_CONNECTION_STRING:?AHT_POS_TEST_CONNECTION_STRING is required}"
export ASPNETCORE_ENVIRONMENT=Development
export ConnectionStrings__AhtPos="$AHT_POS_TEST_CONNECTION_STRING"

dotnet run --project backend/AhtPos.Api/AhtPos.Api.csproj --configuration Release --no-launch-profile --urls http://127.0.0.1:5080 > /tmp/aht-pos-api.log 2>&1 &
API_PID=$!
cleanup() {
  kill "$API_PID" 2>/dev/null || true
  wait "$API_PID" 2>/dev/null || true
}
trap cleanup EXIT

ready=0
for attempt in $(seq 1 45); do
  if curl --silent --fail http://127.0.0.1:5080/health/live >/dev/null; then ready=1; break; fi
  sleep 2
done
if [ "$ready" -ne 1 ]; then
  cat /tmp/aht-pos-api.log
  echo "API did not become ready."
  exit 1
fi

suffix="$(date +%s)-$RANDOM"
company_json="$(curl --silent --show-error --fail-with-body -H 'Content-Type: application/json' \
  -d "{\"code\":\"API-$suffix\",\"name\":\"API Smoke Company\",\"currencyCode\":\"EGP\",\"timeZoneId\":\"Egypt Standard Time\"}" \
  http://127.0.0.1:5080/api/companies)"
company_id="$(printf '%s' "$company_json" | jq -r '.id')"
test -n "$company_id" && test "$company_id" != "null"

branch_json="$(curl --silent --show-error --fail-with-body -H 'Content-Type: application/json' \
  -d "{\"code\":\"MAIN\",\"name\":\"Main Branch\"}" \
  "http://127.0.0.1:5080/api/companies/$company_id/branches")"
branch_id="$(printf '%s' "$branch_json" | jq -r '.id')"
test -n "$branch_id" && test "$branch_id" != "null"

warehouse_json="$(curl --silent --show-error --fail-with-body -H 'Content-Type: application/json' \
  -d "{\"code\":\"MAIN\",\"name\":\"Main Warehouse\"}" \
  "http://127.0.0.1:5080/api/companies/$company_id/branches/$branch_id/warehouses")"
warehouse_id="$(printf '%s' "$warehouse_json" | jq -r '.id')"
test -n "$warehouse_id" && test "$warehouse_id" != "null"

curl --silent --show-error --fail-with-body -X PUT -H 'Content-Type: application/json' \
  -d "{\"code\":\"API-$suffix\",\"name\":\"Updated Smoke Company\",\"currencyCode\":\"EGP\",\"timeZoneId\":\"Egypt Standard Time\"}" \
  "http://127.0.0.1:5080/api/companies/$company_id" >/dev/null
curl --silent --show-error --fail-with-body -X PUT -H 'Content-Type: application/json' \
  -d '{"code":"MAIN","name":"Updated Main Branch"}' \
  "http://127.0.0.1:5080/api/companies/$company_id/branches/$branch_id" >/dev/null
curl --silent --show-error --fail-with-body -X PUT -H 'Content-Type: application/json' \
  -d '{"code":"MAIN","name":"Updated Main Warehouse"}' \
  "http://127.0.0.1:5080/api/companies/$company_id/branches/$branch_id/warehouses/$warehouse_id" >/dev/null

other_company_json="$(curl --silent --show-error --fail-with-body -H 'Content-Type: application/json' \
  -d "{\"code\":\"OTHER-$suffix\",\"name\":\"Other Company\",\"currencyCode\":\"EGP\",\"timeZoneId\":\"Egypt Standard Time\"}" \
  http://127.0.0.1:5080/api/companies)"
other_company_id="$(printf '%s' "$other_company_json" | jq -r '.id')"
cross_tenant_status="$(curl --silent --output /tmp/aht-pos-cross-tenant.json --write-out '%{http_code}' \
  -H 'Content-Type: application/json' -d '{"code":"BAD","name":"Cross Tenant"}' \
  "http://127.0.0.1:5080/api/companies/$other_company_id/branches/$branch_id/warehouses")"
test "$cross_tenant_status" = "404"

curl --silent --show-error --fail-with-body -X DELETE "http://127.0.0.1:5080/api/companies/$company_id" >/dev/null
branch_active="$(curl --silent --show-error --fail-with-body "http://127.0.0.1:5080/api/companies/$company_id/branches" | jq -r --arg id "$branch_id" '.[] | select(.id == $id) | .isActive')"
warehouse_active="$(curl --silent --show-error --fail-with-body "http://127.0.0.1:5080/api/companies/$company_id/branches/$branch_id/warehouses" | jq -r --arg id "$warehouse_id" '.[] | select(.id == $id) | .isActive')"
test "$branch_active" = "false"
test "$warehouse_active" = "false"

echo "Company, branch, warehouse CRUD, tenant boundary, and cascading deactivation API smoke tests passed."

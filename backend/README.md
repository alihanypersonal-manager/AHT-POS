# AHT POS Backend

The API is an ASP.NET Core minimal API targeting .NET 10.

## Run locally

1. Install the .NET 10 SDK.
2. Set the SQL Server connection string using a user secret or environment variable; do not commit credentials.

PowerShell example:

```powershell
cd backend/AhtPos.Api
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:AhtPos" "Server=localhost;Database=AhtPos;Trusted_Connection=True;TrustServerCertificate=True"
dotnet run
```

For environment-based configuration, use:

```powershell
$env:ConnectionStrings__AhtPos = "Server=localhost;Database=AhtPos;Trusted_Connection=True;TrustServerCertificate=True"
dotnet run
```

## Endpoints

- `GET /` — service metadata.
- `GET /health/live` — process liveness; does not require SQL Server.
- `GET /health/ready` — checks SQL Server connectivity and returns 503 when unavailable.
- `GET /openapi/v1.json` — OpenAPI document in Development.

## Current limitations

This API currently uses parameterized Microsoft.Data.SqlClient commands against the committed SQL Server schema. Development-only CRUD endpoints are available for companies, branches, and warehouses under /api/companies, plus categories, units, products, barcodes, and product-specific unit conversions under /api/companies/{companyId}/catalog. These routes are mapped only when ASP.NET Core runs in the Development environment; they have no authentication yet and must never be exposed publicly or used with real customer data. Authentication and authorization are deliberately deferred to phase 10. The API does not run database migrations automatically; apply reviewed SQL migration files explicitly and in numeric order (001, 002, 003, 004, ...). Migration 002 adds unit lifecycle, product descriptions, product-unit conversions, and primary-barcode integrity. Migration 003 adds stock receipt/issue documents, warehouse transfers, and physical stock counts. Migration 004 adds supplier purchasing, supplier payments, and purchase returns. Migration 005 adds POS sales snapshots, customer receipts/refunds, and sales returns. Development endpoints now include supplier and payment-method masters, tax profiles, purchase invoice draft/line/post flows, supplier payment posting and statements, and purchase return draft/line/post flows. Purchase invoice posting updates stock at weighted-average cost; purchase return posting reduces stock at current weighted-average cost. Development APIs are available for stock documents, transfers, count submission/approval, balances, and movement history.

## Continuous integration

GitHub Actions validates the frontend TypeScript production build and restores/builds the API on pushes that touch application source, and on pull requests to main.

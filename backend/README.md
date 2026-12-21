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

This is the initial API host only. Authentication, tenant resolution, EF Core mappings, business endpoints, and automated tests have not yet been implemented. Do not expose this API publicly until authentication and authorization are in place.

## Continuous integration

GitHub Actions validates the frontend TypeScript production build and restores/builds the API on pushes that touch application source, and on pull requests to main.

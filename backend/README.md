# AHT POS Django API

The migration branch moves the backend toward the same stack used by AHT ERP:

- Python 3.12
- Django 5.x and Django REST Framework
- PostgreSQL 16
- Gunicorn
- Docker Compose and Nginx

## Local development

From the repository root, copy `.env.example` to `.env`, replace both placeholder secrets, then run:

```bash
docker compose -f deployment/docker-compose.yml up --build
```

The API health endpoints are `/api/health/live/` and `/api/health/ready/`.

Business endpoints are being ported module-by-module. Existing ASP.NET Core files and SQL Server migrations are retained temporarily as migration references; they are not the active backend in this branch. Do not use this branch with production data until all business modules and migration/restore tests have passed.

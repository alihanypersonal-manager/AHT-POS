# AHT POS — Fresh PostgreSQL database setup

PostgreSQL 16 is the only database engine used by the current Django application on this branch. The database is created empty; schema migrations create tables, constraints and indexes only. They do not create a default company, products, customers, suppliers or opening balances.

## Create a new empty database

1. Install Docker Desktop and start its Linux engine.
2. In the repository root, copy `.env.example` to `.env`.
3. Replace `POSTGRES_PASSWORD` and `DJANGO_SECRET_KEY` with long random values. Do not commit `.env`.
4. From the repository root, run:

```powershell
docker compose --env-file .env -f deployment/docker-compose.yml up -d db
docker compose --env-file .env -f deployment/docker-compose.yml run --rm backend python manage.py migrate --noinput
```

5. Verify that the business schema is empty:

```powershell
docker compose --env-file .env -f deployment/docker-compose.yml exec -T db sh -lc 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -v ON_ERROR_STOP=1 -f /dev/stdin' < database/postgresql/verify_empty_database.sql
```

CI runs this empty-database assertion immediately after migrations and before it inserts synthetic test fixtures.

## Existing database and destructive reset warning

Do not run `docker compose down -v`, delete the `aht_pos_postgres_data` volume, or drop any SQL Server/PostgreSQL database until its exact host, database name, owner and backup/retention decision have been confirmed. Those operations permanently remove stored data. A fresh PostgreSQL database can be created alongside an existing database without deleting the old one.

## Legacy SQL Server files

The old T-SQL files under `database/migrations/` are not executed by the current Django/PostgreSQL application. They are retained as historical reference in Git until the owner confirms that they should be removed from the working tree. The live runtime configuration in `backend/config/settings.py` points only to PostgreSQL.
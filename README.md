# AHT POS

AHT POS is a hybrid point-of-sale and business-management platform for retail businesses and restaurants.

## Product direction
- One shared core for shops, supermarkets, restaurants, and cafes.
- Offline-first checkout with queued synchronization when connectivity returns.
- Modular capabilities for different business types.
- A path to integrate with AHT ERP through versioned APIs.
- Separate product repository and database from AHT ERP.

## Technology stack
| Layer | Technology |
|---|---|
| Web client | React + TypeScript + Vite + PWA |
| API | Python + Django REST Framework |
| Database | PostgreSQL 16 |
| Application server | Gunicorn |
| Reverse proxy | Nginx |
| Deployment | Docker Compose |
| CI | GitHub Actions |

This stack matches the AHT ERP baseline. The products remain separate applications with independent databases and APIs.

## Migration status
The branch `migration/django-postgresql` contains the Django/PostgreSQL runtime foundation, Docker Compose deployment, Nginx routing, and PostgreSQL-backed CI checks. The PostgreSQL physical schema now covers organization configuration, catalog, inventory, purchasing, sales, cash, accounting, restaurant, audit, and offline synchronization. It is applied through Django migrations 0001–0003, with four PostgreSQL-native schema scripts and a dedicated integrity suite. Typed unmanaged Django ORM mappings are registered for all business tables and verified in CI run #205 (10 backend tests passed). Application-level domain services and API ports remain a separate next gate. The previous ASP.NET Core and SQL Server implementation remains in the repository as a migration reference and is not yet functionally replaced.

Do not deploy this branch with production or customer data until all business modules, data conversion, regression tests, and backup/restore acceptance are complete.

## Documentation
- [Requirements](docs/SRS.md)
- [Architecture](docs/ARCHITECTURE.md)
- [Database design](docs/DATABASE.md)
- [Migration plan](docs/MIGRATION-PLAN.md)
- [Roadmap](docs/ROADMAP.md)

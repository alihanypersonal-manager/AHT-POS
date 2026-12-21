# AHT POS

AHT POS is a hybrid point-of-sale and business-management platform for retail businesses and restaurants.

## Product direction

- One shared core for shops, supermarkets, restaurants, and cafes.
- Offline-first checkout with queued synchronization when connectivity returns.
- Modular capabilities that can be enabled by business type and subscription.
- A path from POS to a broader ERP platform.
- Separate repository and codebase from AHT ERP, with future integration considered through documented APIs.

## Initial technology direction

| Layer | Direction |
|---|---|
| Web client | React / Next.js, TypeScript, PWA, Arabic RTL |
| API | ASP.NET Core Web API, C# |
| Primary database | Microsoft SQL Server |
| Offline client data | IndexedDB, Service Worker, durable outbox |
| Deployment | Company server first; deployment model to be finalized during architecture validation |

These are the approved starting directions, not a claim that implementation is complete.

## Documentation

- [Requirements (SRS)](docs/SRS.md)
- [Architecture](docs/ARCHITECTURE.md)
- [Database design](docs/DATABASE.md)
- [Roadmap and delivery checklist](docs/ROADMAP.md)

## Current status

The repository has been initialized with project documentation. Application code, automated tests, CI/CD, and server deployment have not yet been implemented.

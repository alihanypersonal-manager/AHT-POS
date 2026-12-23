# AHT POS — Database and Application Security Baseline

**Scope:** PostgreSQL 16 + Django deployment on the `migration/django-postgresql` branch. This document records implemented safeguards and the remaining production security gate. It is not a claim that the system is already production-secure.

## Implemented in this branch

- PostgreSQL is not published on a host port. The database is reachable only on the private Docker bridge network.
- Django no longer has an insecure production SECRET_KEY fallback. With `DEBUG=false`, startup fails unless a unique `DJANGO_SECRET_KEY` is supplied.
- Django REST Framework defaults to authenticated access and uses SessionAuthentication only; HTTP Basic authentication is disabled to avoid sending reusable passwords on every API request. SessionAuthentication enforces CSRF for unsafe requests.
- Authenticated session lifecycle endpoints expose the current user, current-session logout, password change, and administrator-only revocation of all active sessions belonging to a selected user. Password changes rotate the current session auth hash so other sessions using the previous password are invalidated. Administrative revocation validates the target primary-key format, rejects non-admin callers, and deletes all matching unexpired sessions. CI run #327 passed the earlier session lifecycle tests; expanded administrative-revocation tests (admin-only access, multi-session deletion, invalid identifier, and unknown user) passed in CI run #344 on commit `447385eb7405ad781da57f06940ba3fb5b3eabfc`.
- Anonymous and authenticated API throttles are enabled as an initial per-process abuse-control layer.
- Company and branch membership models now enforce owner/admin/manager/cashier/viewer scopes in the development-only organization APIs. Company creation grants the creator owner membership; non-members cannot enumerate or access a company's branches.
- Company and branch membership relationships have composite tenant foreign keys; branch managers can manage assigned-branch warehouses, while cashier/viewer memberships are read-only.
- Password minimum length is set to 12 characters, with Django similarity/common/numeric validators.
- Session cookies are HttpOnly and SameSite=Lax; CSRF cookies are HttpOnly and SameSite=Lax. Secure-cookie, HTTPS redirect, proxy HTTPS trust and HSTS are configurable for a TLS-terminated deployment.
- The Docker configuration separates the PostgreSQL bootstrap administrator from the Django application login. The app role is explicitly created as NOSUPERUSER, NOCREATEDB, NOCREATEROLE, NOREPLICATION and NOBYPASSRLS.
- The app database role is granted only CONNECT on the database and USAGE/CREATE on the application schema. It is not granted superuser or database/role administration.
- Required PostgreSQL extensions (`pgcrypto`, `btree_gist`) are installed by the bootstrap administrator before Django migrations; the app login is not a superuser and cannot install privileged extensions.
- The PostgreSQL service has no published host port. The frontend binds to `127.0.0.1` on the host by default, so a same-host TLS reverse proxy can reach it without exposing the app port to the LAN.

## Cross-backend identity boundary

The target runtime on this migration branch is Django 5 + PostgreSQL, as defined in `docs/MIGRATION-PLAN.md` and `deployment/docker-compose.yml`. The repository still contains `backend/AhtPos.Api`, an ASP.NET Core project that uses SQL Server. It is legacy reference code: it is not included in the Docker Compose runtime, and its business endpoints are mapped only in Development. Do not deploy or expose this legacy API as part of the PostgreSQL migration, and do not build a cross-backend identity integration for it.

CI includes an ASP.NET Core Release build as a compile-only guard for the retained legacy source. A successful build is not evidence that this API is part of the target runtime or that its endpoints are authenticated. The production identity/security gates apply to the Django/PostgreSQL runtime.

Django now exposes a CSRF-token bootstrap endpoint and a CSRF-protected session login endpoint. This is an initial login foundation only; it does not implement account recovery, login lockout, MFA, or production-ready account lifecycle controls.

## Fresh installation

1. Copy `.env.example` to the deployment root's `.env`; never commit `.env`.
2. Generate three different secrets: administrator database password, application database password, and Django SECRET_KEY. Use a cryptographically secure password/secret generator; do not reuse credentials.
3. Set `DJANGO_DEBUG=false`, exact `DJANGO_ALLOWED_HOSTS`, and the TLS-related variables according to the actual reverse-proxy topology.
4. Start PostgreSQL first. On a brand-new data volume, the official PostgreSQL entrypoint runs `deployment/postgres-init/01-create-app-role.sql` and creates the restricted app role.
5. Start the backend and frontend. Django connects using `POSTGRES_APP_USER` and `POSTGRES_APP_PASSWORD`, never the bootstrap administrator.

## Existing PostgreSQL volume — mandatory migration before backend restart

The init script in `docker-entrypoint-initdb.d` runs only when PostgreSQL initializes an empty data directory. It does **not** run automatically for an existing volume.

1. Take a verified database backup and keep it outside the Docker volume.
2. Start only the existing database service.
3. Execute the mounted role-creation script using the current bootstrap administrator. This creates the restricted login, tightens default database/schema access, and ensures required extensions are installed:
   `docker compose -f deployment/docker-compose.yml exec -T db sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -v ON_ERROR_STOP=1 -f /docker-entrypoint-initdb.d/01-create-app-role.sql'`
4. Existing tables and sequences may still be owned by the old bootstrap role. Before switching Django to the restricted login, review ownership with the queries below. If Django must run future schema migrations, transfer ownership of application objects to the app role during a maintenance window after a verified backup. Do not blindly transfer extension/system objects.
5. Verify the role attributes and ownership. Then restart/rebuild the backend and verify health, migrations and application tests.

Role verification (run as PostgreSQL administrator):

```sql
SELECT rolname, rolsuper, rolcreatedb, rolcreaterole, rolreplication, rolbypassrls
FROM pg_roles
WHERE rolname IN ('aht_pos_admin', 'aht_pos_app');

SELECT schemaname, tablename, tableowner
FROM pg_tables
WHERE schemaname = 'public'
ORDER BY tablename;
```

The app role must show all five privilege flags as false. The app role must own the application tables if it is expected to apply future Django schema migrations. Never give the app role superuser privileges to work around ownership errors.


### Existing-volume ownership migration (maintenance window only)

After the restricted role exists and a verified backup has been taken, inspect application-object ownership. If the current bootstrap administrator owns existing application tables, Django may read them only after explicit grants, but it cannot safely apply future schema migrations unless it owns the objects. For this project, transfer only objects in the application `public` schema; do not transfer PostgreSQL system objects or extension-owned objects.

Run as the bootstrap administrator after reviewing the object list:

```sql
-- Review first. Confirm these are AHT POS application objects.
SELECT c.relkind, n.nspname, c.relname, pg_get_userbyid(c.relowner) AS owner
FROM pg_class c
JOIN pg_namespace n ON n.oid = c.relnamespace
WHERE n.nspname = 'public'
  AND c.relkind IN ('r','p','S','v','m')
ORDER BY c.relkind, c.relname;

-- Transfer application tables, partitioned tables, sequences and views only.
DO $do$
DECLARE item record;
BEGIN
  FOR item IN
    SELECT c.relkind, n.nspname, c.relname
    FROM pg_class c
    JOIN pg_namespace n ON n.oid = c.relnamespace
    WHERE n.nspname = 'public'
      AND c.relkind IN ('r','p','S','v','m')
      AND NOT EXISTS (
        SELECT 1 FROM pg_depend d
        WHERE d.classid = 'pg_class'::regclass
          AND d.objid = c.oid
          AND d.deptype = 'e'
      )
  LOOP
    IF item.relkind IN ('r','p') THEN
      EXECUTE format('ALTER TABLE %I.%I OWNER TO aht_pos_app', item.nspname, item.relname);
    ELSIF item.relkind = 'S' THEN
      EXECUTE format('ALTER SEQUENCE %I.%I OWNER TO aht_pos_app', item.nspname, item.relname);
    ELSIF item.relkind = 'v' THEN
      EXECUTE format('ALTER VIEW %I.%I OWNER TO aht_pos_app', item.nspname, item.relname);
    ELSIF item.relkind = 'm' THEN
      EXECUTE format('ALTER MATERIALIZED VIEW %I.%I OWNER TO aht_pos_app', item.nspname, item.relname);
    END IF;
  END LOOP;
END $do$;
```

This example assumes the app role is named `aht_pos_app`. If a different role name is configured, adjust the fixed identifier after review. User-defined functions used by triggers may also need ownership transfer before future `CREATE OR REPLACE FUNCTION` migrations; inspect them separately and exclude extension-owned functions. Run the complete test suite and a migration dry-run before reopening application traffic. If the current database contains important data, use a DBA-reviewed migration plan rather than running ownership changes blindly.

## TLS / internet exposure

The bundled Nginx container listens on HTTP port 80 and the host publishes `127.0.0.1:AHT_HTTP_PORT` (default 127.0.0.1:8080). It is loopback-only by default. Place a TLS reverse proxy on the same host and proxy to this loopback address; do not change the bind address to a public interface without an intentional firewall and TLS design.

For production, terminate TLS at a trusted reverse proxy/load balancer and:
- route only HTTPS traffic to the application;
- set `DJANGO_COOKIE_SECURE=true`, `DJANGO_TRUST_PROXY_SSL=true`, and `DJANGO_SECURE_SSL_REDIRECT=true` only when the proxy reliably sets and sanitizes `X-Forwarded-Proto`;
- set `DJANGO_CSRF_TRUSTED_ORIGINS` to exact HTTPS origins;
- set `DJANGO_ALLOWED_HOSTS` to exact hostnames, not wildcards;
- after HTTPS is verified, set `DJANGO_HSTS_SECONDS=31536000` only when every subdomain is HTTPS-ready and the domain owner intends HSTS preload behavior.
Do not enable HSTS or trust forwarded headers based on an unverified proxy setup.

## Important remaining security gates — do not deploy real customer data yet

1. **Identity lifecycle:** Session-only API authentication, current-user lookup, current-session logout, and password change are implemented. MFA, account invitation/provisioning, password recovery, administrative session revocation, lockout policy, and staff onboarding/offboarding workflows remain incomplete.
2. **Authorization:** company memberships and branch grants with owner/admin/manager/cashier/viewer roles are implemented and tested for the development-only organization APIs. The same authorization checks and transaction-local tenant context must be integrated into every future POS business API; do not infer authorization from authentication alone.
3. **Tenant isolation:** composite foreign keys and forced company-level RLS protect POS business tables. The `aht.current_company_id` context must be set only by trusted backend code after membership authorization; it is not an authentication credential.
4. **API exposure:** organization APIs remain explicitly development-only (`DEBUG=true`) even though membership/branch authorization is implemented. Do not remove this gate until the full POS services, tenant-context integration, and release checks are complete.
5. **Secrets management:** use deployment secret storage; do not place real credentials in Git, images, logs, or screenshots. Rotate any credential ever committed or shared.
6. **Backups:** configure encrypted, off-host, automated backups, retention, restore drills, and restricted backup access. CI's synthetic backup/restore test is not a production backup plan.
7. **Operations:** add centralized audit logging, alerting, dependency/container scanning, patch cadence, firewall restrictions, and incident/credential-rotation procedures.
8. **Abuse protection:** the configured DRF throttles are process-local defaults, not a distributed WAF or DDoS control. Add shared cache-backed limits and edge protection before scaling.
9. **Database transport:** the current Docker bridge is private to the host. If PostgreSQL moves to a separate server, require TLS certificate verification and firewall allowlisting.

## Security acceptance checklist

- [ ] Unique production secrets stored outside Git.
- [ ] Bootstrap admin credential is not used by Django.
- [ ] App DB role is non-superuser and owns only required application objects.
- [ ] PostgreSQL has no public port and firewall rules are verified.
- [ ] HTTPS, secure cookies, CSRF trusted origins and HSTS are verified at the actual proxy.
- [ ] MFA and account recovery are implemented and tested.
- [ ] Login lockout policy is implemented and tested.
- [x] Administrative session revocation is covered by authorization, multi-session, invalid-ID, and unknown-user tests (CI run #344).
- [x] Session-only authentication, logout, and password-change tests pass in CI (run #327).
- [x] Role/company/branch authorization tests pass for the development-only organization APIs (CI run #311).
- [x] RLS tenant-isolation tests pass using the restricted application role (CI run #311).
- [ ] Backup is encrypted, off-host and successfully restored in a drill.
- [ ] Security scan and release acceptance pass.


## Database integrity hardening (migration 0005 / SQL 006)

The migration adds company/branch/warehouse foreign keys for payment and warehouse-bound documents, company-scoped sales device references, a deferred composite FK and deferred invariant for the product base-unit mapping, and BEFORE triggers that prevent inserts/updates/deletes/moves of lines belonging to posted documents (and submitted/approved stock counts). It also reconciles base quantities to quantity × conversion snapshot at four decimal places, validates non-negative monetary/tax snapshots, and validates recipe ingredient units against active product-specific units.

These constraints are defense-in-depth, not a replacement for application authorization or RLS. They do not make the current migration branch production-ready. Existing populated databases must be backed up and audited for violations before applying migration 0005; the migration intentionally fails rather than silently accepting inconsistent historical rows. The migration is automatically applied only to a fresh database by Django migrations.


## Company-level Row Level Security (migration 0006 / SQL 007)

All `pos_*` business tables now have RLS enabled and forced, including for the table owner/application role. The policy `aht_company_isolation_v1` applies both row visibility and write checks against the transaction-local setting `aht.current_company_id`. If the setting is absent or empty, the policy denies access by returning no visible rows and rejecting writes.

The Django helper `core.tenant_context.company_scope(company_id)` sets the setting with `set_config(..., true)` inside `transaction.atomic()` and restores the prior value on exit. It is a low-level scope helper only. It must be called with a company ID obtained from a successful authenticated membership/authorization check; never trust a company ID directly from a request body, URL, header, or client-controlled setting.

**Remaining security gate:** Django session-only authentication, current-session logout, password change, an administrator-only session-revocation endpoint, and organization-level company/branch authorization are implemented in code. The expanded administrative-revocation tests passed in CI run #344. MFA, password recovery/verification, login lockout, and full user lifecycle controls remain open. The new company-scope helper must be integrated into every POS business service/API before those APIs are enabled. For pre-existing companies, explicitly bootstrap an owner after migration with `python manage.py bootstrap_company_owner --company-code CODE --username SUPERUSER`; the migration does not guess company ownership. RLS is defense-in-depth, not a substitute for application authorization. The app database role can set a custom GUC, so application code must never expose arbitrary SQL or a client-controlled way to choose this value.


## Repository protection

At the time of this review, GitHub branch protection/rulesets were not enabled for the migration branch. The CI workflow now runs for `fix/**` pushes and pull requests targeting `migration/**`, but a passing workflow is not a merge gate until a repository administrator enables branch protection and marks both CI jobs as required. This setting must be applied in GitHub repository settings; it is not changed by a code migration.

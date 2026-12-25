from django.test import TestCase, override_settings
from django.contrib.auth import get_user_model

class HealthEndpointTests(TestCase):
    def test_liveness(self):
        response = self.client.get("/api/health/live/")
        self.assertEqual(response.status_code, 200)
        self.assertEqual(response.json()["status"], "healthy")

    def test_readiness_checks_postgresql(self):
        response = self.client.get("/api/health/ready/")
        self.assertEqual(response.status_code, 200)
        self.assertEqual(response.json()["database"], "available")

    def test_api_root_reports_migration_state(self):
        response = self.client.get("/api/v1/")
        self.assertEqual(response.status_code, 200)
        self.assertEqual(response.json()["status"], "migration-in-progress")

class TenantDatabaseContextTests(TestCase):
    def test_company_scope_is_transaction_local_and_restores_previous_value(self):
        from uuid import uuid4
        from django.db import connection
        from .tenant_context import company_scope

        with connection.cursor() as cursor:
            cursor.execute("SELECT current_setting('aht.current_company_id', true)")
            previous = cursor.fetchone()[0] or ""

        company_id = uuid4()
        with company_scope(company_id):
            with connection.cursor() as cursor:
                cursor.execute("SELECT current_setting('aht.current_company_id', true)")
                self.assertEqual(cursor.fetchone()[0], str(company_id))

        with connection.cursor() as cursor:
            cursor.execute("SELECT current_setting('aht.current_company_id', true)")
            restored = cursor.fetchone()[0] or ""
        self.assertEqual(restored, previous)

    def test_company_scope_requires_a_company_id(self):
        from .tenant_context import company_scope

        with self.assertRaises(ValueError):
            with company_scope(None):
                pass


@override_settings(DEBUG=True)
class OrganizationApiTests(TestCase):
    def setUp(self):
        user = get_user_model().objects.create_user(username="security-test", password="Strong-Test-Password-2026!")
        self.client.force_login(user)

    def test_organization_api_rejects_anonymous_requests(self):
        self.client.logout()
        response = self.client.get("/api/companies")
        self.assertEqual(response.status_code, 403)

    def test_company_branch_warehouse_flow_and_tenant_scope(self):
        response = self.client.post("/api/companies", {
            "code": "AHT", "name": "AHT Test", "currencyCode": "EGP",
            "timeZoneId": "Africa/Cairo"
        }, content_type="application/json")
        self.assertEqual(response.status_code, 201)
        company_id = response.json()["id"]

        branch = self.client.post(f"/api/companies/{company_id}/branches", {
            "code": "MAIN", "name": "Main Branch"
        }, content_type="application/json")
        self.assertEqual(branch.status_code, 201)
        branch_id = branch.json()["id"]

        warehouse = self.client.post(
            f"/api/companies/{company_id}/branches/{branch_id}/warehouses",
            {"code": "STORE", "name": "Main Store"},
            content_type="application/json"
        )
        self.assertEqual(warehouse.status_code, 201)

        other_company = self.client.post("/api/companies", {
            "code": "OTHER", "name": "Other Company", "currencyCode": "EGP",
            "timeZoneId": "Africa/Cairo"
        }, content_type="application/json")
        self.assertEqual(other_company.status_code, 201)
        other_id = other_company.json()["id"]

        wrong_scope = self.client.get(
            f"/api/companies/{other_id}/branches/{branch_id}/warehouses"
        )
        self.assertEqual(wrong_scope.status_code, 404)

    def test_company_and_branch_memberships_enforce_access_scope(self):
        company = self.client.post("/api/companies", {
            "code": "MEMBERS", "name": "Membership Company", "currencyCode": "EGP",
            "timeZoneId": "Africa/Cairo"
        }, content_type="application/json")
        self.assertEqual(company.status_code, 201)
        company_id = company.json()["id"]

        branch_a = self.client.post(f"/api/companies/{company_id}/branches", {
            "code": "A", "name": "Branch A"
        }, content_type="application/json")
        branch_b = self.client.post(f"/api/companies/{company_id}/branches", {
            "code": "B", "name": "Branch B"
        }, content_type="application/json")
        self.assertEqual(branch_a.status_code, 201)
        self.assertEqual(branch_b.status_code, 201)
        branch_a_id = branch_a.json()["id"]
        branch_b_id = branch_b.json()["id"]

        User = get_user_model()
        manager = User.objects.create_user(username="branch-manager", password="Strong-Manager-Password-2026!")
        viewer = User.objects.create_user(username="branch-viewer", password="Strong-Viewer-Password-2026!")

        manager_membership = self.client.post(
            f"/api/companies/{company_id}/memberships",
            {"username": "branch-manager", "role": "manager"},
            content_type="application/json",
        )
        viewer_membership = self.client.post(
            f"/api/companies/{company_id}/memberships",
            {"username": "branch-viewer", "role": "viewer"},
            content_type="application/json",
        )
        self.assertEqual(manager_membership.status_code, 201)
        self.assertEqual(viewer_membership.status_code, 201)

        self.client.force_login(manager)
        visible_branches = self.client.get(f"/api/companies/{company_id}/branches")
        self.assertEqual(visible_branches.status_code, 200)
        self.assertEqual(visible_branches.json(), [])
        self.assertEqual(
            self.client.post(f"/api/companies/{company_id}/branches", {
                "code": "NOPE", "name": "Unauthorized Branch"
            }, content_type="application/json").status_code,
            403,
        )
        self.assertEqual(
            self.client.get(f"/api/companies/{company_id}/branches/{branch_a_id}/warehouses").status_code,
            404,
        )

        self.client.force_login(get_user_model().objects.get(username="security-test"))
        grant = self.client.post(
            f"/api/companies/{company_id}/memberships/{manager_membership.json()['id']}/branches",
            {"branchId": branch_a_id, "role": "manager"},
            content_type="application/json",
        )
        self.assertEqual(grant.status_code, 201)
        viewer_grant = self.client.post(
            f"/api/companies/{company_id}/memberships/{viewer_membership.json()['id']}/branches",
            {"branchId": branch_a_id, "role": "viewer"},
            content_type="application/json",
        )
        self.assertEqual(viewer_grant.status_code, 201)

        self.client.force_login(manager)
        visible_branches = self.client.get(f"/api/companies/{company_id}/branches")
        self.assertEqual([row["id"] for row in visible_branches.json()], [branch_a_id])
        self.assertEqual(self.client.get(
            f"/api/companies/{company_id}/branches/{branch_b_id}/warehouses"
        ).status_code, 404)
        created_warehouse = self.client.post(
            f"/api/companies/{company_id}/branches/{branch_a_id}/warehouses",
            {"code": "MGR", "name": "Manager Warehouse"},
            content_type="application/json",
        )
        self.assertEqual(created_warehouse.status_code, 201)

        self.client.force_login(viewer)
        self.assertEqual(self.client.get(
            f"/api/companies/{company_id}/branches/{branch_a_id}/warehouses"
        ).status_code, 200)
        self.assertEqual(self.client.post(
            f"/api/companies/{company_id}/branches/{branch_a_id}/warehouses",
            {"code": "DENIED", "name": "Viewer Cannot Create"},
            content_type="application/json",
        ).status_code, 403)
        visible_companies = self.client.get("/api/companies").json()
        self.assertEqual([row["id"] for row in visible_companies], [company_id])

        outsider = User.objects.create_user(username="company-outsider", password="Strong-Outsider-Password-2026!")
        self.client.force_login(outsider)
        self.assertEqual(self.client.get("/api/companies").json(), [])
        self.assertEqual(
            self.client.get(f"/api/companies/{company_id}/branches").status_code,
            404,
        )

    def test_branch_membership_composite_foreign_keys_reject_cross_company_links(self):
        from django.db import IntegrityError, transaction
        from core.models import Branch, BranchMembership, Company, CompanyMembership

        first = self.client.post("/api/companies", {
            "code": "TENANT-A", "name": "Tenant A", "currencyCode": "EGP",
            "timeZoneId": "Africa/Cairo"
        }, content_type="application/json")
        second = self.client.post("/api/companies", {
            "code": "TENANT-B", "name": "Tenant B", "currencyCode": "EGP",
            "timeZoneId": "Africa/Cairo"
        }, content_type="application/json")
        first_company = Company.objects.get(pk=first.json()["id"])
        second_company = Company.objects.get(pk=second.json()["id"])
        first_branch_response = self.client.post(
            f"/api/companies/{first_company.id}/branches",
            {"code": "A", "name": "A"},
            content_type="application/json",
        )
        second_branch_response = self.client.post(
            f"/api/companies/{second_company.id}/branches",
            {"code": "B", "name": "B"},
            content_type="application/json",
        )
        second_branch = Branch.objects.get(pk=second_branch_response.json()["id"])

        target_user = get_user_model().objects.create_user(
            username="tenant-fk-user", password="Strong-Tenant-Password-2026!"
        )
        created = self.client.post(
            f"/api/companies/{first_company.id}/memberships",
            {"username": "tenant-fk-user", "role": "manager"},
            content_type="application/json",
        )
        membership = CompanyMembership.objects.get(pk=created.json()["id"])
        with self.assertRaises(IntegrityError):
            with transaction.atomic():
                BranchMembership.objects.create(
                    company=first_company,
                    membership=membership,
                    branch=second_branch,
                    role=BranchMembership.Role.MANAGER,
                )

    def test_duplicate_company_code_returns_conflict(self):
        payload = {
            "code": "DUP", "name": "Duplicate", "currencyCode": "EGP",
            "timeZoneId": "Africa/Cairo"
        }
        self.assertEqual(self.client.post("/api/companies", payload, content_type="application/json").status_code, 201)
        self.assertEqual(self.client.post("/api/companies", payload, content_type="application/json").status_code, 409)


    def test_company_deactivation_cascades_as_soft_deactivation(self):
        company = self.client.post("/api/companies", {
            "code": "CASCADE", "name": "Cascade Company", "currencyCode": "EGP",
            "timeZoneId": "Africa/Cairo"
        }, content_type="application/json")
        company_id = company.json()["id"]
        branch = self.client.post(f"/api/companies/{company_id}/branches", {
            "code": "BR1", "name": "Branch 1"
        }, content_type="application/json")
        branch_id = branch.json()["id"]
        warehouse = self.client.post(
            f"/api/companies/{company_id}/branches/{branch_id}/warehouses",
            {"code": "WH1", "name": "Warehouse 1"},
            content_type="application/json"
        )
        self.assertEqual(warehouse.status_code, 201)

        deleted = self.client.delete(f"/api/companies/{company_id}")
        self.assertEqual(deleted.status_code, 204)

        from core.models import Branch, Company, Warehouse
        self.assertFalse(Company.objects.get(pk=company_id).is_active)
        self.assertFalse(Branch.objects.get(pk=branch_id).is_active)
        self.assertFalse(Warehouse.objects.get(pk=warehouse.json().get("id", "00000000-0000-0000-0000-000000000000")).is_active if warehouse.json().get("id") else Warehouse.objects.get(branch_id=branch_id).is_active)

    def test_business_api_is_hidden_when_debug_is_off(self):
        with override_settings(DEBUG=False):
            response = self.client.get("/api/companies")
            self.assertEqual(response.status_code, 404)


class DomainModelRegistrationTests(TestCase):
    def test_all_business_tables_have_unmanaged_django_mappings(self):
        from django.apps import apps
        expected = {
            "TaxProfile": "pos_tax_profiles",
            "Product": "pos_products",
            "ProductUnit": "pos_product_units",
            "StockBalance": "pos_stock_balances",
            "PurchaseInvoice": "pos_purchase_invoices",
            "SalesInvoice": "pos_sales_invoices",
            "PaymentAllocation": "pos_payment_allocations",
            "JournalEntry": "pos_journal_entries",
            "RestaurantOrder": "pos_restaurant_orders",
            "KitchenTicket": "pos_kitchen_tickets",
            "SyncOperation": "pos_sync_operations",
            "AuditLog": "pos_audit_logs",
        }
        registered = {model.__name__: model for model in apps.get_app_config("core").get_models()}
        for model_name, table_name in expected.items():
            self.assertIn(model_name, registered)
            self.assertEqual(registered[model_name]._meta.db_table, table_name)
            self.assertFalse(registered[model_name]._meta.managed)

    def test_surrogate_keys_exist_for_orm_mapped_balance_and_junction_tables(self):
        from .domain_models import ProductModifierGroup, StockBalance
        self.assertEqual(StockBalance._meta.pk.name, "id")
        self.assertEqual(ProductModifierGroup._meta.pk.name, "id")

    def test_every_unmanaged_domain_model_maps_to_an_existing_postgresql_table(self):
        from django.apps import apps
        from django.db import connection
        tables = set(connection.introspection.table_names())
        models = [
            model for model in apps.get_app_config("core").get_models()
            if not model._meta.managed
        ]
        self.assertGreaterEqual(len(models), 50)
        for model in models:
            self.assertIn(model._meta.db_table, tables, model.__name__)

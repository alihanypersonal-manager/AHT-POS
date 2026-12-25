import uuid

from django.conf import settings
from django.db import migrations, models
import django.db.models.deletion


class Migration(migrations.Migration):
    dependencies = [
        ("core", "0006_company_rls"),
        migrations.swappable_dependency(settings.AUTH_USER_MODEL),
    ]

    operations = [
        migrations.CreateModel(
            name="CompanyMembership",
            fields=[
                ("id", models.UUIDField(primary_key=True, default=uuid.uuid4, editable=False, serialize=False)),
                ("role", models.CharField(max_length=20, choices=[
                    ("owner", "Owner"), ("admin", "Administrator"), ("manager", "Manager"),
                    ("cashier", "Cashier"), ("viewer", "Viewer"),
                ], default="viewer")),
                ("is_active", models.BooleanField(default=True)),
                ("created_at", models.DateTimeField(auto_now_add=True)),
                ("company", models.ForeignKey(on_delete=django.db.models.deletion.PROTECT, related_name="memberships", to="core.company")),
                ("user", models.ForeignKey(on_delete=django.db.models.deletion.PROTECT, related_name="aht_company_memberships", to=settings.AUTH_USER_MODEL)),
            ],
            options={
                "constraints": [
                    models.UniqueConstraint(fields=("company", "user"), name="uq_core_company_membership_user"),
                    models.UniqueConstraint(fields=("company", "id"), name="uq_core_company_membership_tenant_id"),
                ],
            },
        ),
        migrations.CreateModel(
            name="BranchMembership",
            fields=[
                ("id", models.UUIDField(primary_key=True, default=uuid.uuid4, editable=False, serialize=False)),
                ("role", models.CharField(max_length=20, choices=[
                    ("manager", "Manager"), ("cashier", "Cashier"), ("viewer", "Viewer"),
                ], default="viewer")),
                ("is_active", models.BooleanField(default=True)),
                ("created_at", models.DateTimeField(auto_now_add=True)),
                ("branch", models.ForeignKey(on_delete=django.db.models.deletion.PROTECT, related_name="member_access", to="core.branch")),
                ("company", models.ForeignKey(on_delete=django.db.models.deletion.PROTECT, related_name="branch_memberships", to="core.company")),
                ("membership", models.ForeignKey(on_delete=django.db.models.deletion.PROTECT, related_name="branch_access", to="core.companymembership")),
            ],
            options={
                "constraints": [
                    models.UniqueConstraint(fields=("company", "membership", "branch"), name="uq_core_branch_membership_scope"),
                    models.UniqueConstraint(fields=("company", "id"), name="uq_core_branch_membership_tenant_id"),
                ],
            },
        ),
        migrations.RunSQL(
            sql=[
                "ALTER TABLE core_branchmembership ADD CONSTRAINT fk_core_branchmembership_company_member FOREIGN KEY (company_id, membership_id) REFERENCES core_companymembership (company_id, id) ON DELETE RESTRICT",
                "ALTER TABLE core_branchmembership ADD CONSTRAINT fk_core_branchmembership_company_branch FOREIGN KEY (company_id, branch_id) REFERENCES core_branch (company_id, id) ON DELETE RESTRICT",
            ],
            reverse_sql=[
                "ALTER TABLE core_branchmembership DROP CONSTRAINT IF EXISTS fk_core_branchmembership_company_branch",
                "ALTER TABLE core_branchmembership DROP CONSTRAINT IF EXISTS fk_core_branchmembership_company_member",
            ],
        ),
    ]

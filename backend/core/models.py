import uuid
from django.db import models
from django.core.validators import MinValueValidator, MaxValueValidator

class Company(models.Model):
    id = models.UUIDField(primary_key=True, default=uuid.uuid4, editable=False)
    code = models.CharField(max_length=30, unique=True)
    name = models.CharField(max_length=200)
    currency_code = models.CharField(max_length=3, default="EGP")
    time_zone_id = models.CharField(max_length=100, default="Africa/Cairo")
    is_active = models.BooleanField(default=True)
    created_at_utc = models.DateTimeField(auto_now_add=True)

    class Meta:
        ordering = ["name"]

class Branch(models.Model):
    id = models.UUIDField(primary_key=True, default=uuid.uuid4, editable=False)
    company = models.ForeignKey(Company, on_delete=models.PROTECT, related_name="branches")
    code = models.CharField(max_length=30)
    name = models.CharField(max_length=200)
    is_active = models.BooleanField(default=True)
    created_at_utc = models.DateTimeField(auto_now_add=True)

    class Meta:
        ordering = ["name"]
        constraints = [
            models.UniqueConstraint(fields=["company", "code"], name="uq_pos_branch_company_code"),
            models.UniqueConstraint(fields=["company", "id"], name="uq_pos_branch_company_id"),
        ]

class Warehouse(models.Model):
    id = models.UUIDField(primary_key=True, default=uuid.uuid4, editable=False)
    company = models.ForeignKey(Company, on_delete=models.PROTECT, related_name="warehouses")
    branch = models.ForeignKey(Branch, on_delete=models.PROTECT, related_name="warehouses")
    code = models.CharField(max_length=30)
    name = models.CharField(max_length=150)
    is_active = models.BooleanField(default=True)

    class Meta:
        ordering = ["name"]
        constraints = [
            models.UniqueConstraint(fields=["company", "branch", "code"], name="uq_pos_warehouse_scope_code"),
            models.UniqueConstraint(fields=["company", "branch", "id"], name="uq_pos_warehouse_scope_id"),
        ]

    def clean(self):
        from django.core.exceptions import ValidationError
        if self.branch_id and self.company_id and self.branch.company_id != self.company_id:
            raise ValidationError({"branch": "The branch must belong to the selected company."})


# Register typed mappings for the PostgreSQL POS business tables.
from . import domain_models  # noqa: F401

from django.urls import path
from . import organization_api as api

urlpatterns = [
    path("companies", api.companies),
    path("companies/<uuid:company_id>", api.company_detail),
    path("companies/<uuid:company_id>/memberships", api.company_memberships),
    path("companies/<uuid:company_id>/memberships/<uuid:membership_id>/branches", api.branch_memberships),
    path("companies/<uuid:company_id>/branches", api.branches),
    path("companies/<uuid:company_id>/branches/<uuid:branch_id>", api.branch_detail),
    path("companies/<uuid:company_id>/branches/<uuid:branch_id>/warehouses", api.warehouses),
    path("companies/<uuid:company_id>/branches/<uuid:branch_id>/warehouses/<uuid:warehouse_id>", api.warehouse_detail),
]

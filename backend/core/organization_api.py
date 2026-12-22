from django.conf import settings
from django.db import IntegrityError, transaction
from django.shortcuts import get_object_or_404
from rest_framework import status
from rest_framework.decorators import api_view
from rest_framework.response import Response
from .models import Branch, Company, Warehouse
from .serializers import BranchSerializer, CompanySerializer, WarehouseSerializer

def _development_only():
    if not settings.DEBUG:
        return Response({"detail": "Business APIs are disabled outside isolated development."}, status=status.HTTP_404_NOT_FOUND)
    return None

@api_view(["GET", "POST"])
def companies(request):
    blocked = _development_only()
    if blocked: return blocked
    if request.method == "GET":
        return Response(CompanySerializer(Company.objects.all(), many=True).data)
    code = str(request.data.get("code", "")).strip().upper()
    if code and Company.objects.filter(code=code).exists():
        return Response({"error": "يوجد بالفعل كود شركة مطابق."}, status=status.HTTP_409_CONFLICT)
    serializer = CompanySerializer(data=request.data)
    serializer.is_valid(raise_exception=True)
    try:
        company = serializer.save()
    except IntegrityError:
        return Response({"error": "يوجد بالفعل كود شركة مطابق."}, status=status.HTTP_409_CONFLICT)
    return Response({"id": company.id}, status=status.HTTP_201_CREATED)

@api_view(["PUT", "DELETE"])
def company_detail(request, company_id):
    blocked = _development_only()
    if blocked: return blocked
    company = get_object_or_404(Company, pk=company_id)
    if request.method == "DELETE":
        with transaction.atomic():
            company.is_active = False
            company.save(update_fields=["is_active"])
            Branch.objects.filter(company=company).update(is_active=False)
            Warehouse.objects.filter(company=company).update(is_active=False)
        return Response(status=status.HTTP_204_NO_CONTENT)
    serializer = CompanySerializer(company, data=request.data)
    serializer.is_valid(raise_exception=True)
    try:
        serializer.save()
    except IntegrityError:
        return Response({"error": "كود الشركة مستخدم بالفعل."}, status=status.HTTP_409_CONFLICT)
    return Response(status=status.HTTP_204_NO_CONTENT)

@api_view(["GET", "POST"])
def branches(request, company_id):
    blocked = _development_only()
    if blocked: return blocked
    company = get_object_or_404(Company, pk=company_id, is_active=True)
    if request.method == "GET":
        return Response(BranchSerializer(Branch.objects.filter(company=company), many=True).data)
    serializer = BranchSerializer(data=request.data)
    serializer.is_valid(raise_exception=True)
    try:
        branch = serializer.save(company=company)
    except IntegrityError:
        return Response({"error": "كود الفرع مستخدم داخل الشركة."}, status=status.HTTP_409_CONFLICT)
    return Response({"id": branch.id}, status=status.HTTP_201_CREATED)

@api_view(["PUT", "DELETE"])
def branch_detail(request, company_id, branch_id):
    blocked = _development_only()
    if blocked: return blocked
    branch = get_object_or_404(Branch, pk=branch_id, company_id=company_id)
    if request.method == "DELETE":
        with transaction.atomic():
            branch.is_active = False
            branch.save(update_fields=["is_active"])
            Warehouse.objects.filter(company_id=company_id, branch=branch).update(is_active=False)
        return Response(status=status.HTTP_204_NO_CONTENT)
    serializer = BranchSerializer(branch, data=request.data)
    serializer.is_valid(raise_exception=True)
    try:
        serializer.save()
    except IntegrityError:
        return Response({"error": "كود الفرع مستخدم داخل الشركة."}, status=status.HTTP_409_CONFLICT)
    return Response(status=status.HTTP_204_NO_CONTENT)

@api_view(["GET", "POST"])
def warehouses(request, company_id, branch_id):
    blocked = _development_only()
    if blocked: return blocked
    branch = get_object_or_404(Branch, pk=branch_id, company_id=company_id, company__is_active=True, is_active=True)
    if request.method == "GET":
        qs = Warehouse.objects.filter(company_id=company_id, branch=branch)
        return Response(WarehouseSerializer(qs, many=True).data)
    serializer = WarehouseSerializer(data=request.data)
    serializer.is_valid(raise_exception=True)
    try:
        warehouse = serializer.save(company_id=company_id, branch=branch)
    except IntegrityError:
        return Response({"error": "كود المخزن مستخدم داخل الفرع."}, status=status.HTTP_409_CONFLICT)
    return Response({"id": warehouse.id}, status=status.HTTP_201_CREATED)

@api_view(["PUT", "DELETE"])
def warehouse_detail(request, company_id, branch_id, warehouse_id):
    blocked = _development_only()
    if blocked: return blocked
    warehouse = get_object_or_404(Warehouse, pk=warehouse_id, company_id=company_id, branch_id=branch_id)
    if request.method == "DELETE":
        warehouse.is_active = False
        warehouse.save(update_fields=["is_active"])
        return Response(status=status.HTTP_204_NO_CONTENT)
    serializer = WarehouseSerializer(warehouse, data=request.data)
    serializer.is_valid(raise_exception=True)
    try:
        serializer.save()
    except IntegrityError:
        return Response({"error": "كود المخزن مستخدم داخل الفرع."}, status=status.HTTP_409_CONFLICT)
    return Response(status=status.HTTP_204_NO_CONTENT)

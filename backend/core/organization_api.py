from django.conf import settings
from django.contrib.auth import get_user_model
from django.db import IntegrityError, transaction
from django.shortcuts import get_object_or_404
from rest_framework import status
from rest_framework.decorators import api_view
from rest_framework.response import Response

from .models import Branch, BranchMembership, Company, CompanyMembership, Warehouse
from .serializers import BranchSerializer, CompanySerializer, WarehouseSerializer


COMPANY_ADMIN_ROLES = {CompanyMembership.Role.OWNER, CompanyMembership.Role.ADMIN}


def _development_only():
    if not settings.DEBUG:
        return Response(
            {"detail": "Business APIs are disabled outside isolated development."},
            status=status.HTTP_404_NOT_FOUND,
        )
    return None


def _membership_or_404(user, company_id):
    return get_object_or_404(
        CompanyMembership.objects.select_related("company"),
        user=user,
        company_id=company_id,
        is_active=True,
        company__is_active=True,
    )


def _is_company_admin(membership):
    return membership.role in COMPANY_ADMIN_ROLES


def _branch_access_or_404(membership, branch_id):
    if _is_company_admin(membership):
        return None
    return get_object_or_404(
        BranchMembership,
        membership=membership,
        company_id=membership.company_id,
        branch_id=branch_id,
        is_active=True,
        branch__is_active=True,
    )


def _can_manage_branch(membership, branch_access):
    return _is_company_admin(membership) or (
        branch_access is not None and branch_access.role == BranchMembership.Role.MANAGER
    )


def _forbidden(message="ليس لديك صلاحية لتنفيذ هذا الإجراء."):
    return Response({"detail": message}, status=status.HTTP_403_FORBIDDEN)


@api_view(["GET", "POST"])
def companies(request):
    blocked = _development_only()
    if blocked:
        return blocked

    if request.method == "GET":
        qs = Company.objects.filter(
            memberships__user=request.user,
            memberships__is_active=True,
            is_active=True,
        ).distinct()
        return Response(CompanySerializer(qs, many=True).data)

    code = str(request.data.get("code", "")).strip().upper()
    if code and Company.objects.filter(code=code).exists():
        return Response({"error": "يوجد بالفعل كود شركة مطابق."}, status=status.HTTP_409_CONFLICT)
    serializer = CompanySerializer(data=request.data)
    serializer.is_valid(raise_exception=True)
    try:
        with transaction.atomic():
            company = serializer.save()
            CompanyMembership.objects.create(
                company=company,
                user=request.user,
                role=CompanyMembership.Role.OWNER,
            )
    except IntegrityError:
        return Response({"error": "يوجد بالفعل كود شركة مطابق."}, status=status.HTTP_409_CONFLICT)
    return Response({"id": company.id, "role": CompanyMembership.Role.OWNER}, status=status.HTTP_201_CREATED)


@api_view(["PUT", "DELETE"])
def company_detail(request, company_id):
    blocked = _development_only()
    if blocked:
        return blocked
    membership = _membership_or_404(request.user, company_id)
    if not _is_company_admin(membership):
        return _forbidden()

    company = membership.company
    if request.method == "DELETE":
        if membership.role != CompanyMembership.Role.OWNER:
            return _forbidden("إلغاء الشركة متاح لمالك الشركة فقط.")
        with transaction.atomic():
            company.is_active = False
            company.save(update_fields=["is_active"])
            Branch.objects.filter(company=company).update(is_active=False)
            Warehouse.objects.filter(company=company).update(is_active=False)
            CompanyMembership.objects.filter(company=company).update(is_active=False)
            BranchMembership.objects.filter(company=company).update(is_active=False)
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
    if blocked:
        return blocked
    membership = _membership_or_404(request.user, company_id)
    company = membership.company

    if request.method == "GET":
        qs = Branch.objects.filter(company=company, is_active=True)
        if not _is_company_admin(membership):
            qs = qs.filter(
                member_access__membership=membership,
                member_access__is_active=True,
            )
        return Response(BranchSerializer(qs.distinct(), many=True).data)

    if not _is_company_admin(membership):
        return _forbidden("إنشاء الفروع متاح لمالك الشركة أو مسؤولها.")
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
    if blocked:
        return blocked
    membership = _membership_or_404(request.user, company_id)
    if not _is_company_admin(membership):
        return _forbidden()
    branch = get_object_or_404(Branch, pk=branch_id, company_id=company_id, is_active=True)
    if request.method == "DELETE":
        with transaction.atomic():
            branch.is_active = False
            branch.save(update_fields=["is_active"])
            Warehouse.objects.filter(company_id=company_id, branch=branch).update(is_active=False)
            BranchMembership.objects.filter(company_id=company_id, branch=branch).update(is_active=False)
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
    if blocked:
        return blocked
    membership = _membership_or_404(request.user, company_id)
    branch = get_object_or_404(
        Branch,
        pk=branch_id,
        company_id=company_id,
        company__is_active=True,
        is_active=True,
    )
    access = _branch_access_or_404(membership, branch_id)

    if request.method == "GET":
        qs = Warehouse.objects.filter(company_id=company_id, branch=branch, is_active=True)
        return Response(WarehouseSerializer(qs, many=True).data)

    if not _can_manage_branch(membership, access):
        return _forbidden("إدارة المخازن تتطلب صلاحية مدير الفرع أو مسؤول الشركة.")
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
    if blocked:
        return blocked
    membership = _membership_or_404(request.user, company_id)
    branch = get_object_or_404(Branch, pk=branch_id, company_id=company_id, is_active=True)
    access = _branch_access_or_404(membership, branch_id)
    if not _can_manage_branch(membership, access):
        return _forbidden("تعديل المخازن يتطلب صلاحية مدير الفرع أو مسؤول الشركة.")
    warehouse = get_object_or_404(
        Warehouse,
        pk=warehouse_id,
        company_id=company_id,
        branch_id=branch_id,
    )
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


@api_view(["GET", "POST"])
def company_memberships(request, company_id):
    blocked = _development_only()
    if blocked:
        return blocked
    actor = _membership_or_404(request.user, company_id)
    if not _is_company_admin(actor):
        return _forbidden("إدارة عضويات الشركة متاحة لمالك الشركة أو مسؤولها.")

    if request.method == "GET":
        rows = CompanyMembership.objects.filter(company_id=company_id).select_related("user").order_by("created_at")
        return Response([
            {"id": str(row.id), "username": row.user.get_username(), "role": row.role, "isActive": row.is_active}
            for row in rows
        ])

    username = str(request.data.get("username", "")).strip()
    role = str(request.data.get("role", CompanyMembership.Role.VIEWER)).strip().lower()
    allowed = {choice for choice, _label in CompanyMembership.Role.choices}
    if role not in allowed:
        return Response({"detail": "دور العضوية غير صالح."}, status=status.HTTP_400_BAD_REQUEST)
    if actor.role != CompanyMembership.Role.OWNER and role in COMPANY_ADMIN_ROLES:
        return _forbidden("مسؤول الشركة لا يستطيع منح دور المالك أو المسؤول.")
    user = get_object_or_404(get_user_model(), username=username)
    membership, created = CompanyMembership.objects.update_or_create(
        company_id=company_id,
        user=user,
        defaults={"role": role, "is_active": True},
    )
    return Response(
        {"id": str(membership.id), "username": user.get_username(), "role": membership.role},
        status=status.HTTP_201_CREATED if created else status.HTTP_200_OK,
    )


@api_view(["GET", "POST"])
def branch_memberships(request, company_id, membership_id):
    blocked = _development_only()
    if blocked:
        return blocked
    actor = _membership_or_404(request.user, company_id)
    if not _is_company_admin(actor):
        return _forbidden("إدارة صلاحيات الفروع متاحة لمالك الشركة أو مسؤولها.")
    target = get_object_or_404(
        CompanyMembership,
        pk=membership_id,
        company_id=company_id,
        is_active=True,
    )

    if request.method == "GET":
        rows = BranchMembership.objects.filter(
            company_id=company_id,
            membership=target,
            is_active=True,
        ).select_related("branch")
        return Response([
            {"id": str(row.id), "branchId": str(row.branch_id), "branchName": row.branch.name, "role": row.role}
            for row in rows
        ])

    branch_id = request.data.get("branchId")
    role = str(request.data.get("role", BranchMembership.Role.VIEWER)).strip().lower()
    allowed = {choice for choice, _label in BranchMembership.Role.choices}
    if role not in allowed:
        return Response({"detail": "دور الفرع غير صالح."}, status=status.HTTP_400_BAD_REQUEST)
    get_object_or_404(Branch, pk=branch_id, company_id=company_id, is_active=True)
    access, created = BranchMembership.objects.update_or_create(
        company_id=company_id,
        membership=target,
        branch_id=branch_id,
        defaults={"role": role, "is_active": True},
    )
    return Response(
        {"id": str(access.id), "branchId": str(access.branch_id), "role": access.role},
        status=status.HTTP_201_CREATED if created else status.HTTP_200_OK,
    )

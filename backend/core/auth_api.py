import json

from django.contrib.auth import authenticate, get_user_model, login as django_login, logout as django_logout, update_session_auth_hash
from django.contrib.auth.password_validation import validate_password
from django.contrib.sessions.models import Session
from django.core.exceptions import ValidationError
from django.http import JsonResponse
from django.middleware.csrf import get_token
from django.utils import timezone
from django.views.decorators.csrf import csrf_protect, ensure_csrf_cookie
from django.views.decorators.http import require_GET, require_POST
from rest_framework import status
from rest_framework.decorators import api_view, permission_classes
from rest_framework.permissions import IsAdminUser, IsAuthenticated
from rest_framework.response import Response




@require_GET
@ensure_csrf_cookie
def csrf_token(request):
    return JsonResponse({"csrfToken": get_token(request)})


@require_POST
@csrf_protect
def login(request):
    try:
        payload = json.loads(request.body or b"{}")
    except (json.JSONDecodeError, UnicodeDecodeError):
        return JsonResponse({"detail": "صيغة الطلب غير صالحة."}, status=400)
    if not isinstance(payload, dict):
        return JsonResponse({"detail": "صيغة الطلب غير صالحة."}, status=400)
    username = payload.get("username")
    password = payload.get("password")
    if not isinstance(username, str) or not username.strip() or not isinstance(password, str) or not password:
        return JsonResponse({"detail": "اسم المستخدم وكلمة المرور مطلوبان."}, status=400)

    user = authenticate(request, username=username.strip(), password=password)
    if user is None or not user.is_active:
        return JsonResponse({"detail": "بيانات الدخول غير صحيحة."}, status=401)

    django_login(request, user)
    return JsonResponse({
        "id": str(user.pk),
        "username": user.get_username(),
        "isStaff": bool(user.is_staff),
    })


@api_view(["GET"])
@permission_classes([IsAuthenticated])
def current_user(request):
    return Response({
        "id": str(request.user.pk),
        "username": request.user.get_username(),
        "isStaff": bool(request.user.is_staff),
    })


@api_view(["POST"])
@permission_classes([IsAuthenticated])
def logout(request):
    django_logout(request)
    return Response(status=status.HTTP_204_NO_CONTENT)


@api_view(["POST"])
@permission_classes([IsAuthenticated])
def change_password(request):
    current_password = request.data.get("currentPassword")
    new_password = request.data.get("newPassword")
    if not isinstance(current_password, str) or not isinstance(new_password, str):
        return Response(
            {"detail": "يجب إدخال كلمة المرور الحالية والجديدة."},
            status=status.HTTP_400_BAD_REQUEST,
        )
    if not request.user.check_password(current_password):
        return Response(
            {"currentPassword": ["كلمة المرور الحالية غير صحيحة."]},
            status=status.HTTP_400_BAD_REQUEST,
        )
    try:
        validate_password(new_password, user=request.user)
    except ValidationError as exc:
        return Response(
            {"newPassword": list(exc.messages)},
            status=status.HTTP_400_BAD_REQUEST,
        )

    request.user.set_password(new_password)
    request.user.save(update_fields=["password"])
    # Keep this session authenticated while Django's auth hash invalidates
    # other sessions created with the old password.
    update_session_auth_hash(request, request.user)
    return Response(status=status.HTTP_204_NO_CONTENT)


@api_view(["POST"])
@permission_classes([IsAdminUser])
def revoke_user_sessions(request):
    target_user_id = request.data.get("userId")
    if not isinstance(target_user_id, str) or not target_user_id.strip():
        return Response(
            {"detail": "يجب تحديد معرف المستخدم."},
            status=status.HTTP_400_BAD_REQUEST,
        )
    User = get_user_model()
    try:
        target_user_id = User._meta.pk.to_python(target_user_id)
    except (TypeError, ValueError, ValidationError):
        return Response(
            {"detail": "معرف المستخدم غير صالح."},
            status=status.HTTP_400_BAD_REQUEST,
        )
    if not User.objects.filter(pk=target_user_id).exists():
        return Response(
            {"detail": "المستخدم غير موجود."},
            status=status.HTTP_404_NOT_FOUND,
        )

    revoked = 0
    sessions = Session.objects.filter(expire_date__gt=timezone.now()).iterator()
    for session in sessions:
        try:
            data = session.get_decoded()
        except (ValueError, TypeError):
            continue
        if str(data.get("_auth_user_id", "")) == str(target_user_id):
            session.delete()
            revoked += 1
    return Response({"revokedSessions": revoked}, status=status.HTTP_200_OK)

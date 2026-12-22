from django.contrib.auth import logout as django_logout, update_session_auth_hash
from django.contrib.auth.password_validation import validate_password
from django.core.exceptions import ValidationError
from rest_framework import status
from rest_framework.decorators import api_view, permission_classes
from rest_framework.permissions import IsAuthenticated
from rest_framework.response import Response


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

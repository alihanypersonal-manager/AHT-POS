from django.urls import path

from . import auth_api

urlpatterns = [
    path("auth/csrf/", auth_api.csrf_token),
    path("auth/login/", auth_api.login),
    path("auth/me/", auth_api.current_user),
    path("auth/logout/", auth_api.logout),
    path("auth/change-password/", auth_api.change_password),
    path("auth/revoke-user-sessions/", auth_api.revoke_user_sessions),
]

from django.urls import path

from . import auth_api

urlpatterns = [
    path("auth/me/", auth_api.current_user),
    path("auth/logout/", auth_api.logout),
    path("auth/change-password/", auth_api.change_password),
]

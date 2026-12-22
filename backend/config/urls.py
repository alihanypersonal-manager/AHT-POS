from django.contrib import admin
from django.urls import include, path
from core.views import health_live, health_ready, root

urlpatterns = [
    path("", root),
    path("admin/", admin.site.urls),
    path("api/health/live/", health_live),
    path("api/health/ready/", health_ready),
    path("api/", include("core.organization_urls")),
    path("api/", include("core.auth_urls")),
    path("api/v1/", include("core.urls")),
]

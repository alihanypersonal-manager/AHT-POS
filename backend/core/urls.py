from django.http import JsonResponse
from django.urls import include, path
from django.views.decorators.http import require_GET

@require_GET
def api_root(request):
    return JsonResponse({
        "service": "AHT POS API",
        "status": "migration-in-progress",
        "modules": {
            "companies": "ported-development-only",
            "catalog": "pending-port",
            "inventory": "pending-port",
            "purchasing": "pending-port",
            "sales": "pending-port",
        },
    })

urlpatterns = [
    path("", api_root),
    path("", include("core.organization_urls")),
]

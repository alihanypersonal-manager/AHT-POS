from django.urls import path
from django.http import JsonResponse
from django.views.decorators.http import require_GET

@require_GET
def api_root(request):
    return JsonResponse({
        "service": "AHT POS API",
        "status": "migration-in-progress",
        "modules": {
            "companies": "pending-port",
            "catalog": "pending-port",
            "inventory": "pending-port",
            "purchasing": "pending-port",
            "sales": "pending-port",
        },
    })

urlpatterns = [path("", api_root)],

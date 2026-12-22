from django.db import connection
from django.http import JsonResponse
from django.views.decorators.http import require_GET

@require_GET
def root(request):
    return JsonResponse({
        "name": "AHT POS API",
        "apiVersion": "0.2.0",
        "stack": {"backend": "Django REST Framework", "database": "PostgreSQL"},
        "health": ["/api/health/live/", "/api/health/ready/"],
    })

@require_GET
def health_live(request):
    return JsonResponse({"status": "healthy", "service": "aht-pos-api"})

@require_GET
def health_ready(request):
    try:
        with connection.cursor() as cursor:
            cursor.execute("SELECT 1")
            cursor.fetchone()
        return JsonResponse({"status": "ready", "database": "available"})
    except Exception:
        return JsonResponse({"status": "not_ready", "database": "unavailable"}, status=503)

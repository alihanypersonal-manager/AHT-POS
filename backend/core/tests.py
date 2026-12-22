from django.test import TestCase
from django.urls import reverse
from django.db import connection

class HealthEndpointTests(TestCase):
    def test_liveness(self):
        response = self.client.get("/api/health/live/")
        self.assertEqual(response.status_code, 200)
        self.assertEqual(response.json()["status"], "healthy")

    def test_readiness_checks_postgresql(self):
        response = self.client.get("/api/health/ready/")
        self.assertEqual(response.status_code, 200)
        self.assertEqual(response.json()["database"], "available")

    def test_api_root_reports_migration_state(self):
        response = self.client.get("/api/v1/")
        self.assertEqual(response.status_code, 200)
        self.assertEqual(response.json()["status"], "migration-in-progress")

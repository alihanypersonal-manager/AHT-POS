from datetime import timedelta

from django.contrib.auth import get_user_model
from django.test import TestCase, override_settings
from django.utils import timezone

from core.auth_api import _login_bucket_hash
from core.models import LoginAttempt


@override_settings(DEBUG=True)
class LoginThrottleTests(TestCase):
    def setUp(self):
        self.user = get_user_model().objects.create_user(
            username="throttle-user",
            password="Throttle-Test-Password!",
        )

    def _post_login(self, password, remote_addr="198.51.100.30", username="throttle-user"):
        return self.client.post(
            "/api/auth/login/",
            {"username": username, "password": password},
            content_type="application/json",
            REMOTE_ADDR=remote_addr,
        )

    def test_user_is_temporarily_locked_after_five_failures(self):
        for _ in range(5):
            self.assertEqual(self._post_login("incorrect").status_code, 401)

        self.assertEqual(self._post_login("Throttle-Test-Password!").status_code, 429)
        key = _login_bucket_hash("user_ip", "throttle-user:198.51.100.30")
        self.assertTrue(LoginAttempt.objects.filter(key_hash=key, failure_count=5).exists())

    def test_expired_lock_allows_login_and_clears_user_bucket(self):
        key = _login_bucket_hash("user_ip", "throttle-user:198.51.100.31")
        LoginAttempt.objects.create(
            key_hash=key,
            failure_count=5,
            window_started_at=timezone.now() - timedelta(minutes=30),
            locked_until=timezone.now() - timedelta(seconds=1),
        )

        response = self._post_login("Throttle-Test-Password!", "198.51.100.31")

        self.assertEqual(response.status_code, 200)
        self.assertFalse(LoginAttempt.objects.filter(key_hash=key).exists())

    def test_ip_bucket_locks_after_thirty_failures(self):
        for index in range(30):
            response = self._post_login(
                "incorrect",
                "198.51.100.32",
                username=f"unknown-user-{index}",
            )
            self.assertEqual(response.status_code, 401, msg=f"failure {index + 1}")

        self.assertEqual(
            self._post_login("Throttle-Test-Password!", "198.51.100.32").status_code,
            429,
        )

from django.contrib.auth import get_user_model
from django.test import TestCase, override_settings


@override_settings(DEBUG=True)
class SessionLifecycleApiTests(TestCase):
    def setUp(self):
        self.user = get_user_model().objects.create_user(
            username="session-user",
            password="Current-Password-2026!",
        )
        self.client.force_login(self.user)

    def test_current_user_requires_authentication(self):
        response = self.client.get("/api/auth/me/")
        self.assertEqual(response.status_code, 200)
        self.assertEqual(response.json()["username"], "session-user")
        self.client.logout()
        self.assertEqual(self.client.get("/api/auth/me/").status_code, 403)

    def test_logout_invalidates_current_session(self):
        response = self.client.post("/api/auth/logout/")
        self.assertEqual(response.status_code, 204)
        self.assertEqual(self.client.get("/api/auth/me/").status_code, 403)

    def test_password_change_keeps_current_session_and_changes_credential(self):
        response = self.client.post("/api/auth/change-password/", {
            "currentPassword": "Current-Password-2026!",
            "newPassword": "New-Strong-Password-2026!",
        }, content_type="application/json")
        self.assertEqual(response.status_code, 204)
        self.user.refresh_from_db()
        self.assertTrue(self.user.check_password("New-Strong-Password-2026!"))
        self.assertFalse(self.user.check_password("Current-Password-2026!"))
        self.assertEqual(self.client.get("/api/auth/me/").status_code, 200)

    def test_password_change_rejects_wrong_current_password(self):
        response = self.client.post("/api/auth/change-password/", {
            "currentPassword": "wrong-password",
            "newPassword": "New-Strong-Password-2026!",
        }, content_type="application/json")
        self.assertEqual(response.status_code, 400)
        self.user.refresh_from_db()
        self.assertTrue(self.user.check_password("Current-Password-2026!"))

    def test_password_change_applies_django_password_validators(self):
        response = self.client.post("/api/auth/change-password/", {
            "currentPassword": "Current-Password-2026!",
            "newPassword": "123",
        }, content_type="application/json")
        self.assertEqual(response.status_code, 400)
        self.user.refresh_from_db()
        self.assertTrue(self.user.check_password("Current-Password-2026!"))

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

    def test_login_requires_csrf_token(self):
        from django.test import Client

        client = Client(enforce_csrf_checks=True)
        response = client.post(
            "/api/auth/login/",
            {"username": "session-user", "password": "invalid"},
            content_type="application/json",
        )
        self.assertEqual(response.status_code, 403)


    def test_login_with_valid_credentials_creates_authenticated_session(self):
        from django.test import Client

        client = Client()
        response = client.post(
            "/api/auth/login/",
            {"username": "session-user", "password": "Current-Password-2026!"},
            content_type="application/json",
        )
        self.assertEqual(response.status_code, 200)
        self.assertEqual(response.json()["username"], "session-user")
        self.assertTrue(client.session.get("_auth_user_id"))
        self.assertEqual(client.get("/api/auth/me/").status_code, 200)

    def test_login_rejects_invalid_credentials(self):
        from django.test import Client

        response = Client().post(
            "/api/auth/login/",
            {"username": "session-user", "password": "incorrect-password"},
            content_type="application/json",
        )
        self.assertEqual(response.status_code, 401)
        self.assertNotIn("_auth_user_id", response.wsgi_request.session)

    def test_login_rejects_inactive_user(self):
        from django.test import Client

        self.user.is_active = False
        self.user.save(update_fields=["is_active"])
        response = Client().post(
            "/api/auth/login/",
            {"username": "session-user", "password": "Current-Password-2026!"},
            content_type="application/json",
        )
        self.assertEqual(response.status_code, 401)

    def test_login_rejects_malformed_json(self):
        from django.test import Client

        response = Client().post(
            "/api/auth/login/",
            data=b'{"username":',
            content_type="application/json",
        )
        self.assertEqual(response.status_code, 400)

    def test_login_accepts_csrf_token_and_sets_session(self):
        from django.test import Client

        client = Client(enforce_csrf_checks=True)
        csrf_response = client.get("/api/auth/csrf/")
        self.assertEqual(csrf_response.status_code, 200)
        token = csrf_response.json()["csrfToken"]
        response = client.post(
            "/api/auth/login/",
            {"username": "session-user", "password": "Current-Password-2026!"},
            content_type="application/json",
            HTTP_X_CSRFTOKEN=token,
        )
        self.assertEqual(response.status_code, 200)
        self.assertTrue(client.session.get("_auth_user_id"))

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

    def test_admin_can_revoke_all_active_sessions_for_target_user(self):
        from django.contrib.sessions.models import Session

        target_client = self.client
        target_session_key = target_client.session.session_key
        self.assertIsNotNone(target_session_key)
        second_client = self.client_class()
        second_client.force_login(self.user)
        second_session_key = second_client.session.session_key
        self.assertIsNotNone(second_session_key)
        admin = get_user_model().objects.create_superuser(
            username="session-admin",
            email="admin@example.test",
            password="Admin-Password-2026!",
        )
        admin_client = self.client_class()
        admin_client.force_login(admin)
        response = admin_client.post(
            "/api/auth/revoke-user-sessions/",
            {"userId": str(self.user.pk)},
            content_type="application/json",
        )
        self.assertEqual(response.status_code, 200)
        self.assertEqual(response.json()["revokedSessions"], 2)
        self.assertFalse(Session.objects.filter(session_key=target_session_key).exists())
        self.assertFalse(Session.objects.filter(session_key=second_session_key).exists())

    def test_non_admin_cannot_revoke_user_sessions(self):
        response = self.client.post(
            "/api/auth/revoke-user-sessions/",
            {"userId": str(self.user.pk)},
            content_type="application/json",
        )
        self.assertEqual(response.status_code, 403)

    def test_revoke_user_sessions_rejects_invalid_and_unknown_ids(self):
        admin = get_user_model().objects.create_superuser(
            username="session-admin-2",
            email="admin2@example.test",
            password="Admin-Password-2026!",
        )
        admin_client = self.client_class()
        admin_client.force_login(admin)
        invalid = admin_client.post(
            "/api/auth/revoke-user-sessions/",
            {"userId": "not-a-valid-primary-key"},
            content_type="application/json",
        )
        self.assertEqual(invalid.status_code, 400)
        missing = admin_client.post(
            "/api/auth/revoke-user-sessions/",
            {"userId": "99999999"},
            content_type="application/json",
        )
        self.assertEqual(missing.status_code, 404)

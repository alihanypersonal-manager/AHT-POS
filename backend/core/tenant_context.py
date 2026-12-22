"""Transaction-local PostgreSQL company scope for RLS-protected POS tables."""

from contextlib import contextmanager

from django.db import connection, transaction


@contextmanager
def company_scope(company_id):
    """Temporarily set the trusted company context for the current transaction.

    Call only after the authenticated user has been authorized for company_id.
    The setting is transaction-local and restored before this context exits.
    """
    if company_id is None or not str(company_id).strip():
        raise ValueError("company_id is required for a POS database scope")

    with transaction.atomic():
        with connection.cursor() as cursor:
            cursor.execute("SELECT current_setting('aht.current_company_id', true)")
            previous_company_id = cursor.fetchone()[0] or ""
            cursor.execute(
                "SELECT set_config('aht.current_company_id', %s, true)",
                [str(company_id)],
            )
        try:
            yield
        finally:
            with connection.cursor() as cursor:
                cursor.execute(
                    "SELECT set_config('aht.current_company_id', %s, true)",
                    [previous_company_id],
                )

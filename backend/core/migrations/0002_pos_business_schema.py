from pathlib import Path

from django.db import migrations


def apply_pos_postgresql_schema(apps, schema_editor):
    """
    Apply the versioned PostgreSQL POS schema after the Django organization tables.
    The SQL is bundled beside this migration so Docker and CI use the same source.
    This migration is intentionally irreversible: restore a database backup to roll back.
    """
    sql_dir = Path(__file__).resolve().parent / "sql"
    with schema_editor.connection.cursor() as cursor:
        for filename in (
            "001_business_schema.sql",
            "002_integrity_hardening.sql",
            "003_document_invariants.sql",
        ):
            sql = (sql_dir / filename).read_text(encoding="utf-8")
            cursor.execute(sql)


class Migration(migrations.Migration):
    atomic = True

    dependencies = [
        ("core", "0001_initial"),
    ]

    operations = [
        migrations.RunPython(apply_pos_postgresql_schema),
    ]

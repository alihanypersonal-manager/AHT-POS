from pathlib import Path

from django.db import migrations


def apply_integrity_hardening(apps, schema_editor):
    sql_path = Path(__file__).resolve().parent / "sql" / "006_integrity_hardening.sql"
    with schema_editor.connection.cursor() as cursor:
        cursor.execute(sql_path.read_text(encoding="utf-8"))


class Migration(migrations.Migration):
    atomic = True

    dependencies = [
        ("core", "0004_query_indexes"),
    ]

    operations = [
        migrations.RunPython(apply_integrity_hardening),
    ]

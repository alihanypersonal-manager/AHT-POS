from pathlib import Path

from django.db import migrations


def apply_company_row_security(apps, schema_editor):
    sql_path = Path(__file__).resolve().parent / "sql" / "007_company_rls.sql"
    with schema_editor.connection.cursor() as cursor:
        cursor.execute(sql_path.read_text(encoding="utf-8"))


class Migration(migrations.Migration):
    atomic = True

    dependencies = [
        ("core", "0005_integrity_hardening"),
    ]

    operations = [
        migrations.RunPython(apply_company_row_security),
    ]

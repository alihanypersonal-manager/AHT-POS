from pathlib import Path

from django.db import migrations


def apply_orm_compatible_keys(apps, schema_editor):
    sql_path = Path(__file__).resolve().parent / "sql" / "004_orm_keys.sql"
    with schema_editor.connection.cursor() as cursor:
        cursor.execute(sql_path.read_text(encoding="utf-8"))


class Migration(migrations.Migration):
    atomic = True

    dependencies = [
        ("core", "0002_pos_business_schema"),
    ]

    operations = [
        migrations.RunPython(apply_orm_compatible_keys),
    ]

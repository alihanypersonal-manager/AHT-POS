from pathlib import Path

from django.db import migrations


def apply_query_indexes(apps, schema_editor):
    sql_path = Path(__file__).resolve().parent / "sql" / "005_query_indexes.sql"
    with schema_editor.connection.cursor() as cursor:
        cursor.execute(sql_path.read_text(encoding="utf-8"))


class Migration(migrations.Migration):
    atomic = True

    dependencies = [
        ("core", "0003_orm_compatible_keys"),
    ]

    operations = [
        migrations.RunPython(apply_query_indexes),
    ]

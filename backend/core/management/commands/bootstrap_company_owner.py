from django.contrib.auth import get_user_model
from django.core.management.base import BaseCommand, CommandError

from core.models import Company, CompanyMembership


class Command(BaseCommand):
    help = "Assign an existing Django superuser as the initial owner of a company."

    def add_arguments(self, parser):
        parser.add_argument("--company-code", required=True)
        parser.add_argument("--username", required=True)

    def handle(self, *args, **options):
        company_code = options["company_code"].strip().upper()
        username = options["username"].strip()
        company = Company.objects.filter(code=company_code, is_active=True).first()
        if company is None:
            raise CommandError(f"Active company with code {company_code!r} was not found.")

        user = get_user_model().objects.filter(username=username, is_active=True).first()
        if user is None:
            raise CommandError(f"Active user {username!r} was not found.")
        if not user.is_superuser:
            raise CommandError("The initial company owner must be an active Django superuser.")

        membership, created = CompanyMembership.objects.update_or_create(
            company=company,
            user=user,
            defaults={"role": CompanyMembership.Role.OWNER, "is_active": True},
        )
        action = "created" if created else "updated"
        self.stdout.write(self.style.SUCCESS(
            f"Company membership {action}: {username} is owner of {company.code}."
        ))

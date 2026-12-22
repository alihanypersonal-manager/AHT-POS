from rest_framework import serializers
from .models import Branch, Company, Warehouse

class CompanySerializer(serializers.ModelSerializer):
    currencyCode = serializers.CharField(source="currency_code")
    timeZoneId = serializers.CharField(source="time_zone_id")
    isActive = serializers.BooleanField(source="is_active", read_only=True)
    createdAtUtc = serializers.DateTimeField(source="created_at_utc", read_only=True)

    class Meta:
        model = Company
        fields = ["id", "code", "name", "currencyCode", "timeZoneId", "isActive", "createdAtUtc"]

    def validate_code(self, value):
        return value.strip().upper()

    def validate_currencyCode(self, value):
        value = value.strip().upper()
        if len(value) != 3:
            raise serializers.ValidationError("Currency code must contain 3 characters.")
        return value

class BranchSerializer(serializers.ModelSerializer):
    isActive = serializers.BooleanField(source="is_active", read_only=True)
    createdAtUtc = serializers.DateTimeField(source="created_at_utc", read_only=True)

    class Meta:
        model = Branch
        fields = ["id", "code", "name", "isActive", "createdAtUtc"]

    def validate_code(self, value):
        return value.strip().upper()

class WarehouseSerializer(serializers.ModelSerializer):
    isActive = serializers.BooleanField(source="is_active", read_only=True)

    class Meta:
        model = Warehouse
        fields = ["id", "code", "name", "isActive"]

    def validate_code(self, value):
        return value.strip().upper()

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Database.Migrations;

/// <inheritdoc />
public partial class AddPowerUserRole : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "MustChangePassword",
            schema: "public",
            table: "User",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateTime>(
            name: "SessionsRevokedAt",
            schema: "public",
            table: "User",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.InsertData(
            schema: "public",
            table: "Role",
            columns: new[] { "Id", "CreatedAt", "Description", "IsActive", "Name", "UpdatedAt" },
            values: new object[] { new Guid("a0000000-0000-0000-0000-000000000003"), new DateTime(2026, 10, 3, 0, 0, 0, 0, DateTimeKind.Utc), "Creates and sets up own locations", true, "PowerUser", new DateTime(2026, 10, 3, 0, 0, 0, 0, DateTimeKind.Utc) });

        // Spec 025, FR-005: everyone who owns a location keeps setting it up, so they become PowerUsers (Admins too,
        // so that revoking Admin later leaves a PowerUser). Safe to run twice.
        migrationBuilder.Sql("""
            INSERT INTO public."UserRole" ("UserId", "RoleId", "AssignedAt")
            SELECT DISTINCT ul."UserId", 'a0000000-0000-0000-0000-000000000003'::uuid, now()
            FROM public."UserLocation" ul
            WHERE ul."Role" = 'Owner'
              AND NOT EXISTS (SELECT 1 FROM public."UserRole" ur
                              WHERE ur."UserId" = ul."UserId"
                                AND ur."RoleId" = 'a0000000-0000-0000-0000-000000000003'::uuid);
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DELETE FROM public."UserRole" WHERE "RoleId" = 'a0000000-0000-0000-0000-000000000003'::uuid;
            """);

        migrationBuilder.DeleteData(
            schema: "public",
            table: "Role",
            keyColumn: "Id",
            keyValue: new Guid("a0000000-0000-0000-0000-000000000003"));

        migrationBuilder.DropColumn(
            name: "MustChangePassword",
            schema: "public",
            table: "User");

        migrationBuilder.DropColumn(
            name: "SessionsRevokedAt",
            schema: "public",
            table: "User");
    }
}

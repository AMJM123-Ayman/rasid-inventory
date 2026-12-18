using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rasid.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261218191604_AddDemoAndKeys : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateOnly>(
            name: "DemoSeededOn",
            table: "Tenants",
            type: "date",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "DataProtectionKeys",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                FriendlyName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Xml = table.Column<string>(type: "nvarchar(max)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DataProtectionKeys", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Tenants_IsDemo",
            table: "Tenants",
            column: "IsDemo",
            filter: "[IsDemo] = 1");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "DataProtectionKeys");

        migrationBuilder.DropIndex(
            name: "IX_Tenants_IsDemo",
            table: "Tenants");

        migrationBuilder.DropColumn(
            name: "DemoSeededOn",
            table: "Tenants");
    }
}

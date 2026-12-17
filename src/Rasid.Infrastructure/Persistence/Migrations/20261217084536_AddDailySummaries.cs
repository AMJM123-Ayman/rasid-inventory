using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rasid.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261217084536_AddDailySummaries : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "DailySummaries",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Day = table.Column<DateOnly>(type: "date", nullable: false),
                SalesTotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                InvoiceCount = table.Column<int>(type: "int", nullable: false),
                LowStockCount = table.Column<int>(type: "int", nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DailySummaries", x => x.Id);
                table.CheckConstraint("CK_DailySummaries_NotNegative", "[SalesTotal] >= 0 AND [InvoiceCount] >= 0 AND [LowStockCount] >= 0");
                table.ForeignKey(
                    name: "FK_DailySummaries_Tenants_TenantId",
                    column: x => x.TenantId,
                    principalTable: "Tenants",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_DailySummaries_TenantId_Day",
            table: "DailySummaries",
            columns: new[] { "TenantId", "Day" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "DailySummaries");
    }
}

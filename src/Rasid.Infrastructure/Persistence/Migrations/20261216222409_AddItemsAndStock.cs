using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rasid.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261216222409_AddItemsAndStock : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Items",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Sku = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                NameAr = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                NameEn = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                Unit = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                SalePrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                ReorderLevel = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false),
                IsActive = table.Column<bool>(type: "bit", nullable: false),
                Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Items", x => x.Id);
                table.CheckConstraint("CK_Items_ReorderLevel", "[ReorderLevel] >= 0");
                table.CheckConstraint("CK_Items_SalePrice", "[SalePrice] >= 0");
                table.ForeignKey(
                    name: "FK_Items_Tenants_TenantId",
                    column: x => x.TenantId,
                    principalTable: "Tenants",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "StockBalances",
            columns: table => new
            {
                WarehouseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Quantity = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_StockBalances", x => new { x.WarehouseId, x.ItemId });
                table.CheckConstraint("CK_StockBalances_Quantity", "[Quantity] >= 0");
                table.ForeignKey(
                    name: "FK_StockBalances_Items_ItemId",
                    column: x => x.ItemId,
                    principalTable: "Items",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_StockBalances_Tenants_TenantId",
                    column: x => x.TenantId,
                    principalTable: "Tenants",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_StockBalances_Warehouses_WarehouseId",
                    column: x => x.WarehouseId,
                    principalTable: "Warehouses",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "StockMovements",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                WarehouseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Quantity = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false),
                Type = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                Reference = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_StockMovements", x => x.Id);
                table.CheckConstraint("CK_StockMovements_Quantity", "[Quantity] <> 0");
                table.ForeignKey(
                    name: "FK_StockMovements_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_StockMovements_Items_ItemId",
                    column: x => x.ItemId,
                    principalTable: "Items",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_StockMovements_Tenants_TenantId",
                    column: x => x.TenantId,
                    principalTable: "Tenants",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_StockMovements_Warehouses_WarehouseId",
                    column: x => x.WarehouseId,
                    principalTable: "Warehouses",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Items_TenantId_Sku",
            table: "Items",
            columns: new[] { "TenantId", "Sku" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_StockBalances_ItemId",
            table: "StockBalances",
            column: "ItemId");

        migrationBuilder.CreateIndex(
            name: "IX_StockBalances_TenantId_ItemId",
            table: "StockBalances",
            columns: new[] { "TenantId", "ItemId" });

        migrationBuilder.CreateIndex(
            name: "IX_StockMovements_ItemId",
            table: "StockMovements",
            column: "ItemId");

        migrationBuilder.CreateIndex(
            name: "IX_StockMovements_TenantId_CreatedAtUtc",
            table: "StockMovements",
            columns: new[] { "TenantId", "CreatedAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_StockMovements_TenantId_ItemId_CreatedAtUtc",
            table: "StockMovements",
            columns: new[] { "TenantId", "ItemId", "CreatedAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_StockMovements_UserId",
            table: "StockMovements",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_StockMovements_WarehouseId_ItemId",
            table: "StockMovements",
            columns: new[] { "WarehouseId", "ItemId" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "StockBalances");

        migrationBuilder.DropTable(
            name: "StockMovements");

        migrationBuilder.DropTable(
            name: "Items");
    }
}

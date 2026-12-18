using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rasid.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261218182515_AddAuditEntries : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AuditEntries",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                Entity = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                EntityId = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                Label = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                Action = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                Changes = table.Column<string>(type: "nvarchar(max)", nullable: false),
                AtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AuditEntries", x => x.Id);
                table.CheckConstraint("CK_AuditEntries_ChangesIsJson", "ISJSON([Changes]) = 1");
                table.ForeignKey(
                    name: "FK_AuditEntries_Tenants_TenantId",
                    column: x => x.TenantId,
                    principalTable: "Tenants",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AuditEntries_TenantId_AtUtc_Id",
            table: "AuditEntries",
            columns: new[] { "TenantId", "AtUtc", "Id" },
            descending: new[] { false, true, true });

        migrationBuilder.CreateIndex(
            name: "IX_AuditEntries_TenantId_Entity_AtUtc",
            table: "AuditEntries",
            columns: new[] { "TenantId", "Entity", "AtUtc" },
            descending: new[] { false, false, true });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AuditEntries");
    }
}

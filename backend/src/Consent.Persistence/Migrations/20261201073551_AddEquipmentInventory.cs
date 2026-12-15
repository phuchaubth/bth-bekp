using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEquipmentInventory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EquipmentInventories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false, collation: "Latin1_General_100_CI_AI"),
                    ScopeLabel = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ClosedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ClosedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EquipmentInventories", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EquipmentInventoryLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AuditId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Code = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    Name = table.Column<string>(type: "nvarchar(750)", maxLength: 750, nullable: false, collation: "Latin1_General_100_CI_AI"),
                    Listed = table.Column<bool>(type: "bit", nullable: false),
                    BookDepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    BookLocation = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    BookStatus = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Found = table.Column<bool>(type: "bit", nullable: false),
                    FoundDepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Condition = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    NeedsRelabel = table.Column<bool>(type: "bit", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    FoundAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    FoundByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    FoundByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EquipmentInventoryLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EquipmentInventoryLines_EquipmentAssets_AssetId",
                        column: x => x.AssetId,
                        principalTable: "EquipmentAssets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EquipmentInventoryLines_EquipmentInventories_AuditId",
                        column: x => x.AuditId,
                        principalTable: "EquipmentInventories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentInventories_CreatedAtUtc",
                table: "EquipmentInventories",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentInventoryLines_AssetId",
                table: "EquipmentInventoryLines",
                column: "AssetId");

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentInventoryLines_AuditId_AssetId",
                table: "EquipmentInventoryLines",
                columns: new[] { "AuditId", "AssetId" },
                unique: true,
                filter: "[AssetId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentInventoryLines_AuditId_Code",
                table: "EquipmentInventoryLines",
                columns: new[] { "AuditId", "Code" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EquipmentInventoryLines");

            migrationBuilder.DropTable(
                name: "EquipmentInventories");
        }
    }
}

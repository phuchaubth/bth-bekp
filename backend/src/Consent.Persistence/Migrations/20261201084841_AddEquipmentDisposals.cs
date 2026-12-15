using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEquipmentDisposals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateSequence(
                name: "EquipmentDisposalNumbers");

            migrationBuilder.CreateTable(
                name: "EquipmentDisposals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Number = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    TotalCost = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    DecisionNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    DecisionDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ApprovedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ApprovedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Method = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    DisposedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Recipient = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Proceeds = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                    CompletionNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CompletedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CloseReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ClosedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EquipmentDisposals", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EquipmentDisposalEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DisposalId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Text = table.Column<string>(type: "nvarchar(1500)", maxLength: 1500, nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ActorName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    AtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EquipmentDisposalEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EquipmentDisposalEntries_EquipmentDisposals_DisposalId",
                        column: x => x.DisposalId,
                        principalTable: "EquipmentDisposals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "EquipmentDisposalItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DisposalId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssetCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    AssetName = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false, collation: "Latin1_General_100_CI_AI"),
                    SerialNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Cost = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PreviousStatus = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    HasStorage = table.Column<bool>(type: "bit", nullable: false),
                    DiskSerial = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    DiskRemovedBy = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    DiskRemovedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    DiskStoragePlace = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    DiskHandling = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    DestroyedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    DestructionMinutes = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EquipmentDisposalItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EquipmentDisposalItems_EquipmentAssets_AssetId",
                        column: x => x.AssetId,
                        principalTable: "EquipmentAssets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EquipmentDisposalItems_EquipmentDisposals_DisposalId",
                        column: x => x.DisposalId,
                        principalTable: "EquipmentDisposals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentDisposalEntries_DisposalId_AtUtc",
                table: "EquipmentDisposalEntries",
                columns: new[] { "DisposalId", "AtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentDisposalItems_AssetCode",
                table: "EquipmentDisposalItems",
                column: "AssetCode");

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentDisposalItems_AssetId",
                table: "EquipmentDisposalItems",
                column: "AssetId");

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentDisposalItems_DiskHandling",
                table: "EquipmentDisposalItems",
                column: "DiskHandling");

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentDisposalItems_DisposalId_AssetId",
                table: "EquipmentDisposalItems",
                columns: new[] { "DisposalId", "AssetId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentDisposals_CreatedAtUtc",
                table: "EquipmentDisposals",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentDisposals_Number",
                table: "EquipmentDisposals",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentDisposals_Status_CreatedAtUtc",
                table: "EquipmentDisposals",
                columns: new[] { "Status", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EquipmentDisposalEntries");

            migrationBuilder.DropTable(
                name: "EquipmentDisposalItems");

            migrationBuilder.DropTable(
                name: "EquipmentDisposals");

            migrationBuilder.DropSequence(
                name: "EquipmentDisposalNumbers");
        }
    }
}

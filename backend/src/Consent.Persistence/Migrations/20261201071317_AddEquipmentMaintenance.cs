using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEquipmentMaintenance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateSequence(
                name: "EquipmentMaintenanceNumbers");

            migrationBuilder.CreateTable(
                name: "EquipmentMaintenancePlans",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false, collation: "Latin1_General_100_CI_AI"),
                    TypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IntervalMonths = table.Column<int>(type: "int", nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    LeadDays = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Checklist = table.Column<string>(type: "nvarchar(max)", maxLength: 6030, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EquipmentMaintenancePlans", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EquipmentMaintenancePlans_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EquipmentMaintenancePlans_EquipmentTypes_TypeId",
                        column: x => x.TypeId,
                        principalTable: "EquipmentTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EquipmentMaintenanceOrders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Number = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    PlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlanName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false, collation: "Latin1_General_100_CI_AI"),
                    AssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssetCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    AssetName = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false, collation: "Latin1_General_100_CI_AI"),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    LaborHours = table.Column<decimal>(type: "decimal(8,2)", precision: 8, scale: 2, nullable: false),
                    SkipReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ClosedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ClosedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ClosedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ClosedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true, collation: "Latin1_General_100_CI_AI"),
                    RepairTicketId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RepairTicketNumber = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EquipmentMaintenanceOrders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EquipmentMaintenanceOrders_EquipmentAssets_AssetId",
                        column: x => x.AssetId,
                        principalTable: "EquipmentAssets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EquipmentMaintenanceOrders_EquipmentMaintenancePlans_PlanId",
                        column: x => x.PlanId,
                        principalTable: "EquipmentMaintenancePlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EquipmentMaintenanceOrderItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false),
                    Text = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Result = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EquipmentMaintenanceOrderItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EquipmentMaintenanceOrderItems_EquipmentMaintenanceOrders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "EquipmentMaintenanceOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentMaintenanceOrderItems_OrderId_Position",
                table: "EquipmentMaintenanceOrderItems",
                columns: new[] { "OrderId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentMaintenanceOrders_AssetId_DueDate",
                table: "EquipmentMaintenanceOrders",
                columns: new[] { "AssetId", "DueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentMaintenanceOrders_ClosedOn",
                table: "EquipmentMaintenanceOrders",
                column: "ClosedOn");

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentMaintenanceOrders_DepartmentId_DueDate",
                table: "EquipmentMaintenanceOrders",
                columns: new[] { "DepartmentId", "DueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentMaintenanceOrders_Number",
                table: "EquipmentMaintenanceOrders",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentMaintenanceOrders_PlanId_AssetId_DueDate",
                table: "EquipmentMaintenanceOrders",
                columns: new[] { "PlanId", "AssetId", "DueDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentMaintenanceOrders_PlanId_AssetId_Open",
                table: "EquipmentMaintenanceOrders",
                columns: new[] { "PlanId", "AssetId" },
                unique: true,
                filter: "[Status] = 'Open'");

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentMaintenanceOrders_Status_DueDate",
                table: "EquipmentMaintenanceOrders",
                columns: new[] { "Status", "DueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentMaintenancePlans_DepartmentId",
                table: "EquipmentMaintenancePlans",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentMaintenancePlans_TypeId",
                table: "EquipmentMaintenancePlans",
                column: "TypeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EquipmentMaintenanceOrderItems");

            migrationBuilder.DropTable(
                name: "EquipmentMaintenanceOrders");

            migrationBuilder.DropTable(
                name: "EquipmentMaintenancePlans");

            migrationBuilder.DropSequence(
                name: "EquipmentMaintenanceNumbers");
        }
    }
}

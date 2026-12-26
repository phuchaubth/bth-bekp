using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDepreciation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EquipmentAssetCostChanges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ChangedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                    CostBefore = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                    CostAfter = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                    DocumentNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RecordedById = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RecordedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    RecordedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EquipmentAssetCostChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EquipmentAssetCostChanges_EquipmentAssets_AssetId",
                        column: x => x.AssetId,
                        principalTable: "EquipmentAssets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EquipmentAssetFinances",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CategoryCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    LifeYears = table.Column<int>(type: "int", nullable: true),
                    StartYear = table.Column<int>(type: "int", nullable: true),
                    OpeningYear = table.Column<int>(type: "int", nullable: true),
                    OpeningAccumulated = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EquipmentAssetFinances", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EquipmentAssetFinances_EquipmentAssets_AssetId",
                        column: x => x.AssetId,
                        principalTable: "EquipmentAssets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EquipmentDepreciationRegulations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    DocumentNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    AppliesFromYear = table.Column<int>(type: "int", nullable: false),
                    MinCost = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                    MinLifeYears = table.Column<int>(type: "int", nullable: false),
                    TransitionMethod = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EquipmentDepreciationRegulations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EquipmentDepreciationCategories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RegulationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    GroupName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    LifeYears = table.Column<int>(type: "int", nullable: true),
                    RatePercent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EquipmentDepreciationCategories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EquipmentDepreciationCategories_EquipmentDepreciationRegulations_RegulationId",
                        column: x => x.RegulationId,
                        principalTable: "EquipmentDepreciationRegulations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EquipmentDepreciationPeriods",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Year = table.Column<int>(type: "int", nullable: false),
                    RegulationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RegulationName = table.Column<string>(type: "nvarchar(303)", maxLength: 303, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    ToolCount = table.Column<int>(type: "int", nullable: false),
                    ComputedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ComputedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ClosedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ClosedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ReopenedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReopenedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ReopenReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EquipmentDepreciationPeriods", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EquipmentDepreciationPeriods_EquipmentDepreciationRegulations_RegulationId",
                        column: x => x.RegulationId,
                        principalTable: "EquipmentDepreciationRegulations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EquipmentDepreciationTypeMappings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RegulationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EquipmentTypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EquipmentDepreciationTypeMappings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EquipmentDepreciationTypeMappings_EquipmentDepreciationCategories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "EquipmentDepreciationCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EquipmentDepreciationTypeMappings_EquipmentDepreciationRegulations_RegulationId",
                        column: x => x.RegulationId,
                        principalTable: "EquipmentDepreciationRegulations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EquipmentDepreciationTypeMappings_EquipmentTypes_EquipmentTypeId",
                        column: x => x.EquipmentTypeId,
                        principalTable: "EquipmentTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EquipmentDepreciationLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PeriodId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Year = table.Column<int>(type: "int", nullable: false),
                    AssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssetCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    AssetName = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DepartmentName = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    TypeName = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    Group = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Classification = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CategoryCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    CategoryName = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CategoryGroup = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    StartYear = table.Column<int>(type: "int", nullable: true),
                    LifeYears = table.Column<int>(type: "int", nullable: true),
                    RatePercent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                    Cost = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                    CostIncrease = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                    CostDecrease = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                    OpeningAccumulated = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                    AnnualAmount = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                    ClosingAccumulated = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                    RemainingValue = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                    Basis = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Issue = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EquipmentDepreciationLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EquipmentDepreciationLines_EquipmentAssets_AssetId",
                        column: x => x.AssetId,
                        principalTable: "EquipmentAssets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EquipmentDepreciationLines_EquipmentDepreciationPeriods_PeriodId",
                        column: x => x.PeriodId,
                        principalTable: "EquipmentDepreciationPeriods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentAssetCostChanges_AssetId_ChangedOn",
                table: "EquipmentAssetCostChanges",
                columns: new[] { "AssetId", "ChangedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentAssetFinances_AssetId",
                table: "EquipmentAssetFinances",
                column: "AssetId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentDepreciationCategories_RegulationId_Code",
                table: "EquipmentDepreciationCategories",
                columns: new[] { "RegulationId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentDepreciationLines_AssetId_Year",
                table: "EquipmentDepreciationLines",
                columns: new[] { "AssetId", "Year" });

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentDepreciationLines_PeriodId_AssetId",
                table: "EquipmentDepreciationLines",
                columns: new[] { "PeriodId", "AssetId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentDepreciationPeriods_RegulationId",
                table: "EquipmentDepreciationPeriods",
                column: "RegulationId");

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentDepreciationPeriods_Year",
                table: "EquipmentDepreciationPeriods",
                column: "Year",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentDepreciationRegulations_AppliesFromYear",
                table: "EquipmentDepreciationRegulations",
                column: "AppliesFromYear",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentDepreciationTypeMappings_CategoryId",
                table: "EquipmentDepreciationTypeMappings",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentDepreciationTypeMappings_EquipmentTypeId",
                table: "EquipmentDepreciationTypeMappings",
                column: "EquipmentTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentDepreciationTypeMappings_RegulationId_EquipmentTypeId",
                table: "EquipmentDepreciationTypeMappings",
                columns: new[] { "RegulationId", "EquipmentTypeId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EquipmentAssetCostChanges");

            migrationBuilder.DropTable(
                name: "EquipmentAssetFinances");

            migrationBuilder.DropTable(
                name: "EquipmentDepreciationLines");

            migrationBuilder.DropTable(
                name: "EquipmentDepreciationTypeMappings");

            migrationBuilder.DropTable(
                name: "EquipmentDepreciationPeriods");

            migrationBuilder.DropTable(
                name: "EquipmentDepreciationCategories");

            migrationBuilder.DropTable(
                name: "EquipmentDepreciationRegulations");
        }
    }
}

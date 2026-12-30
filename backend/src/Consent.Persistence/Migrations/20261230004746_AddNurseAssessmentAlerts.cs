using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddNurseAssessmentAlerts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LateReason",
                table: "OutpatientAssessments",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "NurseAssessmentAlerts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    PatientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EncounterNo = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    AssessmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Recipients = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NurseAssessmentAlerts", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_NurseAssessmentAlerts_AssessmentId",
                table: "NurseAssessmentAlerts",
                column: "AssessmentId",
                unique: true,
                filter: "[AssessmentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_NurseAssessmentAlerts_CreatedAtUtc",
                table: "NurseAssessmentAlerts",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_NurseAssessmentAlerts_EncounterNo",
                table: "NurseAssessmentAlerts",
                column: "EncounterNo",
                unique: true,
                filter: "[EncounterNo] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "NurseAssessmentAlerts");

            migrationBuilder.DropColumn(
                name: "LateReason",
                table: "OutpatientAssessments");
        }
    }
}

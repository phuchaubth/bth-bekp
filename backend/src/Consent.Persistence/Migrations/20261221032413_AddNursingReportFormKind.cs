using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddNursingReportFormKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FormKind",
                table: "NursingReportDepartments",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Clinical");

            migrationBuilder.AddColumn<bool>(
                name: "ListedInOutpatientTables",
                table: "NursingReportDepartments",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FormKind",
                table: "NursingReportDepartments");

            migrationBuilder.DropColumn(
                name: "ListedInOutpatientTables",
                table: "NursingReportDepartments");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEmrInpatientFolders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DocumentTypeName",
                table: "EmrSubmissions",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "FolderInpatient",
                table: "EmrSubmissions",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FolderName",
                table: "EmrSubmissions",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "FolderInpatient",
                table: "EmrFilingPlaces",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DocumentTypeName",
                table: "EmrSubmissions");

            migrationBuilder.DropColumn(
                name: "FolderInpatient",
                table: "EmrSubmissions");

            migrationBuilder.DropColumn(
                name: "FolderName",
                table: "EmrSubmissions");

            migrationBuilder.DropColumn(
                name: "FolderInpatient",
                table: "EmrFilingPlaces");
        }
    }
}

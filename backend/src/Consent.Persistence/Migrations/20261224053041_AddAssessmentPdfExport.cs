using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAssessmentPdfExport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ExportCount",
                table: "OutpatientAssessments",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastExportedAtUtc",
                table: "OutpatientAssessments",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LastExportedByUserId",
                table: "OutpatientAssessments",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastExportedPath",
                table: "OutpatientAssessments",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExportCount",
                table: "OutpatientAssessments");

            migrationBuilder.DropColumn(
                name: "LastExportedAtUtc",
                table: "OutpatientAssessments");

            migrationBuilder.DropColumn(
                name: "LastExportedByUserId",
                table: "OutpatientAssessments");

            migrationBuilder.DropColumn(
                name: "LastExportedPath",
                table: "OutpatientAssessments");
        }
    }
}

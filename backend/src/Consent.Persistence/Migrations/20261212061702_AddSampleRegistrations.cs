using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSampleRegistrations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateSequence(
                name: "SampleRegistrationNumbers");

            migrationBuilder.AddColumn<Guid>(
                name: "SampleUnitId",
                table: "Users",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SampleUnits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false, collation: "Latin1_General_100_CI_AI"),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SampleUnits", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SampleRegistrations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Number = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    SampleUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FullName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false, collation: "Latin1_General_100_CI_AI"),
                    Gender = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    DateOfBirth = table.Column<DateOnly>(type: "date", nullable: false),
                    Ethnicity = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Religion = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    EducationLevel = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    CitizenIdEncrypted = table.Column<string>(type: "varchar(512)", unicode: false, maxLength: 512, nullable: true),
                    HealthInsuranceNumberEncrypted = table.Column<string>(type: "varchar(512)", unicode: false, maxLength: 512, nullable: true),
                    Occupation = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    PermanentAddress = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    CurrentAddress = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    PhoneNumberEncrypted = table.Column<string>(type: "varchar(512)", unicode: false, maxLength: 512, nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CancelledAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CancelledByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CancelledByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CancelReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CitizenIdHash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SampleRegistrations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SampleRegistrations_SampleUnits_SampleUnitId",
                        column: x => x.SampleUnitId,
                        principalTable: "SampleUnits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SampleRegistrations_Users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Users_SampleUnitId",
                table: "Users",
                column: "SampleUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_SampleRegistrations_CitizenIdHash",
                table: "SampleRegistrations",
                column: "CitizenIdHash");

            migrationBuilder.CreateIndex(
                name: "IX_SampleRegistrations_CreatedAtUtc",
                table: "SampleRegistrations",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_SampleRegistrations_CreatedByUserId",
                table: "SampleRegistrations",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_SampleRegistrations_Number",
                table: "SampleRegistrations",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SampleRegistrations_SampleUnitId_CreatedAtUtc",
                table: "SampleRegistrations",
                columns: new[] { "SampleUnitId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SampleUnits_Code",
                table: "SampleUnits",
                column: "Code",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Users_SampleUnits_SampleUnitId",
                table: "Users",
                column: "SampleUnitId",
                principalTable: "SampleUnits",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Users_SampleUnits_SampleUnitId",
                table: "Users");

            migrationBuilder.DropTable(
                name: "SampleRegistrations");

            migrationBuilder.DropTable(
                name: "SampleUnits");

            migrationBuilder.DropIndex(
                name: "IX_Users_SampleUnitId",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "SampleUnitId",
                table: "Users");

            migrationBuilder.DropSequence(
                name: "SampleRegistrationNumbers");
        }
    }
}

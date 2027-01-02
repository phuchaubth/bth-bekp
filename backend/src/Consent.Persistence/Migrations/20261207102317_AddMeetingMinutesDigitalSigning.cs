using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMeetingMinutesDigitalSigning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ChairSignedAtUtc",
                table: "MeetingMinutes",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ChairSignedByName",
                table: "MeetingMinutes",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SecretarySignedAtUtc",
                table: "MeetingMinutes",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SecretarySignedByName",
                table: "MeetingMinutes",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MeetingMinutesSignedFiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MinutesId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Content = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                    ChairPage = table.Column<int>(type: "int", nullable: false),
                    ChairX = table.Column<int>(type: "int", nullable: false),
                    ChairY = table.Column<int>(type: "int", nullable: false),
                    ChairWidth = table.Column<int>(type: "int", nullable: false),
                    ChairHeight = table.Column<int>(type: "int", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MeetingMinutesSignedFiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MeetingMinutesSignedFiles_MeetingMinutes_MinutesId",
                        column: x => x.MinutesId,
                        principalTable: "MeetingMinutes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MeetingMinutesSignedFiles_MinutesId",
                table: "MeetingMinutesSignedFiles",
                column: "MinutesId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MeetingMinutesSignedFiles");

            migrationBuilder.DropColumn(
                name: "ChairSignedAtUtc",
                table: "MeetingMinutes");

            migrationBuilder.DropColumn(
                name: "ChairSignedByName",
                table: "MeetingMinutes");

            migrationBuilder.DropColumn(
                name: "SecretarySignedAtUtc",
                table: "MeetingMinutes");

            migrationBuilder.DropColumn(
                name: "SecretarySignedByName",
                table: "MeetingMinutes");
        }
    }
}

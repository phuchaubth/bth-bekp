using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddConsentFormPdfExports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ConsentFormPdfExports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FormId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FirstExportedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    LastExportedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    LastExportedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LastPath = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ExportCount = table.Column<int>(type: "int", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConsentFormPdfExports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConsentFormPdfExports_ConsentForms_FormId",
                        column: x => x.FormId,
                        principalTable: "ConsentForms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ConsentFormPdfExports_Users_LastExportedByUserId",
                        column: x => x.LastExportedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ConsentFormPdfExports_FormId",
                table: "ConsentFormPdfExports",
                column: "FormId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ConsentFormPdfExports_LastExportedByUserId",
                table: "ConsentFormPdfExports",
                column: "LastExportedByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConsentFormPdfExports");
        }
    }
}

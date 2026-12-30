using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEmrFiling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EmrFilingPlaces",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Target = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    FormKind = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    TemplateCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    DocumentTypeId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    DocumentTypeCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    DocumentTypeName = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    FolderId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    FolderName = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    FolderGroupName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmrFilingPlaces", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EmrSubmissions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Target = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    FormKind = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    FormId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SignedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AttachmentId = table.Column<string>(type: "varchar(36)", unicode: false, maxLength: 36, nullable: false),
                    Status = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    StartedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    StartedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StartedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SentAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    HisEmployeeId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    PdfKey = table.Column<string>(type: "varchar(300)", unicode: false, maxLength: 300, nullable: true),
                    PdfSha256 = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    FileName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    FilePath = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Error = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmrSubmissions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "HisAccountLinks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Target = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmployeeId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    EmployeeName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    LinkedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HisAccountLinks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HisAccountLinks_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmrFilingPlaces_Target_FormKind_TemplateCode",
                table: "EmrFilingPlaces",
                columns: new[] { "Target", "FormKind", "TemplateCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmrSubmissions_AttachmentId",
                table: "EmrSubmissions",
                column: "AttachmentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmrSubmissions_FormId_Target_FormKind_SignedAtUtc",
                table: "EmrSubmissions",
                columns: new[] { "FormId", "Target", "FormKind", "SignedAtUtc" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HisAccountLinks_Target_UserId",
                table: "HisAccountLinks",
                columns: new[] { "Target", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HisAccountLinks_UserId",
                table: "HisAccountLinks",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmrFilingPlaces");

            migrationBuilder.DropTable(
                name: "EmrSubmissions");

            migrationBuilder.DropTable(
                name: "HisAccountLinks");
        }
    }
}

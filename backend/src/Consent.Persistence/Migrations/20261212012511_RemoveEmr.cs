using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <summary>
    /// Quyết định 113: bỏ đồng bộ PDF lên EMR của HIS (hủy quyết định 101 và 111), thay bằng xuất PDF ra thư mục theo quy tắc đặt
    /// tên. Xóa bảng nơi lưu EMR theo mẫu phiếu và bảng trạng thái gửi EMR; phiếu, PDF đã ký và nhật ký giữ nguyên.
    /// </summary>
    public partial class RemoveEmr : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmrSubmissions");

            migrationBuilder.DropTable(
                name: "TemplateEmrMappings");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EmrSubmissions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AttachmentId = table.Column<string>(type: "varchar(36)", unicode: false, maxLength: 36, nullable: false),
                    DigitallySigned = table.Column<bool>(type: "bit", nullable: false),
                    Error = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    FileName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    FilePath = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    FormId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HisEmployeeId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    SentAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    SentByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SentPdfSha256 = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    StartedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    StartedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmrSubmissions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmrSubmissions_ConsentForms_FormId",
                        column: x => x.FormId,
                        principalTable: "ConsentForms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TemplateEmrMappings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentTypeCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    DocumentTypeId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    DocumentTypeName = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    FolderGroupName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    FolderId = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    FolderName = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    TemplateId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TemplateEmrMappings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TemplateEmrMappings_ConsentTemplates_TemplateId",
                        column: x => x.TemplateId,
                        principalTable: "ConsentTemplates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmrSubmissions_AttachmentId",
                table: "EmrSubmissions",
                column: "AttachmentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmrSubmissions_FormId",
                table: "EmrSubmissions",
                column: "FormId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TemplateEmrMappings_TemplateId",
                table: "TemplateEmrMappings",
                column: "TemplateId",
                unique: true);
        }
    }
}

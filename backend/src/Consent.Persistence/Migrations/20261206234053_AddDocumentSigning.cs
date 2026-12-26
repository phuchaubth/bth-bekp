using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDocumentSigning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DocRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Year = table.Column<int>(type: "int", nullable: false),
                    Number = table.Column<int>(type: "int", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false, collation: "Latin1_General_100_CI_AI"),
                    DocType = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Summary = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RequestedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RequestedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    DrafterUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DrafterName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Round = table.Column<int>(type: "int", nullable: false),
                    CurrentSignerUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AcceptedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    FirstSubmittedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    SubmittedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ApprovedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    IssuedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    IssuedNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true, collation: "Latin1_General_100_CI_AI"),
                    IssuedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    IssuedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IssuedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CancelledAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CancelledByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CancelReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DocRequests_Users_DrafterUserId",
                        column: x => x.DrafterUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DocRequests_Users_RequestedByUserId",
                        column: x => x.RequestedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DocEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Sequence = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Round = table.Column<int>(type: "int", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(3500)", maxLength: 3500, nullable: true),
                    ByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    AtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DocEvents_DocRequests_RequestId",
                        column: x => x.RequestId,
                        principalTable: "DocRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DocFiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Round = table.Column<int>(type: "int", nullable: false),
                    StepId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    FileName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    StorageKey = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    UploadedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UploadedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    UploadedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocFiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DocFiles_DocRequests_RequestId",
                        column: x => x.RequestId,
                        principalTable: "DocRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DocSteps",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Round = table.Column<int>(type: "int", nullable: false),
                    Order = table.Column<int>(type: "int", nullable: false),
                    SignerUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SignerName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SignerTitle = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ReceivedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    DecidedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Comment = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocSteps", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DocSteps_DocRequests_RequestId",
                        column: x => x.RequestId,
                        principalTable: "DocRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DocSteps_Users_SignerUserId",
                        column: x => x.SignerUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DocUploads",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    StepId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    FileName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    ChunkCount = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocUploads", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DocUploads_DocRequests_RequestId",
                        column: x => x.RequestId,
                        principalTable: "DocRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DocUploadChunks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UploadId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Index = table.Column<int>(type: "int", nullable: false),
                    Content = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocUploadChunks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DocUploadChunks_DocUploads_UploadId",
                        column: x => x.UploadId,
                        principalTable: "DocUploads",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DocEvents_RequestId_Sequence",
                table: "DocEvents",
                columns: new[] { "RequestId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DocFiles_RequestId_UploadedAtUtc",
                table: "DocFiles",
                columns: new[] { "RequestId", "UploadedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_DocRequests_CurrentSignerUserId",
                table: "DocRequests",
                column: "CurrentSignerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_DocRequests_DrafterUserId_Status",
                table: "DocRequests",
                columns: new[] { "DrafterUserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_DocRequests_RequestedByUserId",
                table: "DocRequests",
                column: "RequestedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_DocRequests_Status_CreatedAtUtc",
                table: "DocRequests",
                columns: new[] { "Status", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_DocRequests_Year_Number",
                table: "DocRequests",
                columns: new[] { "Year", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DocSteps_RequestId_Round_Order",
                table: "DocSteps",
                columns: new[] { "RequestId", "Round", "Order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DocSteps_SignerUserId",
                table: "DocSteps",
                column: "SignerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_DocUploadChunks_UploadId_Index",
                table: "DocUploadChunks",
                columns: new[] { "UploadId", "Index" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DocUploads_CreatedAtUtc",
                table: "DocUploads",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_DocUploads_RequestId",
                table: "DocUploads",
                column: "RequestId");

            migrationBuilder.CreateIndex(
                name: "IX_DocUploads_UserId",
                table: "DocUploads",
                column: "UserId");

            // Quyết định 93: vai trò đã có trên CSDL đang mang quyền dùng phòng họp (vai trò của nhân viên) được thêm quyền trình ký
            // văn bản; vai trò Trưởng khoa thêm quyền giao soạn (chỉ một lần, khi nâng cấp). CSDL mới chưa có vai trò nào: phần
            // khởi tạo tạo vai trò với quyền mặc định, đã gồm các quyền này.
            migrationBuilder.Sql(
                """
                INSERT INTO [RolePermissions] ([RoleId], [PermissionCode])
                SELECT DISTINCT m.[RoleId], 'documents.use'
                FROM [RolePermissions] m
                WHERE m.[PermissionCode] = 'meetings.use'
                  AND NOT EXISTS (SELECT 1 FROM [RolePermissions] p WHERE p.[RoleId] = m.[RoleId] AND p.[PermissionCode] = 'documents.use');

                INSERT INTO [RolePermissions] ([RoleId], [PermissionCode])
                SELECT r.[Id], 'documents.assign'
                FROM [Roles] r
                WHERE r.[Code] = 'DEPARTMENT_HEAD'
                  AND NOT EXISTS (SELECT 1 FROM [RolePermissions] p WHERE p.[RoleId] = r.[Id] AND p.[PermissionCode] = 'documents.assign');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM [RolePermissions] WHERE [PermissionCode] LIKE 'documents.%';");

            migrationBuilder.DropTable(
                name: "DocEvents");

            migrationBuilder.DropTable(
                name: "DocFiles");

            migrationBuilder.DropTable(
                name: "DocSteps");

            migrationBuilder.DropTable(
                name: "DocUploadChunks");

            migrationBuilder.DropTable(
                name: "DocUploads");

            migrationBuilder.DropTable(
                name: "DocRequests");
        }
    }
}

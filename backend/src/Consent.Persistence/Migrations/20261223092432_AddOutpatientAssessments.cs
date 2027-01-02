using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOutpatientAssessments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateSequence(
                name: "OutpatientAssessmentNumbers");

            migrationBuilder.CreateTable(
                name: "OutpatientAssessments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Number = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    PatientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DefinitionVersion = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    DataEncrypted = table.Column<string>(type: "varchar(max)", unicode: false, nullable: false),
                    PatientSnapshotEncrypted = table.Column<string>(type: "varchar(max)", unicode: false, nullable: true),
                    EncounterNo = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    EncounterReceivedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    EncounterPlace = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    EncounterReceivedBy = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    NoEncounterReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    InheritedFromId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CompletedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CompletedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CompletedByTitle = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    SignaturePngEncrypted = table.Column<string>(type: "varchar(max)", unicode: false, nullable: true),
                    ReopenedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReopenedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ReopenedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReopenReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutpatientAssessments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OutpatientAssessments_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutpatientAssessments_Patients_PatientId",
                        column: x => x.PatientId,
                        principalTable: "Patients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OutpatientAssessments_Users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OutpatientAssessments_CreatedAtUtc",
                table: "OutpatientAssessments",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_OutpatientAssessments_CreatedByUserId",
                table: "OutpatientAssessments",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_OutpatientAssessments_DepartmentId_CreatedAtUtc",
                table: "OutpatientAssessments",
                columns: new[] { "DepartmentId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_OutpatientAssessments_Number",
                table: "OutpatientAssessments",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OutpatientAssessments_PatientId_EncounterNo",
                table: "OutpatientAssessments",
                columns: new[] { "PatientId", "EncounterNo" },
                unique: true,
                filter: "[EncounterNo] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OutpatientAssessments_PatientId_Status_CompletedAtUtc",
                table: "OutpatientAssessments",
                columns: new[] { "PatientId", "Status", "CompletedAtUtc" });

            // Quyết định 137: vai trò đã có trên CSDL được thêm quyền của phân hệ (chỉ một lần, khi nâng cấp): Điều dưỡng lập và
            // xem phiếu nhận định; Bác sĩ, Trưởng khoa xem. CSDL mới chưa có vai trò nào: phần khởi tạo tạo vai trò với quyền
            // mặc định, đã gồm các quyền này. Vai trò bệnh viện tự tạo thì quản trị cấp quyền ở màn hình Vai trò.
            migrationBuilder.Sql(
                """
                INSERT INTO [RolePermissions] ([RoleId], [PermissionCode])
                SELECT r.[Id], 'assessments.record'
                FROM [Roles] r
                WHERE r.[Code] = 'NURSE'
                  AND NOT EXISTS (SELECT 1 FROM [RolePermissions] p WHERE p.[RoleId] = r.[Id] AND p.[PermissionCode] = 'assessments.record');

                INSERT INTO [RolePermissions] ([RoleId], [PermissionCode])
                SELECT r.[Id], 'assessments.read'
                FROM [Roles] r
                WHERE r.[Code] IN ('NURSE', 'DOCTOR', 'DEPARTMENT_HEAD')
                  AND NOT EXISTS (SELECT 1 FROM [RolePermissions] p WHERE p.[RoleId] = r.[Id] AND p.[PermissionCode] = 'assessments.read');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM [RolePermissions] WHERE [PermissionCode] LIKE 'assessments.%';");

            migrationBuilder.DropTable(
                name: "OutpatientAssessments");

            migrationBuilder.DropSequence(
                name: "OutpatientAssessmentNumbers");
        }
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDoctorAssessments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OutpatientAssessments_PatientId_EncounterNo",
                table: "OutpatientAssessments");

            // Phiếu đã có đều là phiếu điều dưỡng (quyết định 165).
            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "OutpatientAssessments",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Nurse");

            migrationBuilder.CreateIndex(
                name: "IX_OutpatientAssessments_PatientId_EncounterNo_Kind",
                table: "OutpatientAssessments",
                columns: new[] { "PatientId", "EncounterNo", "Kind" },
                unique: true,
                filter: "[EncounterNo] IS NOT NULL");

            // Vai trò hệ thống đã có trong CSDL không được seed lại quyền: cấp cho Bác sĩ, chạy lại không lỗi.
            migrationBuilder.Sql(
                """
                INSERT INTO [RolePermissions] ([RoleId], [PermissionCode])
                SELECT r.[Id], 'assessments.record_doctor'
                FROM [Roles] r
                WHERE r.[Code] = 'DOCTOR'
                  AND NOT EXISTS (SELECT 1 FROM [RolePermissions] p WHERE p.[RoleId] = r.[Id] AND p.[PermissionCode] = 'assessments.record_doctor');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Lượt đã có cả phiếu điều dưỡng và phiếu bác sĩ thì chỉ mục cũ không tạo lại được: lệnh dừng, không tự xóa phiếu nào.
            migrationBuilder.Sql("DELETE FROM [RolePermissions] WHERE [PermissionCode] = 'assessments.record_doctor';");

            migrationBuilder.DropIndex(
                name: "IX_OutpatientAssessments_PatientId_EncounterNo_Kind",
                table: "OutpatientAssessments");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "OutpatientAssessments");

            migrationBuilder.CreateIndex(
                name: "IX_OutpatientAssessments_PatientId_EncounterNo",
                table: "OutpatientAssessments",
                columns: new[] { "PatientId", "EncounterNo" },
                unique: true,
                filter: "[EncounterNo] IS NOT NULL");
        }
    }
}

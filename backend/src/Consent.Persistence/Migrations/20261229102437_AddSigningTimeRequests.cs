using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSigningTimeRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ApprovedSigningAtUtc",
                table: "OutpatientAssessments",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ApprovedAtUtc",
                table: "ConsentSignatures",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SigningTimeRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Subject = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubjectNumber = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    SubjectTitle = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    StepKey = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: true),
                    StepLabel = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    RequestedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ProposedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    EarliestAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    DepartmentDecidedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DepartmentDecidedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    DepartmentDecidedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    PlanningDecidedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PlanningDecidedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    PlanningDecidedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RejectReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ClosedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UsedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SigningTimeRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SigningTimeRequests_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SigningTimeRequests_Users_RequestedByUserId",
                        column: x => x.RequestedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SigningTimeRequests_DepartmentId_RequestedAtUtc",
                table: "SigningTimeRequests",
                columns: new[] { "DepartmentId", "RequestedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SigningTimeRequests_RequestedByUserId",
                table: "SigningTimeRequests",
                column: "RequestedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_SigningTimeRequests_SubjectId",
                table: "SigningTimeRequests",
                column: "SubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_SigningTimeRequests_SubjectId_RequestedByUserId",
                table: "SigningTimeRequests",
                columns: new[] { "SubjectId", "RequestedByUserId" },
                unique: true,
                filter: "[Status] IN ('PendingDepartment', 'PendingPlanning', 'Approved')");

            // Vai trò hệ thống đã có trong CSDL không được seed lại quyền: cấp cho Trưởng khoa, Phòng KHTH (lịch trực); chạy lại không lỗi.
            migrationBuilder.Sql(
                """
                INSERT INTO [RolePermissions] ([RoleId], [PermissionCode])
                SELECT r.[Id], g.[PermissionCode]
                FROM [Roles] r
                JOIN (VALUES ('DEPARTMENT_HEAD', 'signingtime.approve_department'), ('DUTY_OFFICE', 'signingtime.approve_planning'))
                    AS g([RoleCode], [PermissionCode]) ON g.[RoleCode] = r.[Code]
                WHERE NOT EXISTS (
                    SELECT 1 FROM [RolePermissions] p WHERE p.[RoleId] = r.[Id] AND p.[PermissionCode] = g.[PermissionCode]);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "DELETE FROM [RolePermissions] WHERE [PermissionCode] IN ('signingtime.approve_department', 'signingtime.approve_planning');");

            migrationBuilder.DropTable(
                name: "SigningTimeRequests");

            migrationBuilder.DropColumn(
                name: "ApprovedSigningAtUtc",
                table: "OutpatientAssessments");

            migrationBuilder.DropColumn(
                name: "ApprovedAtUtc",
                table: "ConsentSignatures");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddIncomeBonus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "BonusGroupId",
                table: "EmployeeProfiles",
                type: "uniqueidentifier",
                nullable: true);

            // Hồ sơ đã có: mức hưởng thu nhập tăng thêm mặc định 1 (như hồ sơ mới tạo).
            migrationBuilder.AddColumn<decimal>(
                name: "BonusRate",
                table: "EmployeeProfiles",
                type: "decimal(3,2)",
                precision: 3,
                scale: 2,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<string>(
                name: "FinanceCode",
                table: "EmployeeProfiles",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "TerminationDate",
                table: "EmployeeProfiles",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "FullPeriodBonusRate",
                table: "AttendanceSymbols",
                type: "decimal(3,2)",
                precision: 3,
                scale: 2,
                nullable: true);

            // Mức hưởng khi nghỉ cả kỳ mặc định (AttendanceSymbol.Defaults): đi học không làm việc H1, thai sản TS, dưỡng sức DS là 0,5 (50%),
            // chỉ khi ký hiệu mặc định còn thuộc nhóm không tính thu nhập tăng thêm. Cột vừa thêm ở trên: bọc EXEC (MigrationSql).
            migrationBuilder.Sql(MigrationSql.Exec("""
                UPDATE dbo.AttendanceSymbols SET FullPeriodBonusRate = 0.50
                WHERE Id IN ('01938a00-0000-7000-8000-000000000015', '01938a00-0000-7000-8000-000000000031', '01938a00-0000-7000-8000-000000000032')
                    AND Category IN ('StudyNoWork', 'UnpaidLeave', 'SocialInsurance');
                """));

            migrationBuilder.CreateTable(
                name: "BonusGroups",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Page = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BonusGroups", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "BonusSheets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Year = table.Column<int>(type: "int", nullable: false),
                    Month = table.Column<int>(type: "int", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreatedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    BuiltByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    BuiltAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    LockedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    LockedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UnlockedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    UnlockedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UnlockReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BonusSheets", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "BonusGroupDepartments",
                columns: table => new
                {
                    GroupId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BonusGroupDepartments", x => new { x.GroupId, x.DepartmentId });
                    table.ForeignKey(
                        name: "FK_BonusGroupDepartments_BonusGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "BonusGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "BonusSheetRows",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SheetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    FullName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    EmployeeCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    FinanceCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    GroupId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    GroupName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Page = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    GroupOrder = table.Column<int>(type: "int", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    AutoRate = table.Column<decimal>(type: "decimal(3,2)", precision: 3, scale: 2, nullable: false),
                    Rate = table.Column<decimal>(type: "decimal(3,2)", precision: 3, scale: 2, nullable: false),
                    RateNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    AutoExcludedDays = table.Column<decimal>(type: "decimal(4,1)", precision: 4, scale: 1, nullable: false),
                    ExcludedDays = table.Column<decimal>(type: "decimal(4,1)", precision: 4, scale: 1, nullable: false),
                    ExcludedReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    AutoNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    NoteEdited = table.Column<bool>(type: "bit", nullable: false),
                    FullPeriod = table.Column<bool>(type: "bit", nullable: false),
                    HiredOn = table.Column<DateOnly>(type: "date", nullable: true),
                    LeftOn = table.Column<DateOnly>(type: "date", nullable: true),
                    EditedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    EditedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BonusSheetRows", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BonusSheetRows_BonusSheets_SheetId",
                        column: x => x.SheetId,
                        principalTable: "BonusSheets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_BonusSheetRows_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeProfiles_BonusGroupId",
                table: "EmployeeProfiles",
                column: "BonusGroupId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeProfiles_FinanceCode",
                table: "EmployeeProfiles",
                column: "FinanceCode",
                unique: true,
                filter: "[FinanceCode] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_BonusGroupDepartments_DepartmentId",
                table: "BonusGroupDepartments",
                column: "DepartmentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BonusSheetRows_SheetId_UserId",
                table: "BonusSheetRows",
                columns: new[] { "SheetId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BonusSheetRows_UserId",
                table: "BonusSheetRows",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_BonusSheets_Year_Month",
                table: "BonusSheets",
                columns: new[] { "Year", "Month" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeProfiles_BonusGroups_BonusGroupId",
                table: "EmployeeProfiles",
                column: "BonusGroupId",
                principalTable: "BonusGroups",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeProfiles_BonusGroups_BonusGroupId",
                table: "EmployeeProfiles");

            migrationBuilder.DropTable(
                name: "BonusGroupDepartments");

            migrationBuilder.DropTable(
                name: "BonusSheetRows");

            migrationBuilder.DropTable(
                name: "BonusGroups");

            migrationBuilder.DropTable(
                name: "BonusSheets");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeProfiles_BonusGroupId",
                table: "EmployeeProfiles");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeProfiles_FinanceCode",
                table: "EmployeeProfiles");

            migrationBuilder.DropColumn(
                name: "BonusGroupId",
                table: "EmployeeProfiles");

            migrationBuilder.DropColumn(
                name: "BonusRate",
                table: "EmployeeProfiles");

            migrationBuilder.DropColumn(
                name: "FinanceCode",
                table: "EmployeeProfiles");

            migrationBuilder.DropColumn(
                name: "TerminationDate",
                table: "EmployeeProfiles");

            migrationBuilder.DropColumn(
                name: "FullPeriodBonusRate",
                table: "AttendanceSymbols");
        }
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAttendance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AttendanceConfirmations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Codes = table.Column<string>(type: "nvarchar(21)", maxLength: 21, nullable: false),
                    Deadline = table.Column<DateOnly>(type: "date", nullable: false),
                    Late = table.Column<bool>(type: "bit", nullable: false),
                    ConfirmedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceConfirmations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AttendanceConfirmations_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AttendanceCorrections",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Part = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CurrentCodes = table.Column<string>(type: "nvarchar(21)", maxLength: 21, nullable: false),
                    RequestedCode = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    DecidedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DecidedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    DecisionNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    DecidedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceCorrections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AttendanceCorrections_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AttendanceHolidays",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceHolidays", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AttendanceSheets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Year = table.Column<int>(type: "int", nullable: false),
                    Month = table.Column<int>(type: "int", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    SubmittedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubmittedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    SubmittedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ApprovedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ApprovedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ApprovedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReturnedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ReturnedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReturnReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    LockedGrid = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceSheets", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AttendanceSymbols",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Category = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Hazard = table.Column<bool>(type: "bit", nullable: false),
                    Family = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true, collation: "Latin1_General_100_CI_AS"),
                    DayKind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceSymbols", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AttendanceMarks",
                columns: table => new
                {
                    SheetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Half = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Code = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true, collation: "Latin1_General_100_CI_AS"),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceMarks", x => new { x.SheetId, x.UserId, x.Date, x.Half });
                    table.ForeignKey(
                        name: "FK_AttendanceMarks_AttendanceSheets_SheetId",
                        column: x => x.SheetId,
                        principalTable: "AttendanceSheets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AttendanceMarks_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AttendanceSheetMembers",
                columns: table => new
                {
                    SheetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    Excluded = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceSheetMembers", x => new { x.SheetId, x.UserId });
                    table.ForeignKey(
                        name: "FK_AttendanceSheetMembers_AttendanceSheets_SheetId",
                        column: x => x.SheetId,
                        principalTable: "AttendanceSheets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AttendanceSheetMembers_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceConfirmations_UserId_Date",
                table: "AttendanceConfirmations",
                columns: new[] { "UserId", "Date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceCorrections_DepartmentId_Status",
                table: "AttendanceCorrections",
                columns: new[] { "DepartmentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceCorrections_UserId_Date",
                table: "AttendanceCorrections",
                columns: new[] { "UserId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceHolidays_Date",
                table: "AttendanceHolidays",
                column: "Date",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceMarks_UserId_Date",
                table: "AttendanceMarks",
                columns: new[] { "UserId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceSheetMembers_UserId",
                table: "AttendanceSheetMembers",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceSheets_DepartmentId_Year_Month",
                table: "AttendanceSheets",
                columns: new[] { "DepartmentId", "Year", "Month" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceSheets_Year_Month_Status",
                table: "AttendanceSheets",
                columns: new[] { "Year", "Month", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceSymbols_Code",
                table: "AttendanceSymbols",
                column: "Code",
                unique: true);

            // Danh mục ký hiệu mặc định theo bảng ký hiệu bệnh viện (AttendanceSymbol.Defaults, cùng mã, tên, nhóm cột tổng, thứ tự; test
            // tích hợp so khớp). Phòng TCCB sửa tên, ngưng dùng hoặc thêm ký hiệu ở trang danh mục; ghi cố định để migration không đổi
            // theo mã nguồn sau này.
            migrationBuilder.InsertData(
                table: "AttendanceSymbols",
                columns: new[] { "Id", "Code", "Name", "Category", "Hazard", "Family", "DayKind", "SortOrder", "IsActive", "CreatedAtUtc", "UpdatedAtUtc" },
                values: new object[,]
                {
                    { new Guid("01938a00-0000-7000-8000-000000000001"), "N", "Trực ca 1: 12g/12g ngày thường", "DutyShift", false, "N", "Weekday", 10, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000002"), "N1", "Trực ca 1: 12g/12g ngày cuối tuần", "DutyShift", false, "N", "Weekend", 20, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000003"), "N2", "Trực ca 1: 12g/12g ngày lễ", "DutyShift", false, "N", "Holiday", 30, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000004"), "Đ", "Trực ca 2: 12g/12g ngày thường", "DutyShift", false, "Đ", "Weekday", 40, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000005"), "Đ1", "Trực ca 2: 12g/12g ngày cuối tuần", "DutyShift", false, "Đ", "Weekend", 50, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000006"), "Đ2", "Trực ca 2: 12g/12g ngày lễ", "DutyShift", false, "Đ", "Holiday", 60, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000007"), "T", "Trực 24g/24g ngày thường", "Duty24", false, "T", "Weekday", 70, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000008"), "T1", "Trực 24g/24g ngày cuối tuần", "Duty24", false, "T", "Weekend", 80, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000009"), "T2", "Trực 24g/24g ngày lễ", "Duty24", false, "T", "Holiday", 90, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000010"), "HC", "Trực hành chánh thứ 7, Chủ nhật", "DutyShift", false, "HC", "Weekend", 100, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000011"), "HC1", "Trực hành chánh ngày lễ", "DutyShift", false, "HC", "Holiday", 110, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000012"), "T16", "Trực từ 16g hôm nay (ngày chấm công) đến 08g00 hôm sau", "DutyShift", false, null, "Any", 120, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000013"), "X", "Đi làm hành chính ngày thường", "TimeWork", false, null, "Any", 130, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000014"), "H", "Đi học có tham gia công tác", "PaidOther", false, null, "Any", 140, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000015"), "H1", "Đi học KHÔNG tham gia công tác", "StudyNoWork", false, null, "Any", 150, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000016"), "ĐH", "Làm việc có độc hại (không thường xuyên)", "TimeWork", true, null, "Any", 160, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000017"), "CK", "Chuyển khoa", "NotCounted", false, null, "Any", 170, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000018"), "B", "Nghỉ bù trực 24/24", "CompensatoryRest", false, null, "Any", 180, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000019"), "B1", "Nghỉ bù trực 12/24", "CompensatoryRest", false, null, "Any", 190, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000020"), "BL", "Nghỉ bù trực bù lễ", "CompensatoryRest", false, null, "Any", 200, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000021"), "L", "Nghỉ lễ", "PaidOther", false, null, "Any", 210, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000022"), "CT", "Đi công tác", "PaidOther", false, null, "Any", 220, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000023"), "HN", "Hội nghị", "PaidOther", false, null, "Any", 230, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000024"), "P", "Phép năm", "PaidPersonalLeave", false, null, "Any", 240, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000025"), "Pdd", "Phép đi đường", "PaidPersonalLeave", false, null, "Any", 250, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000026"), "Pc", "Phép cưới (bản thân cưới, con cưới)", "PaidPersonalLeave", false, null, "Any", 260, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000027"), "Ptg", "Phép tang (tứ thân phụ mẫu, vợ chồng hoặc con mất)", "PaidPersonalLeave", false, null, "Any", 270, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000028"), "NKL", "Nghỉ không hưởng lương", "UnpaidLeave", false, null, "Any", 280, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000029"), "O", "Nghỉ ốm hưởng BHXH (bản thân ốm)", "SocialInsurance", false, null, "Any", 290, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000030"), "CO", "Nghỉ ốm hưởng BHXH (con ốm, ...)", "SocialInsurance", false, null, "Any", 300, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000031"), "TS", "Nghỉ thai sản hưởng BHXH", "SocialInsurance", false, null, "Any", 310, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000032"), "DS", "Nghỉ dưỡng sức hưởng BHXH", "SocialInsurance", false, null, "Any", 320, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                    { new Guid("01938a00-0000-7000-8000-000000000033"), "KT", "Khám thai", "SocialInsurance", false, null, "Any", 330, true, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero) },
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AttendanceConfirmations");

            migrationBuilder.DropTable(
                name: "AttendanceCorrections");

            migrationBuilder.DropTable(
                name: "AttendanceHolidays");

            migrationBuilder.DropTable(
                name: "AttendanceMarks");

            migrationBuilder.DropTable(
                name: "AttendanceSheetMembers");

            migrationBuilder.DropTable(
                name: "AttendanceSymbols");

            migrationBuilder.DropTable(
                name: "AttendanceSheets");
        }
    }
}

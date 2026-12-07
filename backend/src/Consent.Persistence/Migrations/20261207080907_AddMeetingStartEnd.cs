using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMeetingStartEnd : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EndedAtUtc",
                table: "Meetings",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EndedByName",
                table: "Meetings",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RescheduleNote",
                table: "Meetings",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RescheduledAtUtc",
                table: "Meetings",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RescheduledByName",
                table: "Meetings",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "StartedAtUtc",
                table: "Meetings",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StartedByName",
                table: "Meetings",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            // Quyết định 95: đi trễ tính từ lúc bấm Bắt đầu. Cuộc họp đã đến giờ trước khi cài bản này coi như bắt đầu đúng giờ hẹn để số
            // phút đi trễ đã ghi (danh sách, biên bản, file Excel) không đổi. Bọc EXEC vì cột vừa thêm ở trên (MigrationSql).
            migrationBuilder.Sql(MigrationSql.Exec("""
                UPDATE dbo.Meetings SET StartedAtUtc = StartsAtUtc
                WHERE StartedAtUtc IS NULL AND Status <> 'Cancelled' AND StartsAtUtc <= SYSDATETIMEOFFSET();
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EndedAtUtc",
                table: "Meetings");

            migrationBuilder.DropColumn(
                name: "EndedByName",
                table: "Meetings");

            migrationBuilder.DropColumn(
                name: "RescheduleNote",
                table: "Meetings");

            migrationBuilder.DropColumn(
                name: "RescheduledAtUtc",
                table: "Meetings");

            migrationBuilder.DropColumn(
                name: "RescheduledByName",
                table: "Meetings");

            migrationBuilder.DropColumn(
                name: "StartedAtUtc",
                table: "Meetings");

            migrationBuilder.DropColumn(
                name: "StartedByName",
                table: "Meetings");
        }
    }
}

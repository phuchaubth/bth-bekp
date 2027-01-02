using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMeetingCheckIn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "LateAfterMinutes",
                table: "Meetings",
                type: "int",
                nullable: false,
                defaultValue: 10);

            migrationBuilder.AddColumn<Guid>(
                name: "ScreenUserId",
                table: "MeetingRooms",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Attendance",
                table: "MeetingInvitees",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "NotChecked");

            migrationBuilder.AddColumn<string>(
                name: "AttendanceByName",
                table: "MeetingInvitees",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AttendanceNote",
                table: "MeetingInvitees",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AttendanceUpdatedAtUtc",
                table: "MeetingInvitees",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CheckInMethod",
                table: "MeetingInvitees",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CheckedInAtUtc",
                table: "MeetingInvitees",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_MeetingRooms_ScreenUserId",
                table: "MeetingRooms",
                column: "ScreenUserId",
                unique: true,
                filter: "[ScreenUserId] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_MeetingRooms_Users_ScreenUserId",
                table: "MeetingRooms",
                column: "ScreenUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_MeetingRooms_Users_ScreenUserId",
                table: "MeetingRooms");

            migrationBuilder.DropIndex(
                name: "IX_MeetingRooms_ScreenUserId",
                table: "MeetingRooms");

            migrationBuilder.DropColumn(
                name: "LateAfterMinutes",
                table: "Meetings");

            migrationBuilder.DropColumn(
                name: "ScreenUserId",
                table: "MeetingRooms");

            migrationBuilder.DropColumn(
                name: "Attendance",
                table: "MeetingInvitees");

            migrationBuilder.DropColumn(
                name: "AttendanceByName",
                table: "MeetingInvitees");

            migrationBuilder.DropColumn(
                name: "AttendanceNote",
                table: "MeetingInvitees");

            migrationBuilder.DropColumn(
                name: "AttendanceUpdatedAtUtc",
                table: "MeetingInvitees");

            migrationBuilder.DropColumn(
                name: "CheckInMethod",
                table: "MeetingInvitees");

            migrationBuilder.DropColumn(
                name: "CheckedInAtUtc",
                table: "MeetingInvitees");
        }
    }
}

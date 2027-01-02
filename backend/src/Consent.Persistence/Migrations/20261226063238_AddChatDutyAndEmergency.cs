using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddChatDutyAndEmergency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EscalatedAtUtc",
                table: "ChatMessages",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EscalatedFromId",
                table: "ChatMessages",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "EscalationStep",
                table: "ChatMessages",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "IsEmergency",
                table: "ChatConversations",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "ChatEmergencyTeams",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChatEmergencyTeams", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ChatEmergencyTeamMembers",
                columns: table => new
                {
                    TeamId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChatEmergencyTeamMembers", x => new { x.TeamId, x.UserId });
                    table.ForeignKey(
                        name: "FK_ChatEmergencyTeamMembers_ChatEmergencyTeams_TeamId",
                        column: x => x.TeamId,
                        principalTable: "ChatEmergencyTeams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ChatMessages_EscalatedFromId",
                table: "ChatMessages",
                column: "EscalatedFromId",
                filter: "[EscalatedFromId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ChatEmergencyTeamMembers");

            migrationBuilder.DropTable(
                name: "ChatEmergencyTeams");

            migrationBuilder.DropIndex(
                name: "IX_ChatMessages_EscalatedFromId",
                table: "ChatMessages");

            migrationBuilder.DropColumn(
                name: "EscalatedAtUtc",
                table: "ChatMessages");

            migrationBuilder.DropColumn(
                name: "EscalatedFromId",
                table: "ChatMessages");

            migrationBuilder.DropColumn(
                name: "EscalationStep",
                table: "ChatMessages");

            migrationBuilder.DropColumn(
                name: "IsEmergency",
                table: "ChatConversations");
        }
    }
}

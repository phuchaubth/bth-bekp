using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCriticalChatAlerts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CriticalNotificationId",
                table: "ChatMessages",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CriticalEscalations",
                columns: table => new
                {
                    NotificationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Step = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    AtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Recipients = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    RemindedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CriticalEscalations", x => new { x.NotificationId, x.Step });
                    table.ForeignKey(
                        name: "FK_CriticalEscalations_CriticalNotifications_NotificationId",
                        column: x => x.NotificationId,
                        principalTable: "CriticalNotifications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ChatMessages_CriticalNotificationId",
                table: "ChatMessages",
                column: "CriticalNotificationId",
                filter: "[CriticalNotificationId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CriticalEscalations");

            migrationBuilder.DropIndex(
                name: "IX_ChatMessages_CriticalNotificationId",
                table: "ChatMessages");

            migrationBuilder.DropColumn(
                name: "CriticalNotificationId",
                table: "ChatMessages");
        }
    }
}

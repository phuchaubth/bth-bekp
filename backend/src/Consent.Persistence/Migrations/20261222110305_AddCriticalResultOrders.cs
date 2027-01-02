using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCriticalResultOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ActionNote",
                table: "CriticalResults",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DoctorReceivedAtUtc",
                table: "CriticalResults",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DoctorReceivedByName",
                table: "CriticalResults",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DoctorReceivedByUserId",
                table: "CriticalResults",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NoOrderReason",
                table: "CriticalResults",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CriticalResultOrders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ResultId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Sequence = table.Column<int>(type: "int", nullable: false),
                    HisOrderId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    OrderedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Content = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    OrderedBy = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CriticalResultOrders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CriticalResultOrders_CriticalResults_ResultId",
                        column: x => x.ResultId,
                        principalTable: "CriticalResults",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CriticalResultOrders_ResultId_Sequence",
                table: "CriticalResultOrders",
                columns: new[] { "ResultId", "Sequence" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CriticalResultOrders");

            migrationBuilder.DropColumn(
                name: "ActionNote",
                table: "CriticalResults");

            migrationBuilder.DropColumn(
                name: "DoctorReceivedAtUtc",
                table: "CriticalResults");

            migrationBuilder.DropColumn(
                name: "DoctorReceivedByName",
                table: "CriticalResults");

            migrationBuilder.DropColumn(
                name: "DoctorReceivedByUserId",
                table: "CriticalResults");

            migrationBuilder.DropColumn(
                name: "NoOrderReason",
                table: "CriticalResults");
        }
    }
}

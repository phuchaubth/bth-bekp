using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCriticalResultItems : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CriticalResultItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ResultId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Sequence = table.Column<int>(type: "int", nullable: false),
                    TestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TestName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    TestAdultRange = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    TestChildRange = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    TextResult = table.Column<bool>(type: "bit", nullable: false),
                    Value = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Unit = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CriticalResultItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CriticalResultItems_CriticalResults_ResultId",
                        column: x => x.ResultId,
                        principalTable: "CriticalResults",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CriticalResultItems_CriticalTests_TestId",
                        column: x => x.TestId,
                        principalTable: "CriticalTests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CriticalResultItems_ResultId_Sequence",
                table: "CriticalResultItems",
                columns: new[] { "ResultId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CriticalResultItems_TestId",
                table: "CriticalResultItems",
                column: "TestId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CriticalResultItems");
        }
    }
}

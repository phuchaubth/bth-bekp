using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ScopeQcLotsToDepartments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_QcLots_Kind_LotNumber_Level",
                table: "QcLots");

            migrationBuilder.AddColumn<Guid>(
                name: "DepartmentId",
                table: "QcLots",
                type: "uniqueidentifier",
                nullable: true);

            // Quyết định 138: lô dùng chung cũ về các khoa đã dùng lô. Khoa có kết quả gần nhất nhận lô cũ; mỗi khoa khác đã dùng nhận
            // một bản sao (cùng số lô, hạn dùng, ngưỡng) và kết quả của khoa trỏ sang bản sao, để khoa ghi tiếp không gián đoạn. Số
            // lô, hạn dùng, ngưỡng đã chép trong kết quả không đổi. Lô chưa khoa nào dùng: để trống, Khoa HSH gán khoa.
            migrationBuilder.Sql(MigrationSql.Exec(
                """
                DECLARE @map TABLE (LotId uniqueidentifier, DepartmentId uniqueidentifier, NewLotId uniqueidentifier, Position int);

                INSERT INTO @map (LotId, DepartmentId, NewLotId, Position)
                SELECT u.LotId, u.DepartmentId, NEWID(), ROW_NUMBER() OVER (PARTITION BY u.LotId ORDER BY u.LastRun DESC, u.DepartmentId)
                FROM (
                    SELECT l.LotId, b.DepartmentId, MAX(r.RunDate) AS LastRun
                    FROM dbo.QcRuns r
                    JOIN dbo.QcBooks b ON b.Id = r.BookId
                    CROSS APPLY (VALUES (r.StripLotId), (r.Control1LotId), (r.Control2LotId)) l (LotId)
                    GROUP BY l.LotId, b.DepartmentId) u;

                UPDATE l SET DepartmentId = m.DepartmentId
                FROM dbo.QcLots l JOIN @map m ON m.LotId = l.Id AND m.Position = 1;

                INSERT INTO dbo.QcLots (Id, DepartmentId, Kind, ProductName, LotNumber, ExpiryDate, Level, RangeLow, RangeHigh, Unit, IsActive, CreatedAtUtc)
                SELECT m.NewLotId, m.DepartmentId, l.Kind, l.ProductName, l.LotNumber, l.ExpiryDate, l.Level, l.RangeLow, l.RangeHigh, l.Unit, l.IsActive, l.CreatedAtUtc
                FROM @map m JOIN dbo.QcLots l ON l.Id = m.LotId
                WHERE m.Position > 1;

                UPDATE r SET
                    StripLotId = COALESCE(s.NewLotId, r.StripLotId),
                    Control1LotId = COALESCE(c1.NewLotId, r.Control1LotId),
                    Control2LotId = COALESCE(c2.NewLotId, r.Control2LotId)
                FROM dbo.QcRuns r
                JOIN dbo.QcBooks b ON b.Id = r.BookId
                LEFT JOIN @map s ON s.LotId = r.StripLotId AND s.DepartmentId = b.DepartmentId AND s.Position > 1
                LEFT JOIN @map c1 ON c1.LotId = r.Control1LotId AND c1.DepartmentId = b.DepartmentId AND c1.Position > 1
                LEFT JOIN @map c2 ON c2.LotId = r.Control2LotId AND c2.DepartmentId = b.DepartmentId AND c2.Position > 1
                WHERE s.LotId IS NOT NULL OR c1.LotId IS NOT NULL OR c2.LotId IS NOT NULL;
                """));

            migrationBuilder.CreateIndex(
                name: "IX_QcLots_DepartmentId_Kind_LotNumber_Level",
                table: "QcLots",
                columns: new[] { "DepartmentId", "Kind", "LotNumber", "Level" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_QcLots_Departments_DepartmentId",
                table: "QcLots",
                column: "DepartmentId",
                principalTable: "Departments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_QcLots_Departments_DepartmentId",
                table: "QcLots");

            migrationBuilder.DropIndex(
                name: "IX_QcLots_DepartmentId_Kind_LotNumber_Level",
                table: "QcLots");

            // Gộp các lô cùng loại, số lô, mức của nhiều khoa về một lô để dựng lại chỉ mục cũ.
            migrationBuilder.Sql(MigrationSql.Exec(
                """
                DECLARE @map TABLE (LotId uniqueidentifier PRIMARY KEY, KeepId uniqueidentifier);

                INSERT INTO @map (LotId, KeepId)
                SELECT Id, FIRST_VALUE(Id) OVER (PARTITION BY Kind, LotNumber, Level ORDER BY CreatedAtUtc, Id) FROM dbo.QcLots;

                UPDATE r SET StripLotId = s.KeepId, Control1LotId = c1.KeepId, Control2LotId = c2.KeepId
                FROM dbo.QcRuns r
                JOIN @map s ON s.LotId = r.StripLotId
                JOIN @map c1 ON c1.LotId = r.Control1LotId
                JOIN @map c2 ON c2.LotId = r.Control2LotId;

                DELETE l FROM dbo.QcLots l JOIN @map m ON m.LotId = l.Id WHERE m.KeepId <> m.LotId;
                """));

            migrationBuilder.DropColumn(
                name: "DepartmentId",
                table: "QcLots");

            migrationBuilder.CreateIndex(
                name: "IX_QcLots_Kind_LotNumber_Level",
                table: "QcLots",
                columns: new[] { "Kind", "LotNumber", "Level" },
                unique: true);
        }
    }
}

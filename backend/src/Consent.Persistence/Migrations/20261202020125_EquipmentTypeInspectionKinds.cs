using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <summary>
    /// Quyết định 82: loại thiết bị ghi các lịch kiểm định, bảo hiểm cần theo dõi (tên loại lịch cách nhau dấu phẩy); chỉ lập được lịch
    /// loại đã ghi. Loại thiết bị đã có lịch loại nào (ở bất kỳ thiết bị nào, cả lịch tạm ngưng) thì ghi sẵn loại đó để các lịch đang
    /// có và việc lập lịch như trước không bị chặn; loại chưa có lịch nào thì để trống, phòng quản lý thiết bị đánh dấu ở danh mục.
    /// </summary>
    public partial class EquipmentTypeInspectionKinds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "InspectionKinds",
                table: "EquipmentTypes",
                type: "varchar(200)",
                unicode: false,
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            // Cột vừa thêm ở trên: bọc EXEC để script SQL idempotent của gói cài biên dịch được trên CSDL chưa có cột (MigrationSql).
            migrationBuilder.Sql(MigrationSql.Exec("""
                UPDATE t SET t.InspectionKinds = k.Kinds
                FROM dbo.EquipmentTypes AS t
                CROSS APPLY (
                    SELECT STRING_AGG(x.Kind, ',') WITHIN GROUP (ORDER BY x.SortOrder) AS Kinds
                    FROM (
                        SELECT DISTINCT s.Kind,
                            CASE s.Kind
                                WHEN 'Verification' THEN 0
                                WHEN 'Calibration' THEN 1
                                WHEN 'RadiationSafety' THEN 2
                                WHEN 'CompulsoryInsurance' THEN 3
                                WHEN 'VoluntaryInsurance' THEN 4
                                ELSE 9
                            END AS SortOrder
                        FROM dbo.EquipmentInspectionSchedules AS s
                        INNER JOIN dbo.EquipmentAssets AS a ON a.Id = s.AssetId
                        WHERE a.TypeId = t.Id
                    ) AS x
                ) AS k
                WHERE k.Kinds IS NOT NULL;
                """));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "InspectionKinds",
                table: "EquipmentTypes");
        }
    }
}

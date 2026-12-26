using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Consent.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEquipmentGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Quyết định 74: phân hệ quản lý cả thiết bị y tế; loại thiết bị có từ trước là thiết bị CNTT.
            migrationBuilder.AddColumn<string>(
                name: "Group",
                table: "EquipmentTypes",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "It");

            // Tên vai trò lãnh đạo theo phân hệ mới; quản trị đã tự đổi tên thì giữ nguyên.
            migrationBuilder.Sql(
                "UPDATE dbo.Roles SET Name = N'Lãnh đạo (trang thiết bị)' WHERE Code = N'EQUIPMENT_DIRECTOR' AND Name = N'Lãnh đạo (thiết bị CNTT)';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "UPDATE dbo.Roles SET Name = N'Lãnh đạo (thiết bị CNTT)' WHERE Code = N'EQUIPMENT_DIRECTOR' AND Name = N'Lãnh đạo (trang thiết bị)';");

            migrationBuilder.DropColumn(
                name: "Group",
                table: "EquipmentTypes");
        }
    }
}

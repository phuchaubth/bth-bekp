using System.Globalization;
using System.Net;
using System.Text.Json;
using Consent.Api.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;

namespace Consent.Api.IntegrationTests;

/// <summary>
/// Hao mòn tài sản cố định (quyết định 91) qua API với SQL Server thật: bộ quy định mặc định Thông tư 141/2025/TT-BTC có sẵn danh mục,
/// Phòng TCKT nhập số dư đầu kỳ, tính hao mòn năm, chốt, mở chốt có lý do, xóa kỳ chưa chốt; phòng quản lý thiết bị chỉ xem, khoa
/// không xem được; năm đã chốt khóa nguyên giá và thay đổi nguyên giá; số liệu lưu đúng đến đồng; có nhật ký hệ thống. Dữ liệu demo
/// giả lập.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class EquipmentDepreciationApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private const string Base = "/api/v1/equipment";
    private readonly DatabaseApiFactory _factory = new(sql);
    private HttpClient _client = null!;

    public Task InitializeAsync()
    {
        _client = _factory.CreateHttpsClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private static string Text(FormattableString value) => FormattableString.Invariant(value);

    [Fact]
    public async Task FinanceComputesClosesReopens_ManagersOnlyView_ClosedYearLocksCost()
    {
        var finance = (await _client.LoginAsync("tckt.demo", TestSettings.DemoPassword)).AccessToken!;
        var it = (await _client.LoginAsync("cntt.demo", TestSettings.DemoPassword)).AccessToken!;
        var nurse = (await _client.LoginAsync("dieuduong.demo", TestSettings.DemoPassword)).AccessToken!;
        var year = DateTime.UtcNow.AddHours(7).Year;

        // Bộ quy định mặc định với danh mục Phụ lục I; loại thiết bị demo đã gắn loại tài sản.
        var (_, regulations) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/regulations", finance);
        var regulation = Assert.Single(regulations.EnumerateArray());
        Assert.Equal(
            ("Thông tư 141/2025/TT-BTC", 2026, 10_000_000m, 17, false),
            (regulation.GetProperty("name").GetString(), regulation.GetProperty("appliesFromYear").GetInt32(), regulation.GetProperty("minCost").GetDecimal(),
                regulation.GetProperty("categoryCount").GetInt32(), regulation.GetProperty("locked").GetBoolean()));
        var regulationId = regulation.GetProperty("id").GetString();
        var (_, detail) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/regulations/{regulationId}", it);
        Assert.False(detail.GetProperty("canManage").GetBoolean());
        Assert.Equal(5, detail.GetProperty("mappings").EnumerateArray().Count(m => m.GetProperty("categoryId").ValueKind == JsonValueKind.String));
        var office = detail.GetProperty("categories").EnumerateArray().Single(c => c.GetProperty("code").GetString() == "MM3");
        Assert.Equal((7, 14.29m), (office.GetProperty("lifeYears").GetInt32(), office.GetProperty("ratePercent").GetDecimal()));

        // Chưa tính: số ước tính. 3 tài sản từ 10 triệu (thiếu số dư đầu kỳ), 3 công cụ dụng cụ dưới 10 triệu.
        var (_, estimate) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/years/{year}", it);
        Assert.Equal(
            (true, 3, 3, 3, false),
            (estimate.GetProperty("estimated").GetBoolean(), estimate.GetProperty("total").GetProperty("count").GetInt32(), estimate.GetProperty("toolCount").GetInt32(),
                estimate.GetProperty("missingCount").GetInt32(), estimate.GetProperty("canManage").GetBoolean()));

        // Khoa không xem; phòng quản lý thiết bị không tính, không sửa.
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/years/{year}", nurse)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/regulations", nurse)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/years/{year}/compute", it)).Status);

        var (_, assets) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/assets?pageSize=50", finance);
        string IdOf(string code) => assets.GetProperty("items").EnumerateArray().Single(a => a.GetProperty("code").GetString() == code).GetProperty("id").GetString()!;
        var pc1 = IdOf("DEMO-PC-01");
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Put, $"{Base}/assets/{pc1}/depreciation", it, new { kind = "Auto" })).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/assets/{pc1}/depreciation", nurse)).Status);

        // Còn thiếu thông tin thì tính được nhưng không chốt được.
        Assert.Equal(3, (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/years/{year}/compute", finance)).Body.GetProperty("missingCount").GetInt32());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/years/{year}/close", finance)).Status);

        // Nhập số dư đầu kỳ: bắt đầu dùng từ 2 năm trước, hao mòn lũy kế đến 31/12 năm trước.
        foreach (var (code, opening) in new[] { ("DEMO-PC-01", 4_000_000m), ("DEMO-PC-02", 5_200_000m), ("DEMO-LAP-01", 3_000_000m) })
        {
            var (saveStatus, saved) = await _client.SendJsonAsync(HttpMethod.Put, $"{Base}/assets/{IdOf(code)}/depreciation", finance,
                new { kind = "Auto", startYear = year - 2, openingYear = year - 1, openingAccumulated = opening });
            Assert.True(saveStatus == HttpStatusCode.OK, saved.ToString());
            Assert.Equal("FixedAsset", saved.GetProperty("classification").GetString());
        }

        var (computeStatus, computed) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/years/{year}/compute", finance);
        Assert.True(computeStatus == HttpStatusCode.OK, computed.ToString());
        // Máy vi tính 7 năm, đã dùng 2 năm, còn 5 năm: (14,5 − 4) ÷ 5 = 2,1 triệu; (15,2 − 5,2) ÷ 5 = 2 triệu; (18 − 3) ÷ 5 = 3 triệu.
        var total = computed.GetProperty("total");
        Assert.Equal(
            (false, 0, 3, 47_700_000m, 12_200_000m, 7_100_000m, 19_300_000m, 28_400_000m, "Draft"),
            (computed.GetProperty("estimated").GetBoolean(), computed.GetProperty("missingCount").GetInt32(), total.GetProperty("count").GetInt32(),
                total.GetProperty("cost").GetDecimal(), total.GetProperty("openingAccumulated").GetDecimal(), total.GetProperty("amount").GetDecimal(),
                total.GetProperty("closingAccumulated").GetDecimal(), total.GetProperty("remainingValue").GetDecimal(),
                computed.GetProperty("period").GetProperty("status").GetString()));
        var (_, lines) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/years/{year}/lines?search=PC-01&basis=Transition", it);
        var line = Assert.Single(lines.GetProperty("items").EnumerateArray());
        Assert.Equal(
            ("DEMO-PC-01", 2_100_000m, "Transition", "MM3", 7),
            (line.GetProperty("assetCode").GetString(), line.GetProperty("amount").GetDecimal(), line.GetProperty("basis").GetString(),
                line.GetProperty("categoryCode").GetString(), line.GetProperty("lifeYears").GetInt32()));

        // Chốt: bộ quy định khóa, nguyên giá khóa (cả ở hồ sơ thiết bị), không ghi thay đổi nguyên giá vào năm đã chốt.
        var (closeStatus, closed) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/years/{year}/close", finance);
        Assert.True(closeStatus == HttpStatusCode.OK, closed.ToString());
        Assert.Equal("Closed", closed.GetProperty("period").GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/years/{year}/compute", finance)).Status);
        Assert.True((await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/regulations", finance)).Body[0].GetProperty("locked").GetBoolean());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.SendJsonAsync(HttpMethod.Put, $"{Base}/depreciation/regulations/{regulationId}/mappings", finance, new { items = Array.Empty<object>() })).Status);
        var change = new { changedOn = Text($"{year}-06-01"), reason = "AddPart", amount = 2_000_000m, documentNumber = "BB-01 (giả lập)" };
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/assets/{pc1}/cost-changes", finance, change)).Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _client.SendJsonAsync(HttpMethod.Put, $"{Base}/assets/{pc1}/depreciation", finance, new { kind = "Auto", cost = 20_000_000m })).Status);
        var (_, asset) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/assets/{pc1}", it);
        var (lockedStatus, locked) = await _client.SendJsonAsync(HttpMethod.Put, $"{Base}/assets/{pc1}", it, new
        {
            code = "DEMO-PC-01",
            name = asset.GetProperty("name").GetString(),
            typeId = asset.GetProperty("typeId").GetString(),
            departmentId = asset.GetProperty("departmentId").GetString(),
            status = asset.GetProperty("status").GetString(),
            cost = 20_000_000m,
        });
        Assert.True(lockedStatus == HttpStatusCode.UnprocessableEntity, locked.ToString());
        var (_, card) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/assets/{pc1}/depreciation", it);
        Assert.Equal((year, 14_500_000m, false), (card.GetProperty("lastClosedYear").GetInt32(), card.GetProperty("cost").GetDecimal(), card.GetProperty("canManage").GetBoolean()));
        Assert.True(card.GetProperty("years")[0].GetProperty("closed").GetBoolean());

        // Mở chốt phải có lý do; mở rồi thì ghi được thay đổi nguyên giá, tính lại theo nguyên giá mới (khoản 7 Điều 14: 16,5 triệu × 14,29%).
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/years/{year}/reopen", finance, new { reason = "" })).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/years/{year}/reopen", it, new { reason = "x" })).Status);
        var (_, reopened) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/years/{year}/reopen", finance, new { reason = "Ghi bổ sung lắp thêm (giả lập)" });
        Assert.Equal("Draft", reopened.GetProperty("period").GetProperty("status").GetString());
        var (changeStatus, changed) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/assets/{pc1}/cost-changes", finance, change);
        Assert.True(changeStatus == HttpStatusCode.OK, changed.ToString());
        Assert.Equal(16_500_000m, changed.GetProperty("cost").GetDecimal());
        var (_, recomputed) = await _client.SendJsonAsync(HttpMethod.Post, $"{Base}/depreciation/years/{year}/compute", finance);
        Assert.Equal(49_700_000m, recomputed.GetProperty("total").GetProperty("cost").GetDecimal());
        var (_, pcLines) = await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/years/{year}/lines?search=PC-01", finance);
        var pcLine = pcLines.GetProperty("items")[0];
        Assert.Equal((2_000_000m, 16_500_000m), (pcLine.GetProperty("costIncrease").GetDecimal(), pcLine.GetProperty("cost").GetDecimal()));

        await using (var connection = new SqlConnection(_factory.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT (SELECT COUNT(*) FROM dbo.EquipmentDepreciationLines), (SELECT SUM(Amount) FROM dbo.EquipmentDepreciationLines), " +
                "(SELECT COUNT(*) FROM dbo.EquipmentAssetCostChanges), (SELECT COUNT(*) FROM dbo.AuditLogs WHERE EntityType = 'DepreciationPeriod'), " +
                "(SELECT Cost FROM dbo.EquipmentAssets WHERE Code = 'DEMO-PC-01')";
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal((3, pcLine.GetProperty("amount").GetDecimal() + 5_000_000m, 1, 16_500_000m), (reader.GetInt32(0), reader.GetDecimal(1), reader.GetInt32(2), reader.GetDecimal(4)));
            Assert.True(reader.GetInt32(3) >= 3, string.Create(CultureInfo.InvariantCulture, $"audit rows: {reader.GetInt32(3)}"));
        }

        // Kỳ chưa chốt xóa được; xóa rồi trang hiện lại số ước tính.
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendJsonAsync(HttpMethod.Delete, $"{Base}/depreciation/years/{year}", it)).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendJsonAsync(HttpMethod.Delete, $"{Base}/depreciation/years/{year}", finance)).Status);
        Assert.True((await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/years/{year}", finance)).Body.GetProperty("estimated").GetBoolean());
        Assert.Empty((await _client.SendJsonAsync(HttpMethod.Get, $"{Base}/depreciation/periods", finance)).Body.EnumerateArray());
    }
}

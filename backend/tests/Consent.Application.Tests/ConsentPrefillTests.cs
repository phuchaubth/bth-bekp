using System.Text.Json.Nodes;
using Consent.Application.Tests.Fakes;
using Consent.Domain.Identity;
using Consent.Domain.Patients;

namespace Consent.Application.Tests;

/// <summary>Quyết định 171: tự điền mã thẻ BHYT và chỗ ở hiện nay của phiếu đăng ký khám bệnh ngoại trú.</summary>
public class ConsentPrefillTests
{
    [Theory]
    [InlineData("GD4790000000125", "GD4790000000125")]
    [InlineData(null, "001085000001")]
    public async Task HealthInsuranceNumber_UsesTheCardOnRecord_ThenTheCitizenId(string? onRecord, string expected)
    {
        var data = await NewForm(onRecord, null);

        Assert.Equal(expected, data["healthInsuranceNumber"]!.GetValue<string>());
    }

    [Fact]
    public async Task CurrentAddress_IsPrefilledOnlyWhenDeclared()
    {
        var undeclared = await NewForm(null, null);
        var declared = await NewForm(null, "Số 2 Đường Đang Ở");

        Assert.False(undeclared.ContainsKey("currentAddress"));
        Assert.Equal("Số 9 Đường Thử Nghiệm", undeclared["permanentAddress"]!.GetValue<string>());
        Assert.Equal("Số 2 Đường Đang Ở", declared["currentAddress"]!.GetValue<string>());
    }

    private static async Task<JsonObject> NewForm(string? insurance, string? currentAddress)
    {
        var s = ConsentScenario.Create();
        var template = s.AddHospitalTemplate("QT-KNGT-BM03");
        s.LogInAs(s.Kkb, SystemRoles.Receptionist);
        var patient = Patient.Create(
            new PatientDetails(
                "Nguyễn Văn An (giả lập)", new DateOnly(1985, 3, 1), Gender.Male, "001085000001", null, null, "Số 9 Đường Thử Nghiệm",
                currentAddress, "0900000125", "Kinh", null, null, insurance, null),
            s.Ctx.Clock.UtcNow,
            s.Ctx.CurrentUser.UserId);
        s.Ctx.Store.Patients.Add(patient);
        return (await s.Service.CreateAsync(new(patient.Id, template.Id, null), CancellationToken.None)).Value.Data;
    }
}

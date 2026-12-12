using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Domain.Identity;
using Consent.Domain.Patients;
using Consent.Domain.SampleRegistrations;

namespace Consent.Domain.Tests;

/// <summary>
/// Phiếu đăng ký thông tin người bệnh của đơn vị gửi mẫu cận lâm sàng (quyết định 118): 12 mục của mẫu, mục có (*) bắt buộc; hủy có
/// lý do thay cho xóa. Vai trò Đơn vị gửi mẫu CLS có quyền cố định, không phải nhân viên. Dữ liệu giả lập.
/// </summary>
public sealed class SampleRegistrationDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 2, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 12);
    private static readonly Guid UnitId = Guid.CreateVersion7();
    private static readonly Guid UserId = Guid.CreateVersion7();

    private static SampleRegistrationDetails Details(
        string? fullName = "Nguyễn Văn Mẫu (giả lập)",
        Gender? gender = Gender.Male,
        DateOnly? dateOfBirth = null,
        string? ethnicity = "Kinh",
        string? religion = "Không",
        string? educationLevel = "12/12",
        string? citizenId = "001085000123",
        string? healthInsuranceNumber = null,
        string? occupation = "Kỹ sư",
        string? permanentAddress = "Số 1 Đường Thử Nghiệm, Phường Mẫu (giả lập)",
        string? currentAddress = null,
        string? phoneNumber = "0900000123") => new(
        fullName,
        gender,
        dateOfBirth ?? new DateOnly(1985, 3, 12),
        ethnicity,
        religion,
        educationLevel,
        citizenId,
        healthInsuranceNumber,
        occupation,
        permanentAddress,
        currentAddress,
        phoneNumber);

    private static SampleRegistration Create(SampleRegistrationDetails? details = null) =>
        SampleRegistration.Create("CLS-2026-000001", UnitId, details ?? Details(), UserId, "Nhân viên đơn vị Demo", Now, Today);

    [Fact]
    public void Unit_Create_NormalizesTheCode_Update_ChangesEverythingIncludingActive()
    {
        var unit = SampleUnit.Create("  dv-01 ", " Phòng khám Demo (giả lập) ", " Liên hệ: quầy nhận mẫu ", Now);

        Assert.Equal("DV-01", unit.Code);
        Assert.Equal("Phòng khám Demo (giả lập)", unit.Name);
        Assert.Equal("Liên hệ: quầy nhận mẫu", unit.Note);
        Assert.True(unit.IsActive);
        Assert.Equal(Now, unit.CreatedAtUtc);

        unit.Update("DV02", "Phòng khám Demo 2 (giả lập)", null, isActive: false, Now.AddHours(1));

        Assert.Equal("DV02", unit.Code);
        Assert.Null(unit.Note);
        Assert.False(unit.IsActive);
        Assert.Equal(Now, unit.CreatedAtUtc);
        Assert.Equal(Now.AddHours(1), unit.UpdatedAtUtc);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("ĐV01")]
    [InlineData("-DV01")]
    [InlineData("DV 01")]
    [InlineData("DV0123456789012345678")]
    public void Unit_Code_MustBeShortPlainLettersAndDigits(string? code)
    {
        Assert.Throws<DomainException>(() => SampleUnit.Create(code, "Phòng khám Demo (giả lập)", null, Now));
    }

    [Fact]
    public void Unit_Name_IsRequired()
    {
        Assert.Throws<DomainException>(() => SampleUnit.Create("DV01", " ", null, Now));
    }

    [Fact]
    public void Create_KeepsTheItems_NormalizesNumbers_AndTheChoicesOfTheForm()
    {
        var registration = Create(Details(
            ethnicity: "kinh",
            religion: "phật giáo",
            citizenId: " 001 085 000123 ",
            healthInsuranceNumber: "gd 479012345678901",
            phoneNumber: "090.000-0123",
            currentAddress: "  Số 2 Đường Thử Nghiệm (giả lập) "));

        Assert.Equal("CLS-2026-000001", registration.Number);
        Assert.Equal(UnitId, registration.SampleUnitId);
        Assert.Equal("Nguyễn Văn Mẫu (giả lập)", registration.FullName);
        Assert.Equal(Gender.Male, registration.Gender);
        Assert.Equal(new DateOnly(1985, 3, 12), registration.DateOfBirth);
        Assert.Equal(SampleRegistration.KinhEthnicity, registration.Ethnicity);
        Assert.Equal("Phật giáo", registration.Religion);
        Assert.Equal("12/12", registration.EducationLevel);
        Assert.Equal("001085000123", registration.CitizenId);
        Assert.Equal("GD479012345678901", registration.HealthInsuranceNumber);
        Assert.Equal("Kỹ sư", registration.Occupation);
        Assert.Equal("Số 2 Đường Thử Nghiệm (giả lập)", registration.CurrentAddress);
        Assert.Equal("0900000123", registration.PhoneNumber);
        Assert.Equal(UserId, registration.CreatedByUserId);
        Assert.Equal("Nhân viên đơn vị Demo", registration.CreatedByName);
        Assert.Equal(Now, registration.CreatedAtUtc);
        Assert.Equal(Now, registration.UpdatedAtUtc);
        Assert.False(registration.IsCancelled);
    }

    [Fact]
    public void OtherEthnicityAndReligion_AreKeptAsWritten_OptionalItemsMayBeEmpty()
    {
        var registration = Create(Details(
            ethnicity: "Tày", religion: "Hòa Hảo", educationLevel: " ", citizenId: null, occupation: null, phoneNumber: "+84 90 000 0123"));

        Assert.Equal("Tày", registration.Ethnicity);
        Assert.Equal("Hòa Hảo", registration.Religion);
        Assert.Null(registration.EducationLevel);
        Assert.Null(registration.CitizenId);
        Assert.Null(registration.HealthInsuranceNumber);
        Assert.Null(registration.Occupation);
        Assert.Null(registration.CurrentAddress);
        Assert.Equal("+84900000123", registration.PhoneNumber);
    }

    public static TheoryData<SampleRegistrationDetails> MissingRequiredItems => new()
    {
        Details(fullName: " "),
        Details(gender: null),
        Details(gender: (Gender)7),
        new SampleRegistrationDetails("Nguyễn Văn Mẫu (giả lập)", Gender.Male, null, "Kinh", "Không", null, null, null, null, "Địa chỉ (giả lập)", null, "0900000123"),
        Details(ethnicity: null),
        Details(religion: ""),
        Details(permanentAddress: null),
        Details(phoneNumber: null),
    };

    [Theory]
    [MemberData(nameof(MissingRequiredItems))]
    public void ItemsMarkedWithAStar_AreRequired(SampleRegistrationDetails details)
    {
        Assert.Throws<DomainException>(() => Create(details));
    }

    [Fact]
    public void DateOfBirth_IsFrom1900ToToday()
    {
        Assert.Throws<DomainException>(() => Create(Details(dateOfBirth: Today.AddDays(1), citizenId: null)));
        Assert.Throws<DomainException>(() => Create(Details(dateOfBirth: new DateOnly(1899, 12, 31), citizenId: null)));

        Assert.Equal(Today, Create(Details(dateOfBirth: Today, citizenId: null)).DateOfBirth);
    }

    [Theory]
    [InlineData("001085000123", null)]
    [InlineData("c1234567", "C1234567")]
    [InlineData("AB 1234 567", "AB1234567")]
    public void CitizenId_TwelveDigitsOrAPassportNumber(string value, string? stored)
    {
        Assert.Equal(stored ?? value, Create(Details(citizenId: value)).CitizenId);
    }

    [Theory]
    [InlineData("00108500012")]
    [InlineData("0010850001234")]
    [InlineData("001090000123")]
    [InlineData("001185000123")]
    [InlineData("ABCDEFGH")]
    [InlineData("C12")]
    [InlineData("C-1234567")]
    [InlineData("Đ1234567")]
    public void CitizenId_ThatIsNotACitizenIdOrPassport_OrDoesNotMatchBirthYearAndGender_IsRefused(string value)
    {
        Assert.Throws<DomainException>(() => Create(Details(citizenId: value)));
    }

    [Theory]
    [InlineData("GD47901234567890")]
    [InlineData("4790123456789012")]
    public void HealthInsuranceNumber_FollowsTheCardFormat(string value)
    {
        Assert.Throws<DomainException>(() => Create(Details(healthInsuranceNumber: value)));
        Assert.Equal("DN4790000000123", Create(Details(healthInsuranceNumber: "DN4790000000123")).HealthInsuranceNumber);
    }

    [Theory]
    [InlineData("0900")]
    [InlineData("09000001234567890")]
    [InlineData("0900 abc 123")]
    [InlineData("++84900000123")]
    public void PhoneNumber_Has8To15Digits(string value)
    {
        Assert.Throws<DomainException>(() => Create(Details(phoneNumber: value)));
    }

    [Fact]
    public void Update_ReplacesTheItems_ButNotTheNumberUnitOrAuthor()
    {
        var registration = Create();
        var editor = Guid.CreateVersion7();

        registration.Update(Details(fullName: "Trần Thị Mẫu (giả lập)", gender: Gender.Female, dateOfBirth: new DateOnly(1992, 7, 25),
            citizenId: "079192000456", phoneNumber: "0911111111"), editor, Now.AddHours(2), Today);

        Assert.Equal("Trần Thị Mẫu (giả lập)", registration.FullName);
        Assert.Equal(Gender.Female, registration.Gender);
        Assert.Equal("079192000456", registration.CitizenId);
        Assert.Equal("CLS-2026-000001", registration.Number);
        Assert.Equal(UnitId, registration.SampleUnitId);
        Assert.Equal(UserId, registration.CreatedByUserId);
        Assert.Equal(editor, registration.UpdatedByUserId);
        Assert.Equal(Now.AddHours(2), registration.UpdatedAtUtc);
    }

    [Fact]
    public void Cancel_NeedsAReason_KeepsTheForm_ThenItCanNeitherBeEditedNorCancelledAgain()
    {
        var registration = Create();
        var manager = Guid.CreateVersion7();

        Assert.Throws<DomainException>(() => registration.Cancel(" ", manager, "Nhận mẫu Demo", Now));
        Assert.False(registration.IsCancelled);

        registration.Cancel(" Lập trùng phiếu ", manager, "Nhận mẫu Demo", Now.AddHours(1));

        Assert.True(registration.IsCancelled);
        Assert.Equal("Lập trùng phiếu", registration.CancelReason);
        Assert.Equal(manager, registration.CancelledByUserId);
        Assert.Equal("Nhận mẫu Demo", registration.CancelledByName);
        Assert.Equal(Now.AddHours(1), registration.CancelledAtUtc);
        Assert.Equal("Nguyễn Văn Mẫu (giả lập)", registration.FullName);
        Assert.Throws<DomainException>(() => registration.Update(Details(), UserId, Now.AddHours(2), Today));
        Assert.Throws<DomainException>(() => registration.Cancel("Hủy lại", manager, "Nhận mẫu Demo", Now.AddHours(2)));
    }

    [Fact]
    public void Create_NeedsNumberUnitAndAuthor()
    {
        Assert.Throws<DomainException>(() => SampleRegistration.Create(" ", UnitId, Details(), UserId, "Demo", Now, Today));
        Assert.Throws<DomainException>(() => SampleRegistration.Create("CLS-2026-000001", Guid.Empty, Details(), UserId, "Demo", Now, Today));
        Assert.Throws<DomainException>(() => SampleRegistration.Create("CLS-2026-000001", UnitId, Details(), Guid.Empty, "Demo", Now, Today));
    }

    [Theory]
    [InlineData("001085000123", true)]
    [InlineData(" c1234567 ", true)]
    [InlineData("NGUYEN", false)]
    [InlineData("Nguyễn Văn", false)]
    [InlineData("12345", false)]
    [InlineData("CLS-2026-000001", false)]
    [InlineData(null, false)]
    public void LooksLikeCitizenId_DecidesWhetherAKeywordIsSearchedAsANumber(string? keyword, bool expected)
    {
        Assert.Equal(expected, SampleRegistration.LooksLikeCitizenId(keyword));
    }

    [Fact]
    public void SampleUnitRole_HasFixedPermissions_AndOnlyItCanRegisterSamples()
    {
        var unitRole = Role.Create(SystemRoles.SampleUnit, "Đơn vị gửi mẫu CLS", null, isSystem: true);

        unitRole.SetPermissions(SystemRoles.SampleUnitPermissions);

        Assert.True(unitRole.IsSampleUnit);
        Assert.Equal(
            [Permissions.AccessRemote, Permissions.SamplesRegister],
            unitRole.PermissionCodes.Order(StringComparer.Ordinal));
        Assert.Throws<DomainException>(() => unitRole.SetPermissions([Permissions.SamplesRegister]));
        Assert.Throws<DomainException>(() => unitRole.SetPermissions([.. SystemRoles.SampleUnitPermissions, Permissions.ConsentsRead]));

        var receiver = Role.Create(SystemRoles.SampleReceiver, "Nhận mẫu CLS", null, isSystem: true);
        receiver.SetPermissions([Permissions.SamplesRead, Permissions.SamplesManage]);
        Assert.Throws<DomainException>(() => receiver.SetPermissions([Permissions.SamplesRead, Permissions.SamplesRegister]));
    }

    [Fact]
    public void SampleUnitAccounts_AreNotStaff_AndTheAdministratorCannotRegisterSamples()
    {
        Assert.Contains(Permissions.SamplesRegister, PermissionCatalog.NonStaffCodes);
        Assert.Contains(Permissions.AccessRemote, PermissionCatalog.NonStaffCodes);
        Assert.False(PermissionCatalog.IsStaff(SystemRoles.SampleUnitPermissions));
        Assert.False(PermissionCatalog.IsStaff([Permissions.AccessRemote]));
        Assert.True(PermissionCatalog.IsStaff([Permissions.SamplesRead]));
        Assert.True(PermissionCatalog.IsStaff([.. SystemRoles.SampleUnitPermissions, Permissions.SamplesManage]));

        Assert.DoesNotContain(Permissions.SamplesRegister, PermissionCatalog.AdministratorCodes);
        Assert.Contains(Permissions.SamplesRead, PermissionCatalog.AdministratorCodes);
        Assert.Contains(Permissions.SamplesManage, PermissionCatalog.AdministratorCodes);
        Assert.Equal(
            SystemRoles.SampleUnitPermissions,
            SystemRoles.Defaults.Single(r => r.Code == SystemRoles.SampleUnit).Permissions);
    }

    [Fact]
    public void User_SampleUnit_CanBeSetAndCleared_AndIsDroppedWhenTheAccountIsDeleted()
    {
        var user = User.Create("donvi.demo", "Đơn vị gửi mẫu Demo", Now);

        Assert.Throws<DomainException>(() => user.SetSampleUnit(Guid.Empty));
        user.SetSampleUnit(UnitId);
        Assert.Equal(UnitId, user.SampleUnitId);
        user.SetSampleUnit(null);
        Assert.Null(user.SampleUnitId);

        user.SetSampleUnit(UnitId);
        user.Deactivate();
        user.Delete(Guid.CreateVersion7(), Now.AddDays(1));
        Assert.Null(user.SampleUnitId);
    }
}

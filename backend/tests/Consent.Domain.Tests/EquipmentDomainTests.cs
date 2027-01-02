using Consent.Domain.Common;
using Consent.Domain.Equipment;

namespace Consent.Domain.Tests;

/// <summary>Quy tắc của tài sản CNTT (quyết định 70): mẫu mã tự sinh, cấu hình máy, trạng thái, lịch sử. Dữ liệu giả lập.</summary>
public sealed class EquipmentDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 3, 0, 0, TimeSpan.Zero);

    private static AssetDetails Details(Guid? departmentId, string name = "Máy tính (giả lập)", decimal cost = 12_000_000) =>
        new(name, Guid.NewGuid(), null, null, null, departmentId, null, null, new DateOnly(2024, 3, 1), new DateOnly(2024, 3, 5), cost, null,
            new DateOnly(2027, 3, 1), null, null);

    [Theory]
    [InlineData("{LOAI}-{KHOA}-{NAM}-{STT:5}")]
    [InlineData("TB{NAM2}-{STT:6}")]
    [InlineData("BV/{LOAI}.{STT:3}")]
    public void Pattern_Valid(string pattern) => Assert.Null(AssetCodeFormat.Validate(pattern));

    [Theory]
    [InlineData("", "1 đến 60 ký tự")]
    [InlineData("{LOAI}-{KHOA}", "đúng một {STT:n}")]
    [InlineData("{STT:3}-{STT:4}", "đúng một {STT:n}")]
    [InlineData("{LOAI}-{STT:2}", "từ 3 đến 8")]
    [InlineData("{LOAI}-{STT:9}", "từ 3 đến 8")]
    [InlineData("tb-{STT:5}", "chữ in hoa không dấu")]
    [InlineData("{LOAI} {STT:5}", "chữ in hoa không dấu")]
    [InlineData("{KHOAPHONG}-{STT:5}", "chữ in hoa không dấu")]
    [InlineData("-{STT:5}", "bắt đầu bằng chữ hoặc số")]
    [InlineData("BENH-VIEN-DA-KHOA-{LOAI}-{KHOA}-{STT:8}", "dài hơn 40 ký tự")]
    public void Pattern_Invalid(string pattern, string message) =>
        Assert.Contains(message, AssetCodeFormat.Validate(pattern), StringComparison.Ordinal);

    [Fact]
    public void Pattern_FormatsTokens_AndPadsNumber()
    {
        Assert.Equal("PC-NOI-2026-00012", AssetCodeFormat.Format(AssetCodeFormat.DefaultPattern, "PC", "NOI", 2026, 12));
        Assert.Equal("TB26-1234567", AssetCodeFormat.Format("TB{NAM2}-{STT:6}", "PC", "NOI", 2026, 1_234_567));
        Assert.Equal("NOI", AssetCodeFormat.DepartmentToken("Nội", "K01"));
        Assert.Equal("DTD", AssetCodeFormat.DepartmentToken("Đ.T.Đ", null));
        Assert.Equal("K01", AssetCodeFormat.DepartmentToken(" - ", "k01"));
        Assert.Equal("HOISUCTICH", AssetCodeFormat.DepartmentToken("Hồi sức tích cực - Chống độc", null));
        Assert.Equal("KHO", AssetCodeFormat.DepartmentToken(null, null));
    }

    [Theory]
    [InlineData("Tự sửa (Phòng CNTT)", "tự sửa (Phòng CNTT)")]
    [InlineData("Chờ Phòng CNTT duyệt", "chờ Phòng CNTT duyệt")]
    [InlineData("Đang sử dụng", "đang sử dụng")]
    [InlineData("", "")]
    public void LowerFirst_KeepsAcronyms(string label, string expected) => Assert.Equal(expected, EquipmentText.LowerFirst(label));

    [Fact]
    public void Type_CodeAndLifespanChecked()
    {
        var type = EquipmentType.Create(" pc ", " Máy tính để bàn ", true, 5, Now);
        Assert.Equal("PC", type.Code);
        Assert.Equal("Máy tính để bàn", type.Name);
        Assert.True(type.IsActive);
        Assert.Throws<DomainException>(() => EquipmentType.Create("MÁY", "Sai", false, 5, Now));
        Assert.Throws<DomainException>(() => EquipmentType.Create("ABCDEFGHIJK", "Quá dài", false, 5, Now));
        Assert.Throws<DomainException>(() => EquipmentType.Create("UPS", "UPS", false, 0, Now));
        Assert.Throws<DomainException>(() => EquipmentType.Create("UPS", " ", false, 5, Now));
        type.Update("PC", "Máy tính", EquipmentGroup.It, false, 6, isActive: false, []);
        Assert.False(type.IsActive);
        Assert.False(type.HasStorage);
    }

    [Fact]
    public void Type_Group_DefaultsToIt_MedicalAndFacilityKept_InvalidRejected()
    {
        // Quyết định 74: loại thiết bị thuộc nhóm CNTT hoặc y tế; không ghi nhóm là CNTT (loại có từ trước). Quyết định 76: thêm
        // nhóm tài sản, thiết bị của Phòng Hành chính quản trị (HCQT).
        Assert.Equal(EquipmentGroup.It, EquipmentType.Create("PC", "Máy tính để bàn", true, 5, Now).Group);
        var ventilator = EquipmentType.Create("MTH", "Máy thở", false, 10, Now, EquipmentGroup.Medical);
        Assert.Equal((EquipmentGroup.Medical, "Y tế"), (ventilator.Group, EquipmentType.GroupLabel(ventilator.Group)));
        Assert.Equal("CNTT", EquipmentType.GroupLabel(EquipmentGroup.It));
        var airConditioner = EquipmentType.Create("DH", "Điều hòa", false, 8, Now, EquipmentGroup.Facility);
        Assert.Equal((EquipmentGroup.Facility, "HCQT"), (airConditioner.Group, EquipmentType.GroupLabel(airConditioner.Group)));
        Assert.Equal([EquipmentGroup.It, EquipmentGroup.Medical, EquipmentGroup.Facility], Enum.GetValues<EquipmentGroup>());

        var error = Assert.Throws<DomainException>(() => EquipmentType.Create("X", "Sai nhóm", false, 5, Now, (EquipmentGroup)9));
        Assert.Equal("Chọn nhóm thiết bị CNTT, y tế hoặc HCQT.", error.Message);
        Assert.Throws<DomainException>(() => ventilator.Update("MTH", "Máy thở", (EquipmentGroup)9, false, 10, isActive: true, []));
        Assert.Equal(EquipmentGroup.Medical, ventilator.Group);

        ventilator.Update("MTH", "Máy thở", EquipmentGroup.It, false, 10, isActive: true, []);
        Assert.Equal(EquipmentGroup.It, ventilator.Group);
        airConditioner.Update("DH", "Điều hòa", EquipmentGroup.Medical, false, 8, isActive: true, []);
        Assert.Equal(EquipmentGroup.Medical, airConditioner.Group);
        airConditioner.Update("DH", "Điều hòa", EquipmentGroup.Facility, false, 8, isActive: true, []);
        Assert.Equal(EquipmentGroup.Facility, airConditioner.Group);
    }

    [Fact]
    public void Type_InspectionKinds_NormalizedRequiredKeptOnUpdate_InvalidRejected()
    {
        // Quyết định 82: loại thiết bị ghi các lịch cần theo dõi; không trùng, theo thứ tự loại lịch; không ghi là không cần lịch nào.
        Assert.Empty(EquipmentType.Create("PC", "Máy tính để bàn", true, 5, Now).InspectionKinds);
        var xray = EquipmentType.Create(
            "XQ", "Máy X-quang", false, 10, Now, EquipmentGroup.Medical,
            [InspectionKind.RadiationSafety, InspectionKind.Verification, InspectionKind.RadiationSafety]);
        Assert.Equal([InspectionKind.Verification, InspectionKind.RadiationSafety], xray.InspectionKinds);
        Assert.True(xray.Requires(InspectionKind.Verification));
        Assert.True(xray.Requires(InspectionKind.RadiationSafety));
        Assert.False(xray.Requires(InspectionKind.Calibration));

        var error = Assert.Throws<DomainException>(() => xray.Update(
            "XQ", "Máy X-quang", EquipmentGroup.Medical, false, 10, isActive: true, [InspectionKind.Calibration, (InspectionKind)9]));
        Assert.Equal("Lịch cần theo dõi chỉ gồm kiểm định, hiệu chuẩn, kiểm xạ, bảo hiểm bắt buộc, bảo hiểm tự nguyện.", error.Message);
        Assert.Equal([InspectionKind.Verification, InspectionKind.RadiationSafety], xray.InspectionKinds);
        Assert.Throws<DomainException>(() => EquipmentType.Create("XQ2", "Sai", false, 10, Now, EquipmentGroup.Medical, [(InspectionKind)(-1)]));

        xray.Update("XQ", "Máy X-quang", EquipmentGroup.Medical, false, 10, isActive: true, [InspectionKind.Calibration]);
        Assert.Equal([InspectionKind.Calibration], xray.InspectionKinds);
        xray.Update("XQ", "Máy X-quang", EquipmentGroup.Medical, false, 10, isActive: true, []);
        Assert.Empty(xray.InspectionKinds);
        Assert.Equal(
            [InspectionKind.Verification, InspectionKind.CompulsoryInsurance],
            EquipmentType.NormalizeKinds([InspectionKind.CompulsoryInsurance, InspectionKind.Verification]));
        Assert.Null(EquipmentType.NormalizeKinds([(InspectionKind)5]));
    }

    [Theory]
    [InlineData("192.168.1.20", true)]
    [InlineData("10.0.0", false)]
    [InlineData("256.1.1.1", false)]
    [InlineData("fe80::1", true)]
    [InlineData("may-in", false)]
    public void Configuration_IpAddress(string ip, bool valid) => Assert.Equal(valid, AssetConfiguration.IsIpAddress(ip));

    [Theory]
    [InlineData("aa-bb-cc-dd-ee-ff", "AA:BB:CC:DD:EE:FF")]
    [InlineData("aabb.ccdd.eeff", "AA:BB:CC:DD:EE:FF")]
    [InlineData("AABBCCDDEEFF", "AA:BB:CC:DD:EE:FF")]
    public void Configuration_MacIsNormalized(string input, string expected) =>
        Assert.Equal(expected, AssetConfiguration.Create(null, null, input, null, null, null, null, null, null).MacAddress);

    [Fact]
    public void Configuration_RejectsBadValues_ComparesFieldByField()
    {
        Assert.Throws<DomainException>(() => AssetConfiguration.Create(null, "1.2.3", null, null, null, null, null, null, null));
        Assert.Throws<DomainException>(() => AssetConfiguration.Create(null, null, "AA:BB:CC", null, null, null, null, null, null));
        Assert.Throws<DomainException>(() => AssetConfiguration.Create("may\tin", null, null, null, null, null, null, null, null));
        Assert.Throws<DomainException>(() => AssetConfiguration.Create(new string('a', 64), null, null, null, null, null, null, null, null));

        var before = AssetConfiguration.Create("PC-01", "10.0.0.1", null, "i5", "8 GB", null, "Windows 10", null, "Office\nHIS");
        var after = AssetConfiguration.Create("PC-01", "10.0.0.1", null, "i5", "16 GB", null, "Windows 11", null, "Office\nHIS");
        var changes = before.Compare(after);
        Assert.Equal(["RAM", "Hệ điều hành"], changes.Select(c => c.Label));
        Assert.Equal(("8 GB", "16 GB"), (changes[0].Before, changes[0].After));
        Assert.Equal(after, AssetConfiguration.Create("PC-01", "10.0.0.1", null, "i5", "16 GB", null, "Windows 11", null, "Office\nHIS"));
        Assert.NotSame(AssetConfiguration.Empty, AssetConfiguration.Empty);
    }

    [Fact]
    public void Configuration_Detail_IsMultiline_Limited_AndComparedLikeOtherFields()
    {
        const string detail = "Bo mạch chủ: H410 (giả lập)\r\nRAM: 2 x 8 GB\tDDR4";
        var withDetail = AssetConfiguration.Create("PC-01", null, null, null, null, null, null, null, null, detail);
        Assert.Equal(detail, withDetail.Detail);
        Assert.Null(AssetConfiguration.Create("PC-01", null, null, null, null, null, null, null, null).Detail);

        var tooLong = Assert.Throws<DomainException>(() =>
            AssetConfiguration.Create(null, null, null, null, null, null, null, null, null, new string('x', AssetConfiguration.DetailMaxLength + 1)));
        Assert.Equal("Chi tiết cấu hình tối đa 4000 ký tự.", tooLong.Message);
        Assert.Throws<DomainException>(() => AssetConfiguration.Create(null, null, null, null, null, null, null, null, null, "ký tự \u0007 lạ"));

        var change = Assert.Single(withDetail.Compare(AssetConfiguration.Create("PC-01", null, null, null, null, null, null, null, null)));
        Assert.Equal(("Detail", "Chi tiết cấu hình", detail, (string?)null), (change.Key, change.Label, change.Before, change.After));
        Assert.NotEqual(withDetail, AssetConfiguration.Create("PC-01", null, null, null, null, null, null, null, null, "khác"));
    }

    [Fact]
    public void Asset_Create_ChecksCodeStatusDepartmentCostDates()
    {
        var department = Guid.NewGuid();
        var asset = Asset.Create(" pc-01 ", Details(department), AssetStatus.InUse, AssetConfiguration.Empty, Now);
        Assert.Equal("PC-01", asset.Code);
        Assert.Equal(Now, asset.CreatedAtUtc);

        Assert.Throws<DomainException>(() => Asset.Create("MÃ SAI", Details(department), AssetStatus.InUse, AssetConfiguration.Empty, Now));
        Assert.Throws<DomainException>(() => Asset.Create("PC-02", Details(null), AssetStatus.InUse, AssetConfiguration.Empty, Now));
        Assert.Throws<DomainException>(() => Asset.Create("PC-03", Details(department), AssetStatus.UnderRepair, AssetConfiguration.Empty, Now));
        Assert.Throws<DomainException>(() => Asset.Create("PC-04", Details(department), AssetStatus.Disposed, AssetConfiguration.Empty, Now));
        Assert.Throws<DomainException>(() => Asset.Create("PC-05", Details(department, cost: -1), AssetStatus.InUse, AssetConfiguration.Empty, Now));
        Assert.Throws<DomainException>(() => Asset.Create(
            "PC-06", Details(department) with { InServiceDate = new DateOnly(2024, 2, 1) }, AssetStatus.InUse, AssetConfiguration.Empty, Now));
        Assert.Throws<DomainException>(() => Asset.Create(
            "PC-07", Details(department) with { TypeId = Guid.Empty }, AssetStatus.InUse, AssetConfiguration.Empty, Now));

        // Trong kho thì không cần khoa.
        Assert.Null(Asset.Create("PC-08", Details(null), AssetStatus.InStock, AssetConfiguration.Empty, Now).DepartmentId);
    }

    [Fact]
    public void Asset_Update_ReturnsChanges_WorkflowStatusesProtected_DisposedLocked()
    {
        var department = Guid.NewGuid();
        var details = Details(department);
        var asset = Asset.Create("PC-01", details, AssetStatus.InUse, AssetConfiguration.Empty, Now);

        Assert.Empty(asset.Update(details, AssetStatus.InUse, Now.AddHours(1)));
        Assert.Equal(Now, asset.UpdatedAtUtc);
        var changes = asset.Update(details with { Name = "Máy tính quầy 1", Cost = 12_500_000.4m }, AssetStatus.Broken, Now.AddHours(2));
        Assert.Equal(["Tên tài sản", "Trạng thái", "Nguyên giá"], changes.Select(c => c.Label));
        Assert.Equal(12_500_000, asset.Cost);
        Assert.Equal(Now.AddHours(2), asset.UpdatedAtUtc);

        asset.SetStatus(AssetStatus.UnderRepair, Now);
        Assert.Throws<DomainException>(() => asset.Update(details, AssetStatus.InUse, Now));
        var whileRepairing = asset.Update(details with { Name = "Đổi tên khi đang sửa", Cost = 12_500_000 }, AssetStatus.UnderRepair, Now);
        Assert.Equal("Tên tài sản", Assert.Single(whileRepairing).Label);

        asset.MoveTo(null, " Kho tầng 1 ", null, Now);
        Assert.Null(asset.DepartmentId);
        Assert.Equal("Kho tầng 1", asset.Location);
        Assert.Null(asset.AssignedTo);
        Assert.Equal(AssetStatus.UnderRepair, asset.Status);
        Assert.Throws<DomainException>(() => asset.MoveTo(Guid.Empty, null, null, Now));

        asset.SetStatus(AssetStatus.Disposed, Now);
        Assert.True(asset.IsDisposed);
        Assert.Throws<DomainException>(() => asset.Update(details, AssetStatus.Disposed, Now));
        Assert.Throws<DomainException>(() => asset.UpdateConfiguration(AssetConfiguration.Empty, Now));
        Assert.Throws<DomainException>(() => asset.SetStatus(AssetStatus.InUse, Now));
        Assert.Throws<DomainException>(() => asset.MoveTo(department, null, null, Now));
    }

    [Fact]
    public void Asset_MoveTo_ChangesStatusBetweenWarehouseAndDepartment()
    {
        var department = Guid.NewGuid();
        var other = Guid.NewGuid();
        var asset = Asset.Create("PC-02", Details(department) with { AssignedTo = "Người cũ" }, AssetStatus.InUse, AssetConfiguration.Empty, Now);

        asset.MoveTo(other, " Phòng 2 ", " Điều dưỡng (giả lập) ", Now.AddHours(1));
        Assert.Equal((other, "Phòng 2", "Điều dưỡng (giả lập)", AssetStatus.InUse), (asset.DepartmentId, asset.Location, asset.AssignedTo, asset.Status));
        Assert.Equal(Now.AddHours(1), asset.UpdatedAtUtc);

        asset.MoveTo(null, null, null, Now);
        Assert.Equal((null, null, null, AssetStatus.InStock), (asset.DepartmentId, asset.Location, asset.AssignedTo, asset.Status));

        asset.MoveTo(department, null, null, Now);
        Assert.Equal(AssetStatus.InUse, asset.Status);

        asset.SetStatus(AssetStatus.Broken, Now);
        asset.MoveTo(null, null, null, Now);
        Assert.Equal(AssetStatus.Broken, asset.Status);
        asset.MoveTo(other, null, null, Now);
        Assert.Equal(AssetStatus.Broken, asset.Status);
        Assert.Throws<DomainException>(() => asset.MoveTo(other, null, new string('x', Asset.AssignedToMaxLength + 1), Now));
        Assert.Throws<DomainException>(() => asset.MoveTo(other, new string('x', Asset.LocationMaxLength + 1), null, Now));
    }

    [Fact]
    public void Asset_WarrantyAndAge()
    {
        var asset = Asset.Create("PC-01", Details(Guid.NewGuid()), AssetStatus.InUse, AssetConfiguration.Empty, Now);
        Assert.True(asset.IsUnderWarranty(new DateOnly(2027, 3, 1)));
        Assert.False(asset.IsUnderWarranty(new DateOnly(2027, 3, 2)));
        Assert.Equal(2, asset.AgeYears(new DateOnly(2026, 12, 1)));
        Assert.Null(asset.AgeYears(new DateOnly(2024, 1, 1)));
    }

    [Fact]
    public void Event_TrimsAndLimitsText_DefaultsActor()
    {
        var assetId = Guid.NewGuid();
        var e = AssetEvent.Create(assetId, AssetEventKind.Updated, new string('x', 2100), null, " ", Now, Guid.NewGuid(), "SC-2026-000001");
        Assert.Equal(AssetEvent.DescriptionMaxLength, e.Description.Length);
        Assert.EndsWith("…", e.Description, StringComparison.Ordinal);
        Assert.Equal("Hệ thống", e.ActorName);
        Assert.Throws<DomainException>(() => AssetEvent.Create(Guid.Empty, AssetEventKind.Created, "x", null, "A", Now));
        Assert.Throws<DomainException>(() => AssetEvent.Create(assetId, AssetEventKind.Created, " ", null, "A", Now));
    }
}

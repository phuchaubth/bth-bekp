namespace PatientInfo.Api.Tests;

/// <summary>Đọc dòng kết quả của câu truy vấn lượt tiếp nhận và kiểm tra cấu hình câu truy vấn (quyết định 25).</summary>
public sealed class EncounterRepositoryMappingTests
{
    private static readonly DateTime Morning = new(2026, 11, 11, 7, 30, 0);

    private static Dictionary<string, object?> Row(params (string Column, object? Value)[] cells) =>
        cells.ToDictionary(c => c.Column, c => c.Value, StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void Map_ReadsTheAliasedColumns_TrimmingTextAndDroppingBlanks()
    {
        var encounter = EncounterRepository.Map(Row(
            ("encounterno", " TN-0001 "), ("ReceivedAt", Morning), ("Place", "Phòng khám 1"), ("ReceivedBy", "  ")));

        Assert.Equal(new EncounterDto("TN-0001", Morning, "Phòng khám 1", null), encounter);
        Assert.Equal(DateTimeKind.Unspecified, encounter!.ReceivedAt.Kind);
    }

    [Theory]
    [InlineData("11/11/2026 07:30:00")]
    [InlineData("11/11/2026 07:30")]
    [InlineData("2026-11-11 07:30:00")]
    [InlineData("2026-11-11T07:30:00")]
    [InlineData("20261111073000")]
    public void ReceivedAt_StoredAsText_AcceptsCommonFormats(string raw)
    {
        Assert.Equal(Morning, EncounterRepository.Map(Row(("EncounterNo", "TN-0001"), ("ReceivedAt", raw)))!.ReceivedAt);
    }

    [Fact]
    public void ReceivedAt_WithAnOffset_KeepsTheHospitalClockTime_AndNumericNumbersBecomeText()
    {
        var encounter = EncounterRepository.Map(Row(
            ("EncounterNo", 260001), ("ReceivedAt", new DateTimeOffset(Morning, TimeSpan.FromHours(7)))));

        Assert.Equal(("260001", Morning), (encounter!.EncounterNo, encounter.ReceivedAt));
    }

    [Fact]
    public void RowsWithoutANumberOrAReadableTime_AreSkipped()
    {
        Assert.Null(EncounterRepository.Map(Row(("ReceivedAt", Morning))));
        Assert.Null(EncounterRepository.Map(Row(("EncounterNo", " "), ("ReceivedAt", Morning))));
        Assert.Null(EncounterRepository.Map(Row(("EncounterNo", "TN-0001"))));
        Assert.Null(EncounterRepository.Map(Row(("EncounterNo", "TN-0001"), ("ReceivedAt", "sáng nay"))));
    }

    [Fact]
    public void Map_ReadsTheHisPatientColumns_ForNameSearches()
    {
        var encounter = EncounterRepository.Map(Row(
            ("EncounterNo", "TN-0001"), ("ReceivedAt", Morning), ("PatientCode", " BN-0001 "), ("FullName", "  PHẠM   THỊ GỢI Ý  "),
            ("BirthYear", 1988)));

        Assert.Equal(new EncounterDto("TN-0001", Morning, null, null, "BN-0001", "PHẠM THỊ GỢI Ý", 1988), encounter);
    }

    [Theory]
    [InlineData("BirthYear", 1988)]
    [InlineData("BirthYear", (short)1988)]
    [InlineData("BirthYear", (byte)88)]
    [InlineData("BirthYear", 1988L)]
    [InlineData("BirthYear", " 1988 ")]
    [InlineData("DateOfBirth", "05/04/1988")]
    [InlineData("DateOfBirth", "1988-04-05")]
    [InlineData("DateOfBirth", "19880405")]
    public void BirthYear_ComesFromTheYearColumn_OrTheDateOfBirth(string column, object value)
    {
        var expected = value is byte b ? b : 1988;

        Assert.Equal(expected, EncounterRepository.Map(Row(("EncounterNo", "TN-0001"), ("ReceivedAt", Morning), (column, value)))!.BirthYear);
    }

    [Fact]
    public void BirthYear_FromOtherTypes_OrUnreadable_FallsBackToTheDateOfBirth_OrIsMissing()
    {
        static int? YearOf(params (string Column, object? Value)[] cells) =>
            EncounterRepository.Map(Row([("EncounterNo", "TN-0001"), ("ReceivedAt", Morning), .. cells]))!.BirthYear;

        Assert.Equal(1988, YearOf(("BirthYear", 1988m)));
        Assert.Equal(1988, YearOf(("DateOfBirth", new DateTime(1988, 4, 5))));
        Assert.Equal(1988, YearOf(("DateOfBirth", new DateOnly(1988, 4, 5))));
        Assert.Equal(1988, YearOf(("DateOfBirth", new DateTimeOffset(1988, 4, 5, 0, 0, 0, TimeSpan.FromHours(7)))));
        Assert.Equal(1988, YearOf(("BirthYear", "không rõ"), ("DateOfBirth", "05/04/1988")));
        Assert.Equal(1988, YearOf(("BirthYear", null), ("DateOfBirth", "05/04/1988")));
        Assert.Null(YearOf(("BirthYear", 1988.5m)));
        Assert.Null(YearOf(("BirthYear", -1L)));
        Assert.Null(YearOf(("DateOfBirth", "ngày 5")));
        Assert.Null(YearOf());
    }

    [Theory]
    [InlineData("Phạm Thị Gợi Ý", "PHẠM THỊ GỢI Ý", true)]
    [InlineData("Phạm  Thị Gợi Ý ", " phạm thị   gợi ý", true)]
    [InlineData("Phạm Thị Gợi Ý", "PHAM THI GOI Y", true)]
    [InlineData("pham thi goi y", "Phạm Thị Gợi Ý", true)]
    [InlineData("Đỗ Văn Đạt", "DO VAN DAT", true)]
    [InlineData("Phạm Thị Dung", "Phạm Thị Dũng", false)]
    [InlineData("Phạm Thị Gợi Ý", "Phạm Thị Gợi Y", false)]
    [InlineData("Đỗ Văn Đạt", "Đỗ Văn Dạt", false)]
    [InlineData("Phạm Thị Gợi Ý", "Phạm Thị Gợi", false)]
    [InlineData("Phạm Thị Gợi Ý", "", false)]
    [InlineData(null, null, false)]
    public void SameName_IgnoresCaseAndSpacing_AndAccentsOnlyWhenOneSideHasNone(string? left, string? right, bool same)
    {
        Assert.Equal(same, PersonName.SameName(left, right));
        Assert.Equal(same, PersonName.SameName(right, left));
    }

    [Fact]
    public void SameName_TreatsComposedAndDecomposedUnicodeAlike()
    {
        Assert.True(PersonName.SameName("Phạm Thị Gợi Ý".Normalize(System.Text.NormalizationForm.FormD), "PHẠM THỊ GỢI Ý"));
        Assert.Equal("Phạm Thị Gợi Ý", PersonName.Normalize("  Phạm \t Thị  Gợi Ý ".Normalize(System.Text.NormalizationForm.FormD)));
        Assert.Null(PersonName.Normalize(" \t "));
    }

    [Fact]
    public void EncounterQuery_UsingTheName_MustAlsoFilterTheBirthYear()
    {
        const string ByKeys = "SELECT * FROM dbo.TiepNhan WHERE (MaBN = @PatientCode OR SoCCCD = @CitizenId) AND ThoiGian >= @From AND ThoiGian < @To";
        var byKeys = new PatientInfoOptions { EncounterQuery = ByKeys };
        var byName = new PatientInfoOptions { EncounterQuery = ByKeys + " OR (HoTen = @FullName AND YEAR(NgaySinh) = @BirthYear)" };
        var nameWithoutYear = new PatientInfoOptions { EncounterQuery = ByKeys + " OR HoTen = @FullName" };

        Assert.Equal((true, false), (byKeys.HasValidEncounterQuery, byKeys.SupportsNameSearch));
        Assert.Equal((true, true), (byName.HasValidEncounterQuery, byName.SupportsNameSearch));
        Assert.False(nameWithoutYear.HasValidEncounterQuery);
        Assert.False(new PatientInfoOptions().SupportsNameSearch);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("SELECT SoTiepNhan AS EncounterNo FROM dbo.TiepNhan WHERE MaBN = @PatientCode AND ThoiGian >= @From AND ThoiGian < @To", true)]
    [InlineData("WITH t AS (SELECT * FROM dbo.TiepNhan) SELECT * FROM t WHERE SoCCCD = @CitizenId AND ThoiGian >= @From AND ThoiGian < @To;", true)]
    [InlineData("SELECT * FROM dbo.TiepNhan WHERE MaBN = @PatientCode", false)]
    [InlineData("SELECT * FROM dbo.TiepNhan WHERE ThoiGian >= @From AND ThoiGian < @To", false)]
    [InlineData("UPDATE dbo.TiepNhan SET MaBN = @PatientCode WHERE ThoiGian >= @From AND ThoiGian < @To", false)]
    [InlineData("SELECT * FROM dbo.TiepNhan WHERE MaBN = @PatientCode AND ThoiGian >= @From AND ThoiGian < @To; DROP TABLE dbo.TiepNhan", false)]
    public void EncounterQuery_IsOptional_ButMustBeASingleSelectUsingTheDatesAndAPatientParameter(string? query, bool valid)
    {
        var options = new PatientInfoOptions { EncounterQuery = query };

        Assert.Equal(valid, options.HasValidEncounterQuery);
        Assert.Equal(query is not null, options.HasEncounterQuery);
    }
}

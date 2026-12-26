using Consent.Infrastructure.PatientSource;

namespace Consent.Infrastructure.Tests;

/// <summary>Quyết định 103: kiểm tra cấu hình khi phần mềm phiếu đọc thẳng view trên CSDL chung (Provider = Database).</summary>
public sealed class PatientSourceDatabaseOptionsTests
{
    [Theory]
    [InlineData("Database", true, true)]
    [InlineData("database", true, true)]
    [InlineData("Api", false, true)]
    [InlineData("None", false, false)]
    public void Provider_SelectsDatabaseMode(string provider, bool isDatabase, bool isEnabled)
    {
        var options = new PatientSourceOptions { Provider = provider };

        Assert.Equal((isDatabase, isEnabled, true), (options.IsDatabase, options.IsEnabled, options.IsKnownProvider));
    }

    [Theory]
    [InlineData("SELECT MA AS PatientCode FROM dbo.V_BN WHERE MA = @PatientCode", true)]
    [InlineData("WITH x AS (SELECT 1 AS A) SELECT * FROM dbo.V_BN WHERE SOCCCD = @CitizenId;", true)]
    [InlineData("SELECT MA FROM dbo.V_BN", false)]
    [InlineData("SELECT MA FROM dbo.V_BN WHERE MA = @PatientCode; DELETE FROM dbo.V_BN", false)]
    [InlineData("UPDATE dbo.V_BN SET MA = @PatientCode", false)]
    [InlineData(null, false)]
    public void Query_MustBeOneSelectWithAParameter(string? query, bool valid) =>
        Assert.Equal(valid, new PatientSourceOptions { Query = query }.HasValidQuery);

    [Fact]
    public void OptionalQueries_FollowTheSameRulesAsPatientInfoApi()
    {
        Assert.True(new PatientSourceOptions().HasValidEncounterQuery);
        Assert.False(new PatientSourceOptions { EncounterQuery = "SELECT 1 FROM V WHERE A = @PatientCode" }.HasValidEncounterQuery);
        // Gợi ý theo họ tên (quyết định 126): dùng @FullName thì phải lọc cả năm sinh (@BirthYear).
        const string ByKeys = "SELECT 1 FROM V WHERE (A = @PatientCode OR C = @CitizenId) AND T >= @From AND T < @To";
        var byKeys = new PatientSourceOptions { EncounterQuery = ByKeys };
        var byName = new PatientSourceOptions { EncounterQuery = ByKeys + " OR (N = @FullName AND YEAR(D) = @BirthYear)" };
        var nameWithoutYear = new PatientSourceOptions { EncounterQuery = ByKeys + " OR N = @FullName" };
        Assert.Equal((true, false), (byKeys.HasValidEncounterQuery, byKeys.SupportsNameSearch));
        Assert.Equal((true, true), (byName.HasValidEncounterQuery, byName.SupportsNameSearch));
        Assert.False(nameWithoutYear.HasValidEncounterQuery);
        Assert.False(new PatientSourceOptions().SupportsNameSearch);
        Assert.False(new PatientSourceOptions { DailyStatisticsQuery = "SELECT 1 FROM V WHERE T >= @From" }.HasValidDailyStatisticsQuery);
        Assert.True(new PatientSourceOptions { DailyStatisticsQuery = "SELECT 1 FROM V WHERE T >= @From AND T < @To" }.HasValidDailyStatisticsQuery);
        Assert.False(new PatientSourceOptions { DepartmentQuery = "EXEC dbo.LayKhoa" }.HasValidCatalogQueries);
        Assert.False(new PatientSourceOptions { DepartmentQuery = "SELECT 1; SELECT 2" }.HasValidCatalogQueries);
        Assert.True(new PatientSourceOptions().HasValidCatalogQueries);
        Assert.True(new PatientSourceOptions { DepartmentQuery = "SELECT MA AS Code FROM V_KHOA" }.HasValidCatalogQueries);

        // Y lệnh điều trị (quyết định 135): tùy chọn; đặt thì phải dùng @PatientCode, @From, @To.
        Assert.Equal((false, true), (new PatientSourceOptions().HasTreatmentOrderQuery, new PatientSourceOptions().HasValidTreatmentOrderQuery));
        Assert.True(new PatientSourceOptions { TreatmentOrderQuery = "SELECT 1 FROM V WHERE A = @PatientCode AND T >= @From AND T < @To" }.HasValidTreatmentOrderQuery);
        Assert.False(new PatientSourceOptions { TreatmentOrderQuery = "SELECT 1 FROM V WHERE T >= @From AND T < @To" }.HasValidTreatmentOrderQuery);
        Assert.False(new PatientSourceOptions { TreatmentOrderQuery = "SELECT 1 FROM V WHERE A = @PatientCode AND T < @To" }.HasValidTreatmentOrderQuery);
        Assert.False(new PatientSourceOptions { TreatmentOrderQuery = "SELECT 1 FROM V WHERE A = @PatientCode AND T >= @From" }.HasValidTreatmentOrderQuery);
        Assert.False(new PatientSourceOptions { TreatmentOrderQuery = "EXEC dbo.LayYLenh @PatientCode, @From, @To" }.HasValidTreatmentOrderQuery);
    }

    [Fact]
    public void GenderValues_ReplaceDefaults_AndMustNotOverlap()
    {
        Assert.True(new PatientSourceOptions().HasUnambiguousGenderValues);
        Assert.False(new PatientSourceOptions { MaleValues = ["0"] }.HasUnambiguousGenderValues);
        Assert.True(new PatientSourceOptions { MaleValues = ["0"], FemaleValues = ["1"] }.HasUnambiguousGenderValues);
    }
}

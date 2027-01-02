namespace PatientInfo.Api.Tests;

/// <summary>Đọc dòng kết quả của câu truy vấn y lệnh điều trị và kiểm tra cấu hình câu truy vấn (quyết định 135).</summary>
public sealed class TreatmentOrderMappingTests
{
    private static Dictionary<string, object?> Row(params (string Column, object? Value)[] cells) =>
        cells.ToDictionary(c => c.Column, c => c.Value, StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void Map_ReadsTheAliasedColumns_TrimsText_AndAcceptsNumbersAndTextTimes()
    {
        Assert.Equal(
            new TreatmentOrderDto("YL-1", new DateTime(2026, 11, 11, 10, 12, 0), "Theo dõi điện tim (giả lập)", "BS Giả Lập"),
            TreatmentOrderRepository.Map(Row(
                ("orderid", " YL-1 "), ("ORDEREDAT", new DateTime(2026, 11, 11, 10, 12, 0, DateTimeKind.Utc)), ("Content", " Theo dõi điện tim (giả lập) "),
                ("OrderedBy", " BS Giả Lập "))));

        var mapped = TreatmentOrderRepository.Map(Row(("OrderId", 12345L), ("OrderedAt", "11/11/2026 10:12"), ("Content", "Nội dung"), ("OrderedBy", " ")));
        Assert.Equal(new TreatmentOrderDto("12345", new DateTime(2026, 11, 11, 10, 12, 0), "Nội dung", null), mapped);
        Assert.Equal(DateTimeKind.Unspecified, mapped!.OrderedAt.Kind);
    }

    [Fact]
    public void RowsWithoutAnId_ATime_OrContent_AreDropped()
    {
        var at = new DateTime(2026, 11, 11, 10, 12, 0);
        Assert.Null(TreatmentOrderRepository.Map(Row(("OrderId", " "), ("OrderedAt", at), ("Content", "Nội dung"))));
        Assert.Null(TreatmentOrderRepository.Map(Row(("OrderId", "YL-1"), ("OrderedAt", null), ("Content", "Nội dung"))));
        Assert.Null(TreatmentOrderRepository.Map(Row(("OrderId", "YL-1"), ("OrderedAt", "không phải giờ"), ("Content", "Nội dung"))));
        Assert.Null(TreatmentOrderRepository.Map(Row(("OrderId", "YL-1"), ("OrderedAt", at), ("Content", null))));
        Assert.Null(TreatmentOrderRepository.Map(Row(("OrderId", "YL-1"), ("OrderedAt", at))));
    }

    [Fact]
    public void Query_IsOptional_ButMustBeOneSelectUsingThePatientCodeAndTheDateRange()
    {
        const string Valid = "SELECT A AS OrderId FROM V WHERE M = @PatientCode AND T >= @From AND T < @To";
        Assert.Equal((false, true), (new PatientInfoOptions().HasTreatmentOrderQuery, new PatientInfoOptions().HasValidTreatmentOrderQuery));
        Assert.Equal((true, true), (new PatientInfoOptions { TreatmentOrderQuery = Valid + ";" }.HasTreatmentOrderQuery, new PatientInfoOptions { TreatmentOrderQuery = Valid + ";" }.HasValidTreatmentOrderQuery));
        Assert.False(new PatientInfoOptions { TreatmentOrderQuery = "SELECT A FROM V WHERE T >= @From AND T < @To" }.HasValidTreatmentOrderQuery);
        Assert.False(new PatientInfoOptions { TreatmentOrderQuery = "SELECT A FROM V WHERE M = @PatientCode AND T >= @From" }.HasValidTreatmentOrderQuery);
        Assert.False(new PatientInfoOptions { TreatmentOrderQuery = "SELECT A FROM V WHERE M = @PatientCode AND T < @To" }.HasValidTreatmentOrderQuery);
        Assert.False(new PatientInfoOptions { TreatmentOrderQuery = Valid + "; DELETE FROM V" }.HasValidTreatmentOrderQuery);
        Assert.False(new PatientInfoOptions { TreatmentOrderQuery = "UPDATE V SET A = 1 WHERE M = @PatientCode AND T >= @From AND T < @To" }.HasValidTreatmentOrderQuery);
    }
}

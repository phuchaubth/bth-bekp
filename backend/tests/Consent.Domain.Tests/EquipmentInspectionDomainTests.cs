using Consent.Domain.Common;
using Consent.Domain.Equipment;

namespace Consent.Domain.Tests;

/// <summary>
/// Lịch kiểm định thiết bị (quyết định 74): tình trạng để nhắc (còn hạn, sắp đến hạn, quá hạn, không đạt, tạm ngưng), ghi kết quả
/// (đạt: hạn mới là ngày hiệu lực; không đạt: hạn là ngày kiểm định), kiểm tra ngày và độ dài chữ. Dữ liệu giả lập.
/// </summary>
public sealed class EquipmentInspectionDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 2, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 1);
    private static readonly RepairActor Recorder = new(Guid.NewGuid(), "Phòng VT-TBYT (giả lập)");

    private static InspectionSchedule Schedule(DateOnly due, int interval = 12) =>
        InspectionSchedule.Create(Guid.NewGuid(), InspectionKind.Verification, interval, due, null, Now);

    private static InspectionRecordDetails Pass(DateOnly performedOn, DateOnly? validUntil, string? organization = "Trung tâm kiểm định (giả lập)") =>
        new(performedOn, InspectionResult.Pass, validUntil, organization, "GCN-01/2026", null);

    [Fact]
    public void Create_ChecksAssetKindIntervalDate_TrimsNote()
    {
        var schedule = InspectionSchedule.Create(Guid.NewGuid(), InspectionKind.Calibration, 6, Today.AddMonths(2), "  Hiệu chuẩn tại chỗ  ", Now);
        Assert.Equal((InspectionKind.Calibration, 6, true, "Hiệu chuẩn tại chỗ"), (schedule.Kind, schedule.IntervalMonths, schedule.IsActive, schedule.Note));
        Assert.Null(schedule.LastResult);

        Assert.Equal("Chọn thiết bị.", Assert.Throws<DomainException>(() => InspectionSchedule.Create(Guid.Empty, InspectionKind.Verification, 12, Today, null, Now)).Message);
        Assert.Equal("Chọn loại kiểm định.", Assert.Throws<DomainException>(() => InspectionSchedule.Create(Guid.NewGuid(), (InspectionKind)9, 12, Today, null, Now)).Message);
        Assert.Equal("Chu kỳ từ 1 đến 120 tháng.", Assert.Throws<DomainException>(() => Schedule(Today, 0)).Message);
        Assert.Throws<DomainException>(() => Schedule(Today, 121));
        Assert.Equal("Hạn kiểm định không hợp lệ.", Assert.Throws<DomainException>(() => Schedule(new DateOnly(1999, 12, 31))).Message);
        Assert.Throws<DomainException>(() => InspectionSchedule.Create(Guid.NewGuid(), InspectionKind.Verification, 12, Today, new string('x', 501), Now));
    }

    [Theory]
    [InlineData(-1, InspectionState.Overdue)]
    [InlineData(0, InspectionState.DueSoon)]
    [InlineData(30, InspectionState.DueSoon)]
    [InlineData(31, InspectionState.Valid)]
    public void State_ByDaysLeft_WarnDays30(int daysLeft, InspectionState expected)
    {
        var schedule = Schedule(Today.AddDays(daysLeft));
        Assert.Equal(expected, schedule.State(Today, 30));
        Assert.Equal(daysLeft, schedule.DaysLeft(Today));
    }

    [Fact]
    public void State_PausedWins_FailedBeforeDates_ZeroWarnOnlyOverdue()
    {
        var schedule = Schedule(Today.AddDays(10));
        Assert.Equal(InspectionState.Valid, schedule.State(Today, 0));
        Assert.Equal(InspectionState.DueSoon, schedule.State(Today, 10));

        schedule.Record(new(Today, InspectionResult.Fail, null, "Trung tâm (giả lập)", null, "Sai số vượt mức"), Recorder, Today, Now);
        Assert.Equal(InspectionState.Failed, schedule.State(Today, 30));
        Assert.Equal(InspectionState.Failed, schedule.State(Today.AddDays(400), 30));

        schedule.Update(12, Today.AddYears(1), isActive: false, null, Now);
        Assert.Equal(InspectionState.Paused, schedule.State(Today, 30));
    }

    [Fact]
    public void Record_Pass_SetsNextDueToValidity_Fail_SetsDueToInspectionDay()
    {
        var schedule = Schedule(Today.AddDays(-5));
        var record = schedule.Record(Pass(Today.AddDays(-2), Today.AddDays(-2).AddMonths(12)), Recorder, Today, Now);
        Assert.Equal(
            (InspectionResult.Pass, Today.AddDays(-2).AddMonths(12), "Trung tâm kiểm định (giả lập)", "GCN-01/2026", "Phòng VT-TBYT (giả lập)"),
            (record.Result, record.ValidUntil, record.Organization, record.CertificateNumber, record.RecordedByName));
        Assert.Equal((schedule.Id, schedule.AssetId, InspectionKind.Verification), (record.ScheduleId, record.AssetId, record.Kind));
        Assert.Equal((Today.AddDays(-2).AddMonths(12), Today.AddDays(-2), InspectionResult.Pass, "GCN-01/2026"),
            (schedule.DueDate, schedule.LastPerformedOn, schedule.LastResult, schedule.LastCertificateNumber));
        Assert.Equal(InspectionState.Valid, schedule.State(Today, 30));

        // Không đạt: bỏ qua ngày hiệu lực gửi kèm; hạn là ngày kiểm định.
        var failed = schedule.Record(new(Today, InspectionResult.Fail, Today.AddYears(1), "Trung tâm (giả lập)", null, null), Recorder, Today, Now);
        Assert.Null(failed.ValidUntil);
        Assert.Equal((Today, InspectionResult.Fail, (string?)null), (schedule.DueDate, schedule.LastResult, schedule.LastCertificateNumber));

        // Đạt lại sau khi sửa: hết nhắc.
        schedule.Record(Pass(Today, Today.AddMonths(12)), Recorder, Today, Now);
        Assert.Equal(InspectionState.Valid, schedule.State(Today, 30));
    }

    [Fact]
    public void Record_ChecksDatesValidityOrganizationAndPause()
    {
        var schedule = Schedule(Today);
        string Error(InspectionRecordDetails details) => Assert.Throws<DomainException>(() => schedule.Record(details, Recorder, Today, Now)).Message;

        Assert.Equal("Ngày kiểm định không được sau hôm nay.", Error(Pass(Today.AddDays(1), Today.AddYears(1))));
        Assert.Equal("Nhập ngày hiệu lực đến (theo giấy chứng nhận).", Error(Pass(Today, null)));
        Assert.Equal("Hiệu lực đến phải sau ngày kiểm định, tối đa 10 năm.", Error(Pass(Today, Today)));
        Assert.Equal("Hiệu lực đến phải sau ngày kiểm định, tối đa 10 năm.", Error(Pass(Today, Today.AddYears(10).AddDays(1))));
        Assert.Equal("Nhập đơn vị thực hiện.", Error(Pass(Today, Today.AddYears(1), "  ")));
        Assert.Equal("Chọn kết quả Đạt hoặc Không đạt.", Error(new(Today, (InspectionResult)5, null, "Trung tâm (giả lập)", null, null)));
        Assert.Throws<DomainException>(() => schedule.Record(Pass(Today, Today.AddYears(1)) with { CertificateNumber = new string('9', 101) }, Recorder, Today, Now));
        Assert.Null(schedule.LastResult);

        schedule.Record(Pass(Today.AddDays(-1), Today.AddYears(1)), Recorder, Today, Now);
        Assert.Equal("Ngày kiểm định không được trước lần đã ghi gần nhất (30/11/2026).", Error(Pass(Today.AddDays(-2), Today.AddYears(1))));

        schedule.Update(12, schedule.DueDate, isActive: false, null, Now);
        Assert.Equal("Lịch kiểm định đang tạm ngưng: bật theo dõi lại trước khi ghi kết quả.", Error(Pass(Today, Today.AddYears(1))));
    }

    [Fact]
    public void Labels()
    {
        Assert.Equal(["Kiểm định", "Hiệu chuẩn", "Kiểm xạ"], Enum.GetValues<InspectionKind>().Select(InspectionSchedule.KindLabel));
        Assert.Equal(("Đạt", "Không đạt"), (InspectionSchedule.ResultLabel(InspectionResult.Pass), InspectionSchedule.ResultLabel(InspectionResult.Fail)));
    }
}

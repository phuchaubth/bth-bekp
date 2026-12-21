using Consent.Domain.Common;
using Consent.Domain.NursingReports;

namespace Consent.Domain.Tests;

/// <summary>Báo cáo điều dưỡng hằng ngày (quyết định 31): nháp → gửi (khóa) → Phòng Điều dưỡng mở lại.</summary>
public sealed class NursingReportTests
{
    private static readonly Guid Department = Guid.NewGuid();
    private static readonly Guid Nurse = Guid.NewGuid();
    private static readonly Guid NursingOffice = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 11, 16, 1, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Day = new(2026, 11, 16);

    [Fact]
    public void NewReport_IsADraft_WithTrimmedNotes()
    {
        var report = NursingDailyReport.Create(Department, Day, """{"values":{"nurses":18}}""", "  Không có bất thường (giả lập)  ", Nurse, Now);

        Assert.Equal(NursingReportStatus.Draft, report.Status);
        Assert.False(report.IsSubmitted);
        Assert.Equal("Không có bất thường (giả lập)", report.Notes);
        Assert.Equal(Nurse, report.CreatedByUserId);
        Assert.Equal(Nurse, report.UpdatedByUserId);
        Assert.Null(report.SubmittedAtUtc);
    }

    [Fact]
    public void BlankNotes_AreStoredAsNull()
    {
        var report = NursingDailyReport.Create(Department, Day, "{}", "   ", Nurse, Now);

        Assert.Null(report.Notes);
    }

    [Fact]
    public void SubmittedReport_IsLocked_UntilTheNursingOfficeReopensItWithAReason()
    {
        var report = NursingDailyReport.Create(Department, Day, "{}", null, Nurse, Now);
        report.Submit(Nurse, Now.AddMinutes(5));

        Assert.True(report.IsSubmitted);
        Assert.Equal(Now.AddMinutes(5), report.SubmittedAtUtc);
        Assert.Throws<DomainException>(() => report.Update("{}", "sửa sau khi gửi", Nurse, Now.AddMinutes(6)));
        Assert.Throws<DomainException>(() => report.Submit(Nurse, Now.AddMinutes(6)));
        Assert.Throws<DomainException>(() => report.Reopen("  ", NursingOffice, Now.AddMinutes(7)));
        Assert.Throws<DomainException>(() => report.Reopen(new string('x', NursingDailyReport.ReopenReasonMaxLength + 1), NursingOffice, Now));

        report.Reopen(" Sai số NB hiện tại ", NursingOffice, Now.AddMinutes(8));

        Assert.Equal(NursingReportStatus.Draft, report.Status);
        Assert.Equal("Sai số NB hiện tại", report.ReopenReason);
        Assert.Equal(NursingOffice, report.ReopenedByUserId);
        report.Update("""{"values":{"nurses":17}}""", null, Nurse, Now.AddMinutes(9));
        report.Submit(Nurse, Now.AddMinutes(10));
        Assert.Equal(Now.AddMinutes(10), report.SubmittedAtUtc);
    }

    [Fact]
    public void Draft_CannotBeReopened()
    {
        var report = NursingDailyReport.Create(Department, Day, "{}", null, Nurse, Now);

        Assert.Throws<DomainException>(() => report.Reopen("lý do", NursingOffice, Now));
    }

    [Fact]
    public void InvalidContent_IsRejected()
    {
        Assert.Throws<DomainException>(() => NursingDailyReport.Create(Guid.Empty, Day, "{}", null, Nurse, Now));
        Assert.Throws<DomainException>(() => NursingDailyReport.Create(Department, Day, " ", null, Nurse, Now));
        Assert.Throws<DomainException>(() => NursingDailyReport.Create(
            Department, Day, "{}", new string('x', NursingDailyReport.NotesMaxLength + 1), Nurse, Now));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(NursingReportDepartment.MaxBedCount + 1)]
    public void BedCount_MustBeInRange(int beds)
    {
        Assert.Throws<DomainException>(() => NursingReportDepartment.Create(Department, beds, Now));
        var department = NursingReportDepartment.Create(Department, 48, Now);
        Assert.Throws<DomainException>(() => department.SetBedCount(beds, Now));
        Assert.Equal(48, department.BedCount);
    }

    [Fact]
    public void ReportingDepartment_KeepsTheOfficeOrder_AndOnlyAChangeTouchesItsTimestamp()
    {
        Assert.Equal(0, NursingReportDepartment.Create(Department, 48, Now).SortOrder);
        var department = NursingReportDepartment.Create(Department, 48, Now, sortOrder: 3);
        Assert.Equal((3, Now), (department.SortOrder, department.UpdatedAtUtc));

        department.SetSortOrder(3, Now.AddHours(1));
        Assert.Equal((3, Now), (department.SortOrder, department.UpdatedAtUtc));

        department.SetSortOrder(1, Now.AddHours(2));
        Assert.Equal((1, Now.AddHours(2)), (department.SortOrder, department.UpdatedAtUtc));

        department.SetSortOrder(0, Now.AddHours(3));
        Assert.Equal(0, department.SortOrder);
    }

    [Fact]
    public void ReportingDepartment_SortOrder_CannotBeNegative()
    {
        Assert.Throws<DomainException>(() => NursingReportDepartment.Create(Department, 48, Now, sortOrder: -1));
        var department = NursingReportDepartment.Create(Department, 48, Now, sortOrder: 2);

        Assert.Throws<DomainException>(() => department.SetSortOrder(-1, Now.AddHours(1)));
        Assert.Equal((2, Now), (department.SortOrder, department.UpdatedAtUtc));
    }

    /// <summary>Quyết định 131: mỗi khoa có mẫu báo cáo riêng; khoa cài từ trước là mẫu Lâm sàng, không có trong bảng của mẫu Khám bệnh.</summary>
    [Fact]
    public void ReportingDepartment_UsesTheClinicalForm_UnlessTheOfficeChoosesAnother()
    {
        var department = NursingReportDepartment.Create(Department, 48, Now);
        Assert.Equal((NursingReportFormKind.Clinical, false), (department.FormKind, department.ListedInOutpatientTables));

        // Không đổi gì thì không đổi thời điểm cập nhật.
        department.SetFormKind(NursingReportFormKind.Clinical, Now.AddHours(1));
        department.SetListedInOutpatientTables(false, Now.AddHours(1));
        Assert.Equal(Now, department.UpdatedAtUtc);

        department.SetListedInOutpatientTables(true, Now.AddHours(2));
        Assert.Equal((true, Now.AddHours(2)), (department.ListedInOutpatientTables, department.UpdatedAtUtc));
        department.SetFormKind(NursingReportFormKind.DayTreatment, Now.AddHours(3));
        Assert.Equal(
            (NursingReportFormKind.DayTreatment, true, Now.AddHours(3)),
            (department.FormKind, department.ListedInOutpatientTables, department.UpdatedAtUtc));

        var created = NursingReportDepartment.Create(Department, 0, Now, 2, NursingReportFormKind.DayTreatment, listedInOutpatientTables: true);
        Assert.Equal((NursingReportFormKind.DayTreatment, true, 2), (created.FormKind, created.ListedInOutpatientTables, created.SortOrder));
    }

    [Fact]
    public void OutpatientDepartment_IsNeverARowOfItsOwnTables_AndAnUnknownFormIsRefused()
    {
        var department = NursingReportDepartment.Create(Department, 48, Now, listedInOutpatientTables: true);

        // Chuyển sang mẫu Khám bệnh: khoa tự ra khỏi bảng, không đặt lại vào bảng được.
        department.SetFormKind(NursingReportFormKind.Outpatient, Now.AddHours(1));
        Assert.Equal((NursingReportFormKind.Outpatient, false), (department.FormKind, department.ListedInOutpatientTables));
        Assert.Throws<DomainException>(() => department.SetListedInOutpatientTables(true, Now.AddHours(2)));
        department.SetListedInOutpatientTables(false, Now.AddHours(2));
        Assert.Equal((false, Now.AddHours(1)), (department.ListedInOutpatientTables, department.UpdatedAtUtc));
        Assert.Throws<DomainException>(
            () => NursingReportDepartment.Create(Department, 0, Now, 0, NursingReportFormKind.Outpatient, listedInOutpatientTables: true));

        Assert.Throws<DomainException>(() => department.SetFormKind((NursingReportFormKind)9, Now.AddHours(3)));
        Assert.Throws<DomainException>(() => NursingReportDepartment.Create(Department, 0, Now, 0, (NursingReportFormKind)9));
        Assert.Equal((NursingReportFormKind.Outpatient, Now.AddHours(1)), (department.FormKind, department.UpdatedAtUtc));
    }

    [Fact]
    public void Statistics_KeepTheirSourceAndWhoUpdatedThem()
    {
        var statistics = NursingDailyStatistics.Create(Day, """{"hospital":{"outpatientVisits":12}}""", NursingStatisticsSource.His, NursingOffice, Now);
        statistics.Set("""{"hospital":{"outpatientVisits":15}}""", NursingStatisticsSource.Manual, Nurse, Now.AddHours(1));

        Assert.Equal(NursingStatisticsSource.Manual, statistics.Source);
        Assert.Equal(Nurse, statistics.UpdatedByUserId);
        Assert.Equal(Now.AddHours(1), statistics.UpdatedAtUtc);
        Assert.Throws<DomainException>(() => statistics.Set(" ", NursingStatisticsSource.His, Nurse, Now));
    }

    [Fact]
    public void DepartmentStatistics_BelongToOneDepartmentAndDay_AndKeepWhoEnteredThem()
    {
        var statistics = NursingDepartmentStatistics.Create(
            Department, Day, """{"hospital":{},"waitingAdmission":{}}""", Nurse, Now);
        statistics.Set("""{"hospital":{"outpatientVisits":15}}""", NursingOffice, Now.AddHours(1));

        Assert.Equal(Department, statistics.DepartmentId);
        Assert.Equal(Day, statistics.ReportDate);
        Assert.Equal("""{"hospital":{"outpatientVisits":15}}""", statistics.ValuesJson);
        Assert.Equal(NursingOffice, statistics.UpdatedByUserId);
        Assert.Equal(Now.AddHours(1), statistics.UpdatedAtUtc);
        Assert.Throws<DomainException>(() => NursingDepartmentStatistics.Create(Guid.Empty, Day, "{}", Nurse, Now));
        Assert.Throws<DomainException>(() => statistics.Set(" ", Nurse, Now));
        Assert.Throws<DomainException>(() => statistics.Set(new string('1', NursingDepartmentStatistics.ValuesMaxLength + 1), Nurse, Now));
        Assert.Throws<DomainException>(() => statistics.Set("{}", Guid.Empty, Now));
    }
}

namespace Consent.Application.NursingReports;

/// <summary>
/// Số NB chưa có giường của từng khoa trong một ngày, dùng chung cho bảng tổng hợp và dashboard (quyết định 191).
/// </summary>
public static class NursingNoBed
{
    /// <summary>Phiên bản mẫu mà từ đó số này lấy từ báo cáo của Khoa Khám bệnh.</summary>
    public const int FromOutpatientVersion = 6;

    /// <summary>
    /// Từ các báo cáo <b>đã gửi</b> của ngày: khoa có dòng trong bảng "chưa có giường" của Khoa Khám bệnh thì lấy số của bảng (ô trống
    /// tính 0), kể cả khi khoa đó chưa gửi báo cáo. Báo cáo Khám bệnh gửi bằng mẫu cũ, hoặc khoa không có trong bảng, thì lấy số khoa
    /// tự nhập trước đây để số của ngày cũ không đổi. Khoa không có số nào thì không có trong kết quả hoặc là <c>null</c>.
    /// </summary>
    public static IReadOnlyDictionary<Guid, int?> ByDepartment(IReadOnlyCollection<(Guid DepartmentId, NursingReportFigures Figures)> submitted)
    {
        ArgumentNullException.ThrowIfNull(submitted);
        var result = submitted.ToDictionary(r => r.DepartmentId, r => OwnNumber(r.Figures));
        var wards = submitted
            .Where(r => r.Figures.Version >= FromOutpatientVersion)
            .SelectMany(r => r.Figures.Wards)
            .GroupBy(w => w.DepartmentId);
        foreach (var ward in wards)
        {
            result[ward.Key] = ward.Sum(w => w.NoBed ?? 0);
        }

        return result;
    }

    /// <summary>Số khoa tự nhập: báo cáo mẫu cũ để trống tính 0; mẫu từ quyết định 191 không còn dòng này nên để trống.</summary>
    private static int? OwnNumber(NursingReportFigures figures) =>
        figures.Value(NursingReportForm.NoBedKey)
        ?? (figures.Version < FromOutpatientVersion && figures.Definition.ValueKeys.Contains(NursingReportForm.NoBedKey) ? 0 : null);
}

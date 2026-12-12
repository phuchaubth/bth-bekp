using Consent.Application.Attendance;
using Consent.Domain.Attendance;

namespace Consent.Application.Tests.Fakes;

/// <summary>
/// Kho đề nghị làm thêm giờ trong bộ nhớ (quyết định 81d): điều kiện để trống là không lọc, danh sách rỗng không khớp gì; theo ngày,
/// giờ bắt đầu, mã như kho thật.
/// </summary>
internal sealed class InMemoryOvertimeRepository(InMemoryStore store) : IOvertimeRepository
{
    public Task<OvertimeRequest?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.OvertimeRequests.FirstOrDefault(r => r.Id == id));

    public Task<IReadOnlyList<OvertimeRequest>> ListAsync(OvertimeSearch search, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        return Task.FromResult<IReadOnlyList<OvertimeRequest>>(
        [
            .. store.OvertimeRequests
                .Where(r => search.Ids is not { } ids || ids.Contains(r.Id))
                .Where(r => search.UserIds is not { } users || users.Contains(r.UserId))
                .Where(r => search.DepartmentIds is not { } departments || departments.Contains(r.DepartmentId))
                .Where(r => search.Statuses is not { } statuses || statuses.Contains(r.Status))
                .Where(r => search.From is not { } from || r.Date >= from)
                .Where(r => search.To is not { } to || r.Date <= to)
                .OrderBy(r => r.Date)
                .ThenBy(r => r.StartTime)
                .ThenBy(r => r.Id),
        ]);
    }

    public void Add(OvertimeRequest request) => store.OvertimeRequests.Add(request);
}

/// <summary>Bộ dựng PDF bảng tổng hợp làm thêm giờ giả: giữ lại tài liệu đã dựng.</summary>
internal sealed class CapturingOvertimeSummaryPdf : IOvertimeSummaryPdfRenderer
{
    public List<OvertimeSummaryDocument> Documents { get; } = [];

    public OvertimeSummaryDocument Last => Documents[^1];

    public byte[] Render(OvertimeSummaryDocument document)
    {
        Documents.Add(document);
        return "%PDF-overtime"u8.ToArray();
    }
}

/// <summary>Bộ ghi Excel bảng tổng hợp làm thêm giờ giả: giữ lại tài liệu đã ghi.</summary>
internal sealed class CapturingOvertimeSummaryWorkbook : IOvertimeSummaryWorkbookWriter
{
    public List<OvertimeSummaryDocument> Documents { get; } = [];

    public OvertimeSummaryDocument Last => Documents[^1];

    public byte[] Write(OvertimeSummaryDocument document)
    {
        Documents.Add(document);
        return "PK-overtime"u8.ToArray();
    }
}

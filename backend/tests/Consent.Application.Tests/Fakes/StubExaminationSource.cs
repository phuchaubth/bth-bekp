using Consent.Application.Abstractions;

namespace Consent.Application.Tests.Fakes;

/// <summary>Giờ khám trên HIS giả lập (giờ bệnh viện).</summary>
public sealed class StubExaminationSource : IExaminationSource
{
    public Dictionary<string, DateTime> Started { get; } = [];

    /// <summary>HIS lỗi.</summary>
    public bool Fails { get; set; }

    public bool IsAvailable => true;

    public Task<IReadOnlyList<ExternalExamination>?> FindAsync(IReadOnlyCollection<string> encounterNos, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ExternalExamination>?>(Fails
            ? null
            : [.. encounterNos.Where(Started.ContainsKey).Select(n => new ExternalExamination(n, Started[n], "BS-GL", null))]);
}

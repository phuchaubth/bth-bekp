using Consent.Application.SampleRegistrations;
using Consent.Domain.SampleRegistrations;
using Consent.Shared;

namespace Consent.Application.Tests.Fakes;

/// <summary>Danh mục đơn vị gửi mẫu trong bộ nhớ (quyết định 118).</summary>
internal sealed class InMemorySampleUnitRepository(InMemoryStore store) : ISampleUnitRepository
{
    public void Add(SampleUnit unit) => store.SampleUnits.Add(unit);

    public Task<SampleUnit?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.SampleUnits.Find(u => u.Id == id));

    public Task<IReadOnlyList<SampleUnit>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SampleUnit>>([.. store.SampleUnits]);

    public Task<bool> CodeExistsAsync(string code, Guid? exceptId, CancellationToken cancellationToken) =>
        Task.FromResult(store.SampleUnits.Exists(u => u.Code == code && u.Id != exceptId));

    public Task<IReadOnlyDictionary<Guid, int>> CountAccountsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, int>>(store.Users
            .Where(u => !u.IsDeleted && u.SampleUnitId is not null)
            .GroupBy(u => u.SampleUnitId!.Value)
            .ToDictionary(g => g.Key, g => g.Count()));
}

/// <summary>
/// Phiếu đăng ký gửi mẫu trong bộ nhớ, lọc như kho thật: từ khóa khớp số phiếu, họ tên có mọi chữ của từ khóa (không phân biệt hoa
/// thường; không phân biệt dấu chỉ kiểm tra được trên SQL Server thật) hoặc nguyên số căn cước, số hộ chiếu.
/// </summary>
internal sealed class InMemorySampleRegistrationRepository(InMemoryStore store) : ISampleRegistrationRepository
{
    public void Add(SampleRegistration registration) => store.SampleRegistrations.Add(registration);

    public Task<SampleRegistration?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(store.SampleRegistrations.Find(r => r.Id == id));

    public Task<SampleRegistration?> GetByNumberAsync(string number, CancellationToken cancellationToken) =>
        Task.FromResult(store.SampleRegistrations.Find(r => string.Equals(r.Number, number, StringComparison.Ordinal)));

    public Task<IReadOnlyList<SampleRegistration>> ListByNumberSuffixAsync(string suffix, Guid? unitId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SampleRegistration>>([.. store.SampleRegistrations
            .Where(r => r.Number.EndsWith(suffix, StringComparison.Ordinal) && (unitId is null || r.SampleUnitId == unitId))
            .OrderBy(r => r.Number, StringComparer.Ordinal)
            .Take(2)]);

    public Task<PagedResult<SampleRegistration>> SearchAsync(
        SampleRegistrationSearch search, int page, int pageSize, CancellationToken cancellationToken)
    {
        var all = Filter(search)
            .OrderByDescending(r => r.CreatedAtUtc)
            .ThenByDescending(r => r.Number, StringComparer.Ordinal)
            .ToList();
        return Task.FromResult(new PagedResult<SampleRegistration>([.. all.Skip((page - 1) * pageSize).Take(pageSize)], page, pageSize, all.Count));
    }

    public Task<int> CountAsync(SampleRegistrationSearch search, CancellationToken cancellationToken) =>
        Task.FromResult(Filter(search).Count());

    public Task<IReadOnlyList<SampleRegistration>> ListForOutputAsync(
        SampleRegistrationSearch search, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SampleRegistration>>([.. Filter(search)
            .OrderBy(r => store.SampleUnits.Find(u => u.Id == r.SampleUnitId)?.Code, StringComparer.Ordinal)
            .ThenBy(r => r.CreatedAtUtc)
            .ThenBy(r => r.Number, StringComparer.Ordinal)
            .Take(take)]);

    public Task<SampleAccount?> GetAccountAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(store.Users.Find(u => u.Id == userId && u.IsActive && !u.IsDeleted) is { } user
            ? new SampleAccount(user.FullName, user.SampleUnitId)
            : null);

    private IEnumerable<SampleRegistration> Filter(SampleRegistrationSearch search)
    {
        store.LastSampleSearch = search;
        var citizenId = SampleRegistration.LooksLikeCitizenId(search.Keyword) ? SampleRegistration.NormalizeCitizenId(search.Keyword) : null;
        return store.SampleRegistrations
            .Where(r => search.UnitId is null || r.SampleUnitId == search.UnitId)
            .Where(r => search.FromUtc is null || r.CreatedAtUtc >= search.FromUtc)
            .Where(r => search.ToUtc is null || r.CreatedAtUtc < search.ToUtc)
            .Where(r => search.State switch
            {
                SampleRegistrationState.Active => !r.IsCancelled,
                SampleRegistrationState.Cancelled => r.IsCancelled,
                SampleRegistrationState.Pending => !r.IsCancelled && !r.IsReceived && r.CreatedAtUtc >= search.ExpiredBeforeUtc,
                SampleRegistrationState.Expired => !r.IsCancelled && !r.IsReceived && r.CreatedAtUtc < search.ExpiredBeforeUtc,
                SampleRegistrationState.Received => !r.IsCancelled && r.IsReceived,
                _ => true,
            })
            .Where(r => search.Keyword is not { } keyword
                || r.Number.Contains(keyword, StringComparison.Ordinal)
                || keyword.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                    .All(word => r.FullName.Contains(word, StringComparison.OrdinalIgnoreCase))
                || (citizenId is not null && r.CitizenId == citizenId));
    }
}

internal sealed class SequentialSampleNumbers : ISampleRegistrationNumberGenerator
{
    private long _next;

    public Task<string> NextAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
        Task.FromResult($"CLS-{nowUtc.Year}-{Interlocked.Increment(ref _next):000000}");
}

/// <summary>Bộ in PDF giả: giữ lại nội dung lần in gần nhất để kiểm tra.</summary>
internal sealed class CapturingSampleRegistrationPdf : ISampleRegistrationPdfRenderer
{
    public SampleRegistrationPdfDocument? Last { get; private set; }

    public byte[] Render(SampleRegistrationPdfDocument document)
    {
        Last = document;
        return [0x25, 0x50, 0x44, 0x46];
    }
}

/// <summary>Bộ in danh sách PDF giả (quyết định 119): giữ lại nội dung lần xuất gần nhất để kiểm tra.</summary>
internal sealed class CapturingSampleRegistrationListPdf : ISampleRegistrationListPdfRenderer
{
    public SampleRegistrationListPdfDocument? Last { get; private set; }

    public byte[] Render(SampleRegistrationListPdfDocument document)
    {
        Last = document;
        return [0x25, 0x50, 0x44, 0x46];
    }
}

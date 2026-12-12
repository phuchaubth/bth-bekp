using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Application.ConsentForms;
using Consent.Application.SampleRegistrations;
using Consent.Domain.SampleRegistrations;
using Consent.Persistence.Configurations;
using Consent.Shared;
using Microsoft.EntityFrameworkCore;

namespace Consent.Persistence.Repositories;

internal sealed class SampleUnitRepository(ConsentDbContext db) : ISampleUnitRepository
{
    public void Add(SampleUnit unit) => db.SampleUnits.Add(unit);

    public Task<SampleUnit?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.SampleUnits.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public async Task<IReadOnlyList<SampleUnit>> ListAsync(CancellationToken cancellationToken) =>
        await db.SampleUnits.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> CodeExistsAsync(string code, Guid? exceptId, CancellationToken cancellationToken) =>
        db.SampleUnits.AnyAsync(u => u.Code == code && (exceptId == null || u.Id != exceptId), cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, int>> CountAccountsAsync(CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking()
            .Where(u => u.DeletedAtUtc == null && u.SampleUnitId != null)
            .GroupBy(u => u.SampleUnitId!.Value)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken)
            .ConfigureAwait(false);
}

internal sealed class SampleRegistrationRepository(ConsentDbContext db, IBlindIndexer blindIndexer) : ISampleRegistrationRepository
{
    public void Add(SampleRegistration registration) => db.SampleRegistrations.Add(registration);

    public Task<SampleRegistration?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.SampleRegistrations.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<SampleRegistration?> GetByNumberAsync(string number, CancellationToken cancellationToken) =>
        db.SampleRegistrations.AsNoTracking().FirstOrDefaultAsync(r => r.Number == number, cancellationToken);

    public async Task<IReadOnlyList<SampleRegistration>> ListByNumberSuffixAsync(
        string suffix, Guid? unitId, CancellationToken cancellationToken) =>
        await db.SampleRegistrations.AsNoTracking()
            .Where(r => r.Number.EndsWith(suffix) && (unitId == null || r.SampleUnitId == unitId))
            .OrderBy(r => r.Number)
            .Take(2)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<PagedResult<SampleRegistration>> SearchAsync(
        SampleRegistrationSearch search, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = Filter(search);
        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await query
            .OrderByDescending(r => r.CreatedAtUtc)
            .ThenByDescending(r => r.Number)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return new PagedResult<SampleRegistration>(items, page, pageSize, total);
    }

    public Task<int> CountAsync(SampleRegistrationSearch search, CancellationToken cancellationToken) =>
        Filter(search).CountAsync(cancellationToken);

    public async Task<IReadOnlyList<SampleRegistration>> ListForOutputAsync(
        SampleRegistrationSearch search, int take, CancellationToken cancellationToken) =>
        await Filter(search)
            .OrderBy(r => db.SampleUnits.Where(u => u.Id == r.SampleUnitId).Select(u => u.Code).FirstOrDefault())
            .ThenBy(r => r.CreatedAtUtc)
            .ThenBy(r => r.Number)
            .Take(take)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<SampleAccount?> GetAccountAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Users.AsNoTracking()
            .Where(u => u.Id == userId && u.IsActive && u.DeletedAtUtc == null)
            .Select(u => new SampleAccount(u.FullName, u.SampleUnitId))
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Bộ lọc: đơn vị, khoảng giờ lập, trạng thái, từ khóa. Từ khóa khớp số phiếu, họ tên có đủ mọi chữ của từ khóa (thứ tự nào cũng
    /// được, không phân biệt dấu, như tìm phiếu đồng thuận ở quyết định 116), hoặc số căn cước, số hộ chiếu (qua chỉ mục mù). Trạng
    /// thái chờ nhận mẫu, quá hạn (quyết định 119) tính theo mốc hạn nhận mẫu của bộ lọc: phiếu chưa nhận mẫu lập trước mốc là quá hạn.
    /// </summary>
    private IQueryable<SampleRegistration> Filter(SampleRegistrationSearch search)
    {
        ArgumentNullException.ThrowIfNull(search);
        var query = db.SampleRegistrations.AsNoTracking();
        if (search.UnitId is { } unitId)
        {
            query = query.Where(r => r.SampleUnitId == unitId);
        }

        if (search.FromUtc is { } fromUtc)
        {
            query = query.Where(r => r.CreatedAtUtc >= fromUtc);
        }

        if (search.ToUtc is { } toUtc)
        {
            query = query.Where(r => r.CreatedAtUtc < toUtc);
        }

        var expiredBefore = search.ExpiredBeforeUtc;
        query = search.State switch
        {
            SampleRegistrationState.Active => query.Where(r => r.CancelledAtUtc == null),
            SampleRegistrationState.Cancelled => query.Where(r => r.CancelledAtUtc != null),
            SampleRegistrationState.Pending =>
                query.Where(r => r.CancelledAtUtc == null && r.ReceivedAtUtc == null && r.CreatedAtUtc >= expiredBefore),
            SampleRegistrationState.Expired =>
                query.Where(r => r.CancelledAtUtc == null && r.ReceivedAtUtc == null && r.CreatedAtUtc < expiredBefore),
            SampleRegistrationState.Received => query.Where(r => r.CancelledAtUtc == null && r.ReceivedAtUtc != null),
            _ => query,
        };

        if (search.Keyword is { } keyword)
        {
            var citizenIdHash = SampleRegistration.LooksLikeCitizenId(keyword)
                ? blindIndexer.Compute(SampleRegistration.NormalizeCitizenId(keyword)!)
                : null;
            var named = db.SampleRegistrations.AsNoTracking();
            foreach (var word in ConsentFormFilters.NameWords(keyword))
            {
                named = named.Where(r => r.FullName.Contains(word));
            }

            var namedIds = named.Select(r => r.Id);
            query = query.Where(r => r.Number.Contains(keyword)
                || namedIds.Contains(r.Id)
                || (citizenIdHash != null && EF.Property<string?>(r, PatientConfiguration.CitizenIdHash) == citizenIdHash));
        }

        return query;
    }
}

/// <summary>Số phiếu <c>CLS-{năm}-{số thứ tự}</c>, số thứ tự lấy từ sequence của SQL Server.</summary>
internal sealed class SampleRegistrationNumberGenerator(ConsentDbContext db) : ISampleRegistrationNumberGenerator
{
    public const string SequenceName = "SampleRegistrationNumbers";

    public async Task<string> NextAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken)
    {
        // Như số phiếu đồng thuận: không ghép thêm toán tử LINQ, SQL Server không cho NEXT VALUE FOR trong truy vấn con.
        var values = await db.Database
            .SqlQuery<long>($"SELECT NEXT VALUE FOR dbo.SampleRegistrationNumbers AS [Value]")
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var year = nowUtc.ToOffset(ConsentFormService.VietnamOffset).Year;
        return $"CLS-{year}-{values.Single().ToString(SampleRegistration.NumberSequenceFormat, CultureInfo.InvariantCulture)}";
    }
}

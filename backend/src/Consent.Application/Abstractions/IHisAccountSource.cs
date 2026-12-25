namespace Consent.Application.Abstractions;

/// <summary>Một tài khoản đăng nhập HIS (quyết định 149). <c>IsActive</c> là null khi HIS không cho biết.</summary>
public sealed record ExternalHisAccount(string AccountName, string? FullName, string? EmployeeCode, string? Department, bool? IsActive);

/// <summary>Một bảng quyền như HIS trả về: tên cột, các dòng; <c>Truncated</c> là còn dòng chưa lấy vì quá nhiều.</summary>
public sealed record ExternalHisPermissionTable(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string?>> Rows, bool Truncated);

public enum HisAccountSourceStatus
{
    Found,

    /// <summary>API thông tin người bệnh chưa cấu hình phần tài khoản HIS, hoặc còn bản cũ.</summary>
    NotConfigured,

    /// <summary>Không lấy được (lỗi mạng, quá thời gian, CSDL bệnh viện lỗi, phản hồi lạ).</summary>
    Unavailable,

    /// <summary>Phần mềm không đọc HIS qua API thông tin người bệnh.</summary>
    Disabled,
}

public sealed record HisAccountSourceResult<T>(HisAccountSourceStatus Status, IReadOnlyList<T> Items);

/// <summary>Tài khoản HIS và quyền của từng tài khoản: chỉ đọc, chỉ qua API thông tin người bệnh (quyết định 149).</summary>
public interface IHisAccountSource
{
    Task<HisAccountSourceResult<ExternalHisAccount>> ListAsync(CancellationToken cancellationToken);

    Task<HisAccountSourceResult<ExternalHisPermissionTable>> GetPermissionsAsync(string accountName, CancellationToken cancellationToken);
}

namespace Consent.Infrastructure.PatientSource;

/// <summary>
/// Nguồn thông tin hành chính người bệnh (mục <c>PatientSource</c>): <c>Api</c> gọi dịch vụ riêng "API thông tin người bệnh"
/// (PatientInfo.Api); <c>Database</c> (quyết định 103) đọc thẳng các view bệnh viện tạo trên CSDL chung bằng tài khoản SQL chỉ
/// đọc, câu truy vấn đặt bằng biến môi trường như PatientInfo.Api.
/// </summary>
public sealed class PatientSourceOptions
{
    public const string SectionName = "PatientSource";

    public const string NoneProvider = "None";

    public const string ApiProvider = "Api";

    public const string DatabaseProvider = "Database";

    public const int MinimumApiKeyLength = 32;

    /// <summary><c>None</c> (mặc định, tắt), <c>Api</c> hoặc <c>Database</c>.</summary>
    public string Provider { get; set; } = NoneProvider;

    /// <summary>Địa chỉ gốc của API, ví dụ <c>https://thongtinbn.benhvien.local/</c>. Bắt buộc HTTPS, trừ khi cùng máy (localhost).</summary>
    public string? BaseUrl { get; set; }

    /// <summary>Khóa API gửi trong header <c>X-Api-Key</c>: chỉ đặt bằng biến môi trường <c>PatientSource__ApiKey</c>.</summary>
    public string? ApiKey { get; set; }

    public bool IsApi => string.Equals(Provider, ApiProvider, StringComparison.OrdinalIgnoreCase);

    public bool IsDatabase => string.Equals(Provider, DatabaseProvider, StringComparison.OrdinalIgnoreCase);

    /// <summary>Đã bật nguồn thông tin người bệnh (qua API hoặc đọc thẳng CSDL chung).</summary>
    public bool IsEnabled => IsApi || IsDatabase;

    public bool IsKnownProvider => IsEnabled || string.Equals(Provider, NoneProvider, StringComparison.OrdinalIgnoreCase);

    public bool HasValidBaseUrl =>
        Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
        && string.IsNullOrEmpty(uri.UserInfo);

    public bool HasValidApiKey => ApiKey is { Length: >= MinimumApiKeyLength };

    // ---- Provider = Database (quyết định 103): cùng tên và cùng quy tắc với mục PatientInfo của PatientInfo.Api. ----

    /// <summary>
    /// Chuỗi kết nối tới CSDL chung có các view đọc sang HIS: chỉ đặt bằng biến môi trường <c>PatientSource__ConnectionString</c>,
    /// tài khoản SQL chỉ có quyền SELECT trên các view cần dùng.
    /// </summary>
    public string? ConnectionString { get; set; }

    /// <summary>Câu SELECT một người bệnh, tham số <c>@PatientCode</c>/<c>@CitizenId</c> (như <c>PatientInfo__Query</c>).</summary>
    public string? Query { get; set; }

    /// <summary>
    /// Tùy chọn: lượt tiếp nhận, tham số <c>@PatientCode</c>/<c>@CitizenId</c>, <c>@From</c>, <c>@To</c>; dùng thêm
    /// <c>@FullName</c>, <c>@BirthYear</c> (kèm cột PatientCode, FullName, BirthYear hoặc DateOfBirth) thì gợi ý được lượt theo
    /// họ tên (quyết định 126), như <c>PatientInfo__EncounterQuery</c>.
    /// </summary>
    public string? EncounterQuery { get; set; }

    /// <summary>Tùy chọn: số liệu trong ngày cho bảng tổng hợp điều dưỡng, tham số <c>@From</c>, <c>@To</c>.</summary>
    public string? DailyStatisticsQuery { get; set; }

    /// <summary>Tùy chọn: danh mục khoa/phòng (cột Code, Name), không tham số.</summary>
    public string? DepartmentQuery { get; set; }

    /// <summary>
    /// Tùy chọn (quyết định 135): y lệnh điều trị của một người bệnh, tham số <c>@PatientCode</c>, <c>@From</c>, <c>@To</c>; cột
    /// OrderId, OrderedAt, Content, OrderedBy, như <c>PatientInfo__TreatmentOrderQuery</c>.
    /// </summary>
    public string? TreatmentOrderQuery { get; set; }

    /// <summary>Thời gian chờ tối đa của câu truy vấn (giây).</summary>
    public int QueryTimeoutSeconds { get; set; } = 10;

    private static readonly string[] DefaultMaleValues = ["Nam", "M", "Male", "1"];

    private static readonly string[] DefaultFemaleValues = ["Nữ", "Nu", "F", "Female", "0", "2"];

    /// <summary>Giá trị cột Gender hiểu là Nam / Nữ; đặt cấu hình thì thay hẳn mặc định (như PatientInfo.Api).</summary>
    public string[] MaleValues { get; set; } = [];

    public string[] FemaleValues { get; set; } = [];

    public IReadOnlyList<string> EffectiveMaleValues => MaleValues.Length > 0 ? MaleValues : DefaultMaleValues;

    public IReadOnlyList<string> EffectiveFemaleValues => FemaleValues.Length > 0 ? FemaleValues : DefaultFemaleValues;

    public bool HasUnambiguousGenderValues =>
        !EffectiveMaleValues.Intersect(EffectiveFemaleValues, StringComparer.OrdinalIgnoreCase).Any();

    public bool HasConnectionString => !string.IsNullOrWhiteSpace(ConnectionString);

    /// <summary>Câu tra người bệnh: một câu SELECT dùng @PatientCode và/hoặc @CitizenId.</summary>
    public bool HasValidQuery =>
        IsSingleSelect(Query, out var query)
        && (query.Contains("@PatientCode", StringComparison.OrdinalIgnoreCase) || query.Contains("@CitizenId", StringComparison.OrdinalIgnoreCase));

    public bool HasEncounterQuery => !string.IsNullOrWhiteSpace(EncounterQuery);

    public bool HasValidEncounterQuery =>
        !HasEncounterQuery
        || (IsSingleSelect(EncounterQuery, out var query)
            && query.Contains("@From", StringComparison.OrdinalIgnoreCase)
            && query.Contains("@To", StringComparison.OrdinalIgnoreCase)
            && (query.Contains("@PatientCode", StringComparison.OrdinalIgnoreCase) || query.Contains("@CitizenId", StringComparison.OrdinalIgnoreCase))
            && (!query.Contains("@FullName", StringComparison.OrdinalIgnoreCase) || query.Contains("@BirthYear", StringComparison.OrdinalIgnoreCase)));

    /// <summary>Câu truy vấn lượt tiếp nhận có tra theo họ tên kèm năm sinh (quyết định 126).</summary>
    public bool SupportsNameSearch =>
        HasEncounterQuery && EncounterQuery!.Contains("@FullName", StringComparison.OrdinalIgnoreCase);

    public bool HasDailyStatisticsQuery => !string.IsNullOrWhiteSpace(DailyStatisticsQuery);

    public bool HasValidDailyStatisticsQuery =>
        !HasDailyStatisticsQuery
        || (IsSingleSelect(DailyStatisticsQuery, out var query)
            && query.Contains("@From", StringComparison.OrdinalIgnoreCase)
            && query.Contains("@To", StringComparison.OrdinalIgnoreCase));

    public bool HasTreatmentOrderQuery => !string.IsNullOrWhiteSpace(TreatmentOrderQuery);

    /// <summary>Câu truy vấn y lệnh điều trị (nếu đặt): một câu SELECT dùng @PatientCode, @From và @To.</summary>
    public bool HasValidTreatmentOrderQuery =>
        !HasTreatmentOrderQuery
        || (IsSingleSelect(TreatmentOrderQuery, out var query)
            && query.Contains("@PatientCode", StringComparison.OrdinalIgnoreCase)
            && query.Contains("@From", StringComparison.OrdinalIgnoreCase)
            && query.Contains("@To", StringComparison.OrdinalIgnoreCase));

    public bool HasDepartmentQuery => !string.IsNullOrWhiteSpace(DepartmentQuery);

    /// <summary>Câu danh mục khoa/phòng (nếu đặt): một câu SELECT, không tham số bắt buộc.</summary>
    public bool HasValidCatalogQueries => !HasDepartmentQuery || IsSingleSelect(DepartmentQuery, out _);

    /// <summary>
    /// Chỉ chấp nhận một câu SELECT (hoặc WITH … SELECT), không có dấu chấm phẩy giữa câu. Đây là lớp kiểm tra cấu hình; quyền
    /// chỉ đọc của tài khoản SQL mới là lớp bảo vệ chính.
    /// </summary>
    private static bool IsSingleSelect(string? value, out string query)
    {
        query = value?.Trim().TrimEnd(';').Trim() ?? string.Empty;
        return query.Length > 0 && !query.Contains(';', StringComparison.Ordinal)
            && (query.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) || query.StartsWith("WITH", StringComparison.OrdinalIgnoreCase));
    }
}

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace PatientInfo.Api;

/// <summary>Yêu cầu tra cứu: mã người bệnh <b>hoặc</b> số CCCD (đúng một trong hai), gửi trong thân để không lộ trong URL/nhật ký.</summary>
public sealed record PatientLookupRequest(string? PatientCode, string? CitizenId);

/// <summary>
/// Tra lượt tiếp nhận từ ngày đến ngày (theo ngày của bệnh viện) theo đúng một trong ba: mã người bệnh, số CCCD, hoặc họ tên
/// kèm năm sinh (quyết định 126; cần câu truy vấn dùng <c>@FullName</c>, <c>@BirthYear</c>).
/// </summary>
public sealed record EncounterSearchRequest(
    string? PatientCode, string? CitizenId, DateOnly? From, DateOnly? To, string? FullName = null, int? BirthYear = null);

/// <summary>Tra y lệnh điều trị của một người bệnh từ ngày đến ngày (theo ngày của bệnh viện; quyết định 135).</summary>
public sealed record TreatmentOrderSearchRequest(string? PatientCode, DateOnly? From, DateOnly? To);

/// <summary>Hỏi giờ khám của các lượt tiếp nhận đang chờ phiếu bác sĩ (quyết định 181).</summary>
public sealed record ExaminationSearchRequest(IReadOnlyList<string?>? EncounterNos);

/// <summary>Xem quyền của một tài khoản HIS (quyết định 149); tên tài khoản đi trong thân, không nằm trên URL.</summary>
public sealed record HisAccountPermissionsRequest(string? AccountName);

/// <summary>Lấy số liệu trong ngày (theo ngày của bệnh viện) cho bảng tổng hợp điều dưỡng.</summary>
public sealed record DailyStatisticsRequest(DateOnly? Date);

/// <summary>
/// API thông tin người bệnh: dịch vụ riêng, chỉ đọc, là nơi duy nhất kết nối CSDL bệnh viện. Các phần mềm khác (phiếu đồng
/// thuận…) gọi qua HTTPS với khóa API, không cần giữ chuỗi kết nối CSDL.
/// </summary>
public static partial class PatientInfoProgram
{
    public static void Main(string[] args)
    {
        var app = Build(WebApplication.CreateBuilder(args));
        app.Run();
    }

    public static WebApplication Build(WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.AddOptions<PatientInfoOptions>()
            .Bind(builder.Configuration.GetSection(PatientInfoOptions.SectionName))
            .Validate(o => !string.IsNullOrWhiteSpace(o.ConnectionString), "Thiếu PatientInfo__ConnectionString (chuỗi kết nối CSDL bệnh viện, tài khoản chỉ đọc).")
            .Validate(o => o.HasValidQuery, "PatientInfo:Query phải là một câu SELECT (hoặc WITH … SELECT) dùng tham số @PatientCode và/hoặc @CitizenId, không có dấu ';' giữa câu.")
            .Validate(o => o.HasValidApiKeys, $"Thiếu khóa API: đặt PatientInfo__ApiKeys__0 (mỗi khóa ≥ {PatientInfoOptions.MinimumApiKeyLength} ký tự ngẫu nhiên).")
            .Validate(o => o.HasValidEncounterQuery,
                "PatientInfo:EncounterQuery (nếu đặt) phải là một câu SELECT dùng @From, @To và @PatientCode/@CitizenId (dùng @FullName thì dùng cả @BirthYear), không có dấu ';' giữa câu.")
            .Validate(o => o.HasValidDailyStatisticsQuery,
                "PatientInfo:DailyStatisticsQuery (nếu đặt) phải là một câu SELECT dùng @From và @To, không có dấu ';' giữa câu.")
            .Validate(o => o.HasValidDepartmentQuery,
                "PatientInfo:DepartmentQuery (nếu đặt) phải là một câu SELECT (hoặc WITH … SELECT), không có dấu ';' giữa câu.")
            .Validate(o => o.HasValidTreatmentOrderQuery,
                "PatientInfo:TreatmentOrderQuery (nếu đặt) phải là một câu SELECT dùng @PatientCode, @From và @To, không có dấu ';' giữa câu.")
            .Validate(o => o.HasValidExaminationQuery,
                "PatientInfo:ExaminationQuery (nếu đặt) phải là một câu SELECT dùng @EncounterNo, không có dấu ';' giữa câu.")
            .Validate(o => o.HasValidHisAccounts,
                "Tài khoản HIS: đặt đủ PatientInfo__HisAccountConnectionString, PatientInfo__HisAccountQuery (một câu SELECT, không có dấu ';' giữa câu) và PatientInfo__HisAccountPermissionProcedure (chỉ tên thủ tục), hoặc bỏ trống cả ba.")
            .Validate(o => o.HisAccountTimeoutSeconds is >= 1 and <= 90, "PatientInfo:HisAccountTimeoutSeconds phải trong khoảng 1–90 giây.")
            .Validate(o => o.QueryTimeoutSeconds is >= 1 and <= 60, "PatientInfo:QueryTimeoutSeconds phải trong khoảng 1–60 giây.")
            .Validate(o => o.HasUnambiguousGenderValues,
                "Giá trị giới tính bị trùng giữa Nam và Nữ: đặt cả PatientInfo__MaleValues__0… và PatientInfo__FemaleValues__0… (danh sách đặt thay hẳn mặc định).")
            .ValidateOnStart();
        builder.Services.AddSingleton<PatientRepository>();
        builder.Services.AddSingleton<EncounterRepository>();
        builder.Services.AddSingleton<DailyStatisticsRepository>();
        builder.Services.AddSingleton<DepartmentRepository>();
        builder.Services.AddSingleton<TreatmentOrderRepository>();
        builder.Services.AddSingleton<ExaminationRepository>();
        builder.Services.AddSingleton<HisAccountRepository>();
        builder.Services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            o.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
        });

        var app = builder.Build();
        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        app.UseMiddleware<ApiKeyMiddleware>();
        app.MapGet("/health", () => Results.Ok(new { status = "Healthy" }));
        app.MapPost("/api/v1/patients/lookup", LookupAsync);
        app.MapPost("/api/v1/encounters/search", SearchEncountersAsync);
        app.MapPost("/api/v1/daily-statistics", GetDailyStatisticsAsync);
        app.MapGet("/api/v1/departments", GetDepartmentsAsync);
        app.MapPost("/api/v1/treatment-orders/search", SearchTreatmentOrdersAsync);
        app.MapPost("/api/v1/examinations/search", SearchExaminationsAsync);
        app.MapGet("/api/v1/his-accounts", GetHisAccountsAsync);
        app.MapPost("/api/v1/his-accounts/permissions", GetHisAccountPermissionsAsync);
        return app;
    }

    internal static async Task<IResult> LookupAsync(
        PatientLookupRequest? request,
        PatientRepository repository,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var patientCode = string.IsNullOrWhiteSpace(request?.PatientCode) ? null : request.PatientCode.Trim();
        var citizenId = string.IsNullOrWhiteSpace(request?.CitizenId) ? null : request.CitizenId.Trim();
        if ((patientCode is null) == (citizenId is null))
        {
            return Problem("Nhập mã người bệnh hoặc số CCCD (một trong hai).");
        }

        if (patientCode is { Length: > 50 })
        {
            return Problem("Mã người bệnh tối đa 50 ký tự.");
        }

        if (citizenId is not null && !CitizenIdPattern().IsMatch(citizenId))
        {
            return Problem("Số CCCD gồm 12 chữ số.");
        }

        var logger = loggerFactory.CreateLogger("PatientInfo.Lookup");
        try
        {
            var patient = await repository.FindAsync(patientCode, citizenId, cancellationToken).ConfigureAwait(false);

            // Nhật ký không ghi mã người bệnh/CCCD hay thông tin trả về.
            logger.LogInformation("Tra cứu người bệnh theo {By}: {Result}", patientCode is null ? "citizenId" : "patientCode", patient is null ? "NotFound" : "Found");
            return patient is null ? Results.NotFound(new { title = "Không tìm thấy người bệnh." }) : Results.Ok(patient);
        }
        catch (SqlException ex)
        {
            logger.LogWarning("Lỗi CSDL khi tra cứu người bệnh (mã lỗi SQL {Number}).", ex.Number);
            return Results.Problem("Không truy vấn được CSDL bệnh viện.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    /// <summary>Lượt tiếp nhận nhiều nhất trả về một lần, và khoảng ngày dài nhất được tra.</summary>
    public const int MaxEncounters = 200;

    public const int MaxEncounterDays = 366;

    /// <summary>Năm sinh nhận được khi tra theo họ tên.</summary>
    public const int MinBirthYear = 1900;

    public const int MaxBirthYear = 2100;

    internal static async Task<IResult> SearchEncountersAsync(
        EncounterSearchRequest? request,
        EncounterRepository repository,
        IOptions<PatientInfoOptions> options,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        if (!options.Value.HasEncounterQuery)
        {
            return Results.Problem("Chưa cấu hình truy vấn lượt tiếp nhận (PatientInfo__EncounterQuery).", statusCode: StatusCodes.Status501NotImplemented);
        }

        var patientCode = string.IsNullOrWhiteSpace(request?.PatientCode) ? null : request.PatientCode.Trim();
        var citizenId = string.IsNullOrWhiteSpace(request?.CitizenId) ? null : request.CitizenId.Trim();
        var fullName = PersonName.Normalize(request?.FullName);
        if ((patientCode is null ? 0 : 1) + (citizenId is null ? 0 : 1) + (fullName is null ? 0 : 1) != 1)
        {
            return Problem("Nhập mã người bệnh, số CCCD hoặc họ tên kèm năm sinh (một trong ba).");
        }

        if (patientCode is { Length: > 50 } || (citizenId is not null && !CitizenIdPattern().IsMatch(citizenId)))
        {
            return Problem("Mã người bệnh hoặc số CCCD không hợp lệ.");
        }

        var birthYear = request!.BirthYear;
        if (fullName is null
                ? birthYear is not null
                : fullName.Length > PersonName.MaxLength || !fullName.Any(char.IsLetter) || birthYear is not (>= MinBirthYear and <= MaxBirthYear))
        {
            return Problem(
                $"Tra theo họ tên cần họ tên (tối đa {PersonName.MaxLength} ký tự) kèm năm sinh ({MinBirthYear}–{MaxBirthYear}); năm sinh chỉ dùng khi tra theo họ tên.");
        }

        if (fullName is not null && !options.Value.SupportsNameSearch)
        {
            return Results.Problem(
                "Câu truy vấn lượt tiếp nhận chưa có tra theo họ tên (@FullName, @BirthYear).", statusCode: StatusCodes.Status501NotImplemented);
        }

        if (request.From is not { } from || request.To is not { } to || to < from || to.DayNumber - from.DayNumber >= MaxEncounterDays)
        {
            return Problem($"Khoảng ngày không hợp lệ (từ ngày ≤ đến ngày, tối đa {MaxEncounterDays} ngày).");
        }

        var logger = loggerFactory.CreateLogger("PatientInfo.Encounters");
        try
        {
            var items = await repository.SearchAsync(patientCode, citizenId, fullName, birthYear, from, to, cancellationToken).ConfigureAwait(false);
            var by = patientCode is not null ? "patientCode" : citizenId is not null ? "citizenId" : "fullName";
            logger.LogInformation("Tra lượt tiếp nhận theo {By}: {Count} lượt", by, items.Count);
            return Results.Ok(new { items });
        }
        catch (SqlException ex)
        {
            logger.LogWarning("Lỗi CSDL khi tra lượt tiếp nhận (mã lỗi SQL {Number}).", ex.Number);
            return Results.Problem("Không truy vấn được CSDL bệnh viện.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    /// <summary>Y lệnh điều trị nhiều nhất trả về một lần, và khoảng ngày dài nhất được tra.</summary>
    public const int MaxTreatmentOrders = 500;

    public const int MaxTreatmentOrderDays = 31;

    internal static async Task<IResult> SearchTreatmentOrdersAsync(
        TreatmentOrderSearchRequest? request,
        TreatmentOrderRepository repository,
        IOptions<PatientInfoOptions> options,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        if (!options.Value.HasTreatmentOrderQuery)
        {
            return Results.Problem(
                "Chưa cấu hình truy vấn y lệnh điều trị (PatientInfo__TreatmentOrderQuery).", statusCode: StatusCodes.Status501NotImplemented);
        }

        var patientCode = string.IsNullOrWhiteSpace(request?.PatientCode) ? null : request.PatientCode.Trim();
        if (patientCode is null or { Length: > 50 })
        {
            return Problem("Nhập mã người bệnh (tối đa 50 ký tự).");
        }

        if (request!.From is not { } from || request.To is not { } to || to < from || to.DayNumber - from.DayNumber >= MaxTreatmentOrderDays)
        {
            return Problem($"Khoảng ngày không hợp lệ (từ ngày ≤ đến ngày, tối đa {MaxTreatmentOrderDays} ngày).");
        }

        var logger = loggerFactory.CreateLogger("PatientInfo.TreatmentOrders");
        try
        {
            var items = await repository.SearchAsync(patientCode, from, to, cancellationToken).ConfigureAwait(false);

            // Nhật ký không ghi mã người bệnh hay nội dung y lệnh.
            logger.LogInformation("Tra y lệnh điều trị: {Count} y lệnh", items.Count);
            return Results.Ok(new { items });
        }
        catch (SqlException ex)
        {
            logger.LogWarning("Lỗi CSDL khi tra y lệnh điều trị (mã lỗi SQL {Number}).", ex.Number);
            return Results.Problem("Không truy vấn được CSDL bệnh viện.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    /// <summary>Số lượt tiếp nhận nhiều nhất hỏi một lần.</summary>
    public const int MaxExaminations = 100;

    public const int MaxEncounterNoLength = 50;

    /// <summary>Việc này chạy định kỳ: quá thời gian này thì bỏ ngay, không để HIS phải làm thêm.</summary>
    public static readonly TimeSpan ExaminationTimeout = TimeSpan.FromSeconds(5);

    internal static async Task<IResult> SearchExaminationsAsync(
        ExaminationSearchRequest? request,
        ExaminationRepository repository,
        IOptions<PatientInfoOptions> options,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        if (!options.Value.HasExaminationQuery)
        {
            return Results.Problem(
                "Chưa cấu hình truy vấn giờ khám (PatientInfo__ExaminationQuery).", statusCode: StatusCodes.Status501NotImplemented);
        }

        var numbers = (request?.EncounterNos ?? []).Select(n => n?.Trim()).OfType<string>().Where(n => n.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (numbers.Count is 0 or > MaxExaminations || numbers.Exists(n => n.Length > MaxEncounterNoLength))
        {
            return Problem($"Nhập từ 1 đến {MaxExaminations} số tiếp nhận (mỗi số tối đa {MaxEncounterNoLength} ký tự).");
        }

        var logger = loggerFactory.CreateLogger("PatientInfo.Examinations");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(ExaminationTimeout);
        try
        {
            var items = await repository.FindAsync(numbers, limit.Token).ConfigureAwait(false);

            // Nhật ký không ghi số tiếp nhận hay tên bác sĩ.
            logger.LogInformation("Hỏi giờ khám: {Asked} lượt, {Count} lượt đã khám", numbers.Count, items.Count);
            return Results.Ok(new { items });
        }
        catch (Exception ex) when (ex is SqlException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Lỗi CSDL hoặc quá thời gian khi hỏi giờ khám (mã lỗi SQL {Number}).", (ex as SqlException)?.Number);
            return Results.Problem("Không truy vấn được CSDL bệnh viện.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    /// <summary>Số dòng số liệu nhiều nhất trả về một lần.</summary>
    public const int MaxDailyStatistics = 1000;

    internal static async Task<IResult> GetDailyStatisticsAsync(
        DailyStatisticsRequest? request,
        DailyStatisticsRepository repository,
        IOptions<PatientInfoOptions> options,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        if (!options.Value.HasDailyStatisticsQuery)
        {
            return Results.Problem("Chưa cấu hình truy vấn số liệu trong ngày (PatientInfo__DailyStatisticsQuery).", statusCode: StatusCodes.Status501NotImplemented);
        }

        if (request?.Date is not { } date)
        {
            return Problem("Thiếu ngày lấy số liệu.");
        }

        var logger = loggerFactory.CreateLogger("PatientInfo.DailyStatistics");
        try
        {
            var items = await repository.GetAsync(date, cancellationToken).ConfigureAwait(false);
            logger.LogInformation("Lấy số liệu trong ngày: {Count} dòng", items.Count);
            return Results.Ok(new { items });
        }
        catch (SqlException ex)
        {
            logger.LogWarning("Lỗi CSDL khi lấy số liệu trong ngày (mã lỗi SQL {Number}).", ex.Number);
            return Results.Problem("Không truy vấn được CSDL bệnh viện.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    /// <summary>Số khoa/phòng nhiều nhất trả về một lần.</summary>
    public const int MaxDepartments = 2000;

    /// <summary>
    /// Danh mục khoa/phòng của HIS (quyết định 42). Kết quả dài quá giới hạn thì báo lỗi, không cắt bớt: phần mềm phiếu
    /// coi khoa/phòng không có trong danh mục là ngừng sử dụng.
    /// </summary>
    internal static async Task<IResult> GetDepartmentsAsync(
        DepartmentRepository repository,
        IOptions<PatientInfoOptions> options,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        if (!options.Value.HasDepartmentQuery)
        {
            return Results.Problem("Chưa cấu hình truy vấn danh mục khoa/phòng (PatientInfo__DepartmentQuery).", statusCode: StatusCodes.Status501NotImplemented);
        }

        var logger = loggerFactory.CreateLogger("PatientInfo.Departments");
        try
        {
            var items = await repository.ListAsync(MaxDepartments + 1, cancellationToken).ConfigureAwait(false);
            if (items.Count > MaxDepartments)
            {
                logger.LogWarning("Danh mục khoa/phòng có hơn {Max} dòng.", MaxDepartments);
                return Results.Problem(
                    $"Câu truy vấn danh mục khoa/phòng trả về hơn {MaxDepartments} dòng: chỉ lấy khoa/phòng đang hoạt động.",
                    statusCode: StatusCodes.Status422UnprocessableEntity);
            }

            logger.LogInformation("Lấy danh mục khoa/phòng: {Count} dòng", items.Count);
            return Results.Ok(new { items });
        }
        catch (SqlException ex)
        {
            logger.LogWarning("Lỗi CSDL khi lấy danh mục khoa/phòng (mã lỗi SQL {Number}).", ex.Number);
            return Results.Problem("Không truy vấn được CSDL bệnh viện.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    private static IResult HisAccountsNotConfigured() => Results.Problem(
        "Chưa cấu hình đọc tài khoản HIS (PatientInfo__HisAccountConnectionString, HisAccountQuery, HisAccountPermissionProcedure).",
        statusCode: StatusCodes.Status501NotImplemented);

    /// <summary>Danh sách tài khoản HIS (quyết định 149). Quá giới hạn thì báo lỗi, không cắt bớt: thiếu tài khoản là kiểm soát sót.</summary>
    internal static async Task<IResult> GetHisAccountsAsync(
        HisAccountRepository repository,
        IOptions<PatientInfoOptions> options,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        if (!options.Value.HasHisAccounts)
        {
            return HisAccountsNotConfigured();
        }

        var logger = loggerFactory.CreateLogger("PatientInfo.HisAccounts");
        try
        {
            var items = await repository.ListAsync(HisAccountRepository.MaxAccounts + 1, cancellationToken).ConfigureAwait(false);
            if (items.Count > HisAccountRepository.MaxAccounts)
            {
                logger.LogWarning("Danh sách tài khoản HIS có hơn {Max} dòng.", HisAccountRepository.MaxAccounts);
                return Results.Problem(
                    $"Câu truy vấn tài khoản HIS trả về hơn {HisAccountRepository.MaxAccounts} dòng.",
                    statusCode: StatusCodes.Status422UnprocessableEntity);
            }

            logger.LogInformation("Lấy danh sách tài khoản HIS: {Count} dòng", items.Count);
            return Results.Ok(new { items });
        }
        catch (SqlException ex)
        {
            logger.LogWarning("Lỗi CSDL khi lấy danh sách tài khoản HIS (mã lỗi SQL {Number}).", ex.Number);
            return Results.Problem("Không truy vấn được CSDL bệnh viện.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    /// <summary>Quyền của một tài khoản HIS: các bảng kết quả của thủ tục, đúng thứ tự (quyết định 149).</summary>
    internal static async Task<IResult> GetHisAccountPermissionsAsync(
        HisAccountPermissionsRequest? request,
        HisAccountRepository repository,
        IOptions<PatientInfoOptions> options,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        if (!options.Value.HasHisAccounts)
        {
            return HisAccountsNotConfigured();
        }

        var accountName = request?.AccountName?.Trim();
        if (string.IsNullOrEmpty(accountName) || accountName.Length > PatientInfoOptions.MaxHisAccountNameLength)
        {
            return Problem($"Nhập tên tài khoản HIS (tối đa {PatientInfoOptions.MaxHisAccountNameLength} ký tự).");
        }

        var logger = loggerFactory.CreateLogger("PatientInfo.HisAccounts");
        try
        {
            var tables = await repository.GetPermissionsAsync(accountName, cancellationToken).ConfigureAwait(false);

            // Nhật ký không ghi tên tài khoản: ai xem quyền của ai do phần mềm gọi ghi.
            logger.LogInformation("Xem quyền tài khoản HIS: {Tables} bảng, {Rows} dòng", tables.Count, tables.Sum(t => t.Rows.Count));
            return Results.Ok(new { tables });
        }
        catch (SqlException ex)
        {
            logger.LogWarning("Lỗi CSDL khi xem quyền tài khoản HIS (mã lỗi SQL {Number}).", ex.Number);
            return Results.Problem("Không truy vấn được CSDL bệnh viện.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    private static IResult Problem(string message) => Results.Problem(message, statusCode: StatusCodes.Status400BadRequest);

    [GeneratedRegex("^[0-9]{12}$")]
    private static partial Regex CitizenIdPattern();
}

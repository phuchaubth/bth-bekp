using System.Text.RegularExpressions;

namespace PatientInfo.Api;

/// <summary>Cấu hình của API thông tin người bệnh (mục <c>PatientInfo</c>). Bí mật chỉ đặt bằng biến môi trường.</summary>
public sealed partial class PatientInfoOptions
{
    public const string SectionName = "PatientInfo";

    /// <summary>Độ dài tối thiểu của khóa API (ký tự), để khóa không đoán được.</summary>
    public const int MinimumApiKeyLength = 32;

    /// <summary>
    /// Chuỗi kết nối tới CSDL bệnh viện: biến môi trường <c>PatientInfo__ConnectionString</c>. Dùng tài khoản SQL chỉ có quyền
    /// đọc (SELECT) các bảng cần thiết.
    /// </summary>
    public string? ConnectionString { get; set; }

    /// <summary>
    /// Câu SELECT trả về <b>một dòng</b> người bệnh, nhận tham số <c>@PatientCode</c> và <c>@CitizenId</c> (tham số không
    /// dùng thì là NULL). Tên cột kết quả đặt bằng <c>AS</c>: PatientCode, FullName, DateOfBirth, Gender, CitizenId,
    /// CitizenIdIssueDate (ngày cấp CCCD), OldIdNumber (số CMND cũ), PhoneNumber, PermanentAddress, CurrentAddress, Ethnicity,
    /// Occupation, Nationality, HealthInsuranceNumber (thiếu cột nào thì trường đó để trống).
    /// </summary>
    public string? Query { get; set; }

    /// <summary>
    /// Tùy chọn (quyết định 25): câu SELECT trả về <b>các lượt tiếp nhận</b> của một người bệnh trong khoảng thời gian, nhận
    /// tham số <c>@PatientCode</c>, <c>@CitizenId</c> (tham số không dùng thì là NULL), <c>@From</c> (đầu ngày bắt đầu) và
    /// <c>@To</c> (đầu ngày <b>sau</b> ngày kết thúc: lọc <c>ThoiGian &gt;= @From AND ThoiGian &lt; @To</c>). Tên cột kết quả:
    /// EncounterNo (số tiếp nhận), ReceivedAt (thời gian tiếp nhận, giờ bệnh viện), Place (nơi tiếp nhận), ReceivedBy (người
    /// tiếp nhận), PatientCode (mã người bệnh trên HIS: trả cho mọi cách tra từ quyết định 127, để điền mã y tế cho hồ sơ chưa có
    /// mã). Để trống thì API không có chức năng tra lượt tiếp nhận.
    /// Tùy chọn (quyết định 126): câu dùng thêm <c>@FullName</c> và <c>@BirthYear</c> (NULL khi tra theo mã hoặc CCCD) thì tra
    /// được theo họ tên kèm năm sinh, để gợi ý lượt khi theo mã và CCCD không thấy; khi đó trả thêm cột FullName và BirthYear
    /// (hoặc DateOfBirth), dòng không có họ tên, năm sinh khớp thì bị bỏ.
    /// </summary>
    public string? EncounterQuery { get; set; }

    /// <summary>
    /// Tùy chọn (quyết định 31): câu SELECT trả về <b>số liệu trong ngày</b> cho bảng tổng hợp điều dưỡng, nhận tham số
    /// <c>@From</c> (đầu ngày) và <c>@To</c> (đầu ngày hôm sau: lọc <c>ThoiGian &gt;= @From AND ThoiGian &lt; @To</c>). Mỗi
    /// dòng một số liệu, tên cột: Indicator (mã chỉ số: outpatientVisits, waitingAdmission, ultrasound, echocardiography,
    /// ecg, xray, ct, mri), DepartmentCode (mã khoa trong phần mềm phiếu, chỉ cần với waitingAdmission), Value (số nguyên ≥ 0).
    /// Thường viết bằng nhiều câu SELECT nối bằng UNION ALL. Để trống thì API không có chức năng này.
    /// </summary>
    public string? DailyStatisticsQuery { get; set; }

    /// <summary>
    /// Tùy chọn (quyết định 42): câu SELECT trả về <b>danh mục khoa/phòng</b> của HIS, không tham số. Tên cột kết quả: Code
    /// (mã khoa trên HIS, tối đa 20 ký tự), Name (tên khoa/phòng). Chỉ lấy khoa/phòng đang hoạt động mà phần mềm phiếu cần
    /// (lọc bằng WHERE): khoa/phòng không có trong kết quả sẽ thành "ngừng sử dụng" trong phần mềm phiếu. Để trống thì API
    /// không có chức năng này.
    /// </summary>
    public string? DepartmentQuery { get; set; }

    /// <summary>
    /// Tùy chọn (quyết định 135): câu SELECT trả về <b>các y lệnh điều trị</b> của một người bệnh trong khoảng thời gian, để bác sĩ
    /// chọn làm hướng xử trí kết quả nguy cấp. Nhận tham số <c>@PatientCode</c>, <c>@From</c> (đầu ngày bắt đầu) và <c>@To</c> (đầu
    /// ngày <b>sau</b> ngày kết thúc: lọc <c>ThoiGian &gt;= @From AND ThoiGian &lt; @To</c>). Tên cột kết quả: OrderId (mã y lệnh
    /// trên HIS, không trùng, tối đa 100 ký tự), OrderedAt (giờ ra y lệnh, giờ bệnh viện), Content (nội dung y lệnh), OrderedBy
    /// (người ra y lệnh, có thể bỏ). Để trống thì API không có chức năng này.
    /// </summary>
    public string? TreatmentOrderQuery { get; set; }

    /// <summary>
    /// Tùy chọn (quyết định 181): câu SELECT trả về giờ bắt đầu khám và bác sĩ khám của <b>một</b> lượt tiếp nhận, tham số
    /// <c>@EncounterNo</c>. Tên cột kết quả: StartedAt (giờ bắt đầu khám, giờ bệnh viện), DoctorCode (mã HIS của bác sĩ, đúng mã khai ở tài khoản BTH-DOP),
    /// DoctorName (có thể bỏ). Đổi tham số về đúng kiểu của cột (<c>= CAST(@EncounterNo AS varchar(50))</c>) để HIS dùng được chỉ mục.
    /// Để trống thì API không có chức năng này.
    /// </summary>
    public string? ExaminationQuery { get; set; }

    /// <summary>Độ dài tối đa của tên tài khoản HIS.</summary>
    public const int MaxHisAccountNameLength = 100;

    /// <summary>
    /// Tùy chọn (quyết định 149): chuỗi kết nối <b>riêng</b> để đọc tài khoản HIS, biến môi trường
    /// <c>PatientInfo__HisAccountConnectionString</c>. Tài khoản SQL này chỉ có SELECT các cột cần của bảng tài khoản và EXECUTE đúng
    /// thủ tục xem quyền; tài khoản đọc thông tin người bệnh (<see cref="ConnectionString"/>) vẫn bị cấm EXECUTE.
    /// </summary>
    public string? HisAccountConnectionString { get; set; }

    /// <summary>
    /// Tùy chọn (quyết định 149): câu SELECT trả về <b>danh sách tài khoản HIS</b>, không tham số. Tên cột kết quả: AccountName (tên
    /// đăng nhập, bắt buộc), FullName, EmployeeCode, Department, IsActive (1 đang dùng, 0 đã khóa). Không lấy cột mật khẩu.
    /// </summary>
    public string? HisAccountQuery { get; set; }

    /// <summary>
    /// Tùy chọn (quyết định 149): tên thủ tục trên HIS trả về quyền của một tài khoản, tham số đầu tiên là tên
    /// đăng nhập, ví dụ
    /// <c>dbo.THU_TUC_XEM_QUYEN</c>. Thủ tục chỉ được đọc, không được ghi.
    /// </summary>
    public string? HisAccountPermissionProcedure { get; set; }

    /// <summary>Thời gian chờ tối đa khi đọc tài khoản HIS (giây). ARR mặc định chỉ chờ 30 giây: đặt dài hơn thì tăng cả thời gian chờ của ARR.</summary>
    public int HisAccountTimeoutSeconds { get; set; } = 25;

    /// <summary>
    /// Các khóa API được phép gọi (mỗi phần mềm một khóa, đổi khóa không gián đoạn bằng cách thêm khóa mới rồi bỏ khóa cũ):
    /// biến môi trường <c>PatientInfo__ApiKeys__0</c>, <c>PatientInfo__ApiKeys__1</c>…
    /// </summary>
    public string[] ApiKeys { get; set; } = [];

    /// <summary>Thời gian chờ tối đa của câu truy vấn (giây).</summary>
    public int QueryTimeoutSeconds { get; set; } = 10;

    private static readonly string[] DefaultMaleValues = ["Nam", "M", "Male", "1"];

    private static readonly string[] DefaultFemaleValues = ["Nữ", "Nu", "F", "Female", "0", "2"];

    /// <summary>
    /// Giá trị cột Gender được hiểu là Nam / Nữ (không phân biệt hoa thường). Để trống thì dùng mặc định (Nam/M/Male/1 và
    /// Nữ/Nu/F/Female/0/2); đặt cấu hình thì danh sách đặt <b>thay hẳn</b> mặc định (bộ đọc cấu hình .NET cộng thêm vào
    /// mảng có sẵn, nên mặc định không đặt ở đây).
    /// </summary>
    public string[] MaleValues { get; set; } = [];

    public string[] FemaleValues { get; set; } = [];

    public IReadOnlyList<string> EffectiveMaleValues => MaleValues.Length > 0 ? MaleValues : DefaultMaleValues;

    public IReadOnlyList<string> EffectiveFemaleValues => FemaleValues.Length > 0 ? FemaleValues : DefaultFemaleValues;

    /// <summary>Không giá trị nào vừa là Nam vừa là Nữ (ví dụ chỉ đặt MaleValues = 0 mà quên đặt FemaleValues).</summary>
    public bool HasUnambiguousGenderValues =>
        !EffectiveMaleValues.Intersect(EffectiveFemaleValues, StringComparer.OrdinalIgnoreCase).Any();

    public bool HasValidApiKeys => ApiKeys.Length > 0 && ApiKeys.All(k => k is { Length: >= MinimumApiKeyLength });

    public bool HasEncounterQuery => !string.IsNullOrWhiteSpace(EncounterQuery);

    /// <summary>
    /// Câu truy vấn lượt tiếp nhận (nếu đặt): một câu SELECT, dùng @From, @To và @PatientCode/@CitizenId; dùng @FullName thì
    /// phải dùng cả @BirthYear (không tra theo họ tên mà không lọc năm sinh).
    /// </summary>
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

    /// <summary>Câu truy vấn số liệu trong ngày (nếu đặt): một câu SELECT dùng @From và @To.</summary>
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

    public bool HasExaminationQuery => !string.IsNullOrWhiteSpace(ExaminationQuery);

    /// <summary>Câu truy vấn giờ khám (nếu đặt): một câu SELECT dùng @EncounterNo.</summary>
    public bool HasValidExaminationQuery =>
        !HasExaminationQuery
        || (IsSingleSelect(ExaminationQuery, out var query) && query.Contains("@EncounterNo", StringComparison.OrdinalIgnoreCase));

    public bool HasDepartmentQuery => !string.IsNullOrWhiteSpace(DepartmentQuery);

    /// <summary>Câu truy vấn danh mục khoa/phòng (nếu đặt): một câu SELECT, không cần tham số.</summary>
    public bool HasValidDepartmentQuery => !HasDepartmentQuery || IsSingleSelect(DepartmentQuery, out _);

    public bool HasHisAccounts =>
        !string.IsNullOrWhiteSpace(HisAccountConnectionString)
        && !string.IsNullOrWhiteSpace(HisAccountQuery)
        && !string.IsNullOrWhiteSpace(HisAccountPermissionProcedure);

    /// <summary>Tài khoản HIS: không đặt gì, hoặc đặt đủ ba mục, câu SELECT hợp lệ và tên thủ tục chỉ gồm tên.</summary>
    public bool HasValidHisAccounts =>
        (string.IsNullOrWhiteSpace(HisAccountConnectionString)
            && string.IsNullOrWhiteSpace(HisAccountQuery)
            && string.IsNullOrWhiteSpace(HisAccountPermissionProcedure))
        || (HasHisAccounts && IsSingleSelect(HisAccountQuery, out _) && ProcedureName().IsMatch(HisAccountPermissionProcedure!.Trim()));

    [GeneratedRegex(@"^(?:(?:\[\w+\]|\w+)\.){0,2}(?:\[\w+\]|\w+)\z")]
    private static partial Regex ProcedureName();

    private static bool IsSingleSelect(string? value, out string query)
    {
        query = value?.Trim().TrimEnd(';').Trim() ?? string.Empty;
        return query.Length > 0 && !query.Contains(';', StringComparison.Ordinal)
            && (query.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) || query.StartsWith("WITH", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Chỉ chấp nhận một câu SELECT (hoặc WITH … SELECT) có dùng tham số, không có dấu chấm phẩy giữa câu. Đây là lớp kiểm
    /// tra cấu hình; quyền chỉ đọc của tài khoản SQL mới là lớp bảo vệ chính.
    /// </summary>
    public bool HasValidQuery
    {
        get
        {
            var query = Query?.Trim().TrimEnd(';').Trim();
            if (string.IsNullOrEmpty(query) || query.Contains(';', StringComparison.Ordinal))
            {
                return false;
            }

            var startsWithSelect = query.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
                || query.StartsWith("WITH", StringComparison.OrdinalIgnoreCase);
            var usesParameter = query.Contains("@PatientCode", StringComparison.OrdinalIgnoreCase)
                || query.Contains("@CitizenId", StringComparison.OrdinalIgnoreCase);
            return startsWithSelect && usesParameter;
        }
    }
}

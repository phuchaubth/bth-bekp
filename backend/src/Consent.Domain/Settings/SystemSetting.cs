using Consent.Domain.Common;

namespace Consent.Domain.Settings;

/// <summary>
/// Một giá trị cấu hình do quản trị hệ thống sửa trên giao diện (màn hình 19), ví dụ tên đơn vị in trên PDF.
/// Bí mật (khóa, mật khẩu, chuỗi kết nối) không bao giờ lưu ở đây: chúng chỉ nằm trong biến môi trường.
/// Mọi thay đổi được ghi nhật ký audit (giá trị cũ/mới).
/// </summary>
public sealed class SystemSetting : Entity, IAuditableEntity
{
    public const int KeyMaxLength = 100;
    public const int ValueMaxLength = 500;

    private SystemSetting(Guid id, string key, string value, DateTimeOffset updatedAtUtc)
        : base(id)
    {
        Key = key;
        Value = value;
        UpdatedAtUtc = updatedAtUtc;
    }

    public string Key { get; private set; }

    public string Value { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static SystemSetting Create(string key, string value, DateTimeOffset nowUtc)
    {
        if (!SettingKeys.IsDefined(key))
        {
            throw new DomainException($"Khóa cấu hình không hợp lệ: {key}.");
        }

        return new SystemSetting(Guid.CreateVersion7(), key, Normalize(value), nowUtc);
    }

    public void Update(string value, DateTimeOffset nowUtc)
    {
        Value = Normalize(value);
        UpdatedAtUtc = nowUtc;
    }

    private static string Normalize(string value)
    {
        var normalized = (value ?? string.Empty).Trim();
        if (normalized.Length == 0 || normalized.Length > ValueMaxLength)
        {
            throw new DomainException($"Giá trị cấu hình phải có từ 1 đến {ValueMaxLength} ký tự.");
        }

        return normalized;
    }
}

/// <summary>Các khóa cấu hình được phép lưu trong CSDL.</summary>
public static class SettingKeys
{
    /// <summary>Cơ quan chủ quản in ở đầu phiếu, ví dụ "SỞ Y TẾ ...".</summary>
    public const string HospitalParentAgency = "Hospital.ParentAgency";

    public const string HospitalName = "Hospital.Name";

    /// <summary>Địa danh ghi ở dòng ngày tháng của phiếu.</summary>
    public const string HospitalPlace = "Hospital.Place";

    /// <summary>Khóa lưu trữ của file logo bệnh viện (file nằm trong kho tài liệu, không lưu trong CSDL).</summary>
    public const string LogoStorageKey = "Logo.StorageKey";

    /// <summary>Kiểu ảnh của logo: <c>image/png</c> hoặc <c>image/jpeg</c>.</summary>
    public const string LogoContentType = "Logo.ContentType";

    /// <summary>
    /// Mã các mẫu người bệnh tự làm trên kiosk, theo thứ tự làm, phân tách bằng dấu phẩy (quyết định 24), ví dụ
    /// "QT-KNGT-BM02,TTNB-NGOAITRU". Chưa đặt thì kiosk chưa có phiếu nào để làm.
    /// </summary>
    public const string KioskTemplateCodes = "Kiosk.TemplateCodes";

    /// <summary>
    /// Số giây camera kiosk quét chưa được mã thì hiện nút "chụp ảnh mã QR" (quyết định 108): 0 là hiện ngay; chưa đặt là
    /// <c>8</c>.
    /// </summary>
    public const string KioskPhotoAfterSeconds = "Kiosk.PhotoAfterSeconds";

    /// <summary>
    /// Bắt buộc chọn lượt tiếp nhận HIS khi ký hoàn tất phiếu (quyết định 25): <c>true</c> hoặc <c>false</c>. Quản trị bật/tắt
    /// ở màn hình Cấu hình hệ thống; chưa đặt là tắt.
    /// </summary>
    public const string EncountersEnabled = "Encounters.Enabled";

    /// <summary>
    /// Nhập liệu bằng giọng nói tiếng Việt (quyết định 136): <c>true</c> hoặc <c>false</c>. Quản trị bật/tắt ở màn hình Cấu hình
    /// hệ thống; chưa đặt là tắt.
    /// </summary>
    public const string DictationEnabled = "Dictation.Enabled";

    /// <summary>
    /// Phiếu nhận định ngoại trú (quyết định 141): số tháng tuổi phân nhóm; nhỏ hơn số này là bệnh nhi. Chưa đặt là 192.
    /// </summary>
    public const string AssessmentPediatricMonths = "OutpatientAssessments.PediatricMonths";

    /// <summary>Phiếu nhận định ngoại trú (quyết định 147): số ngày kế thừa phiếu lần trước; 0 là không kế thừa. Chưa đặt là 365.</summary>
    public const string AssessmentInheritanceDays = "OutpatientAssessments.InheritanceDays";

    /// <summary>Chat nội bộ (quyết định 145): <c>true</c> hoặc <c>false</c>; chưa đặt là tắt.</summary>
    public const string ChatEnabled = "Chat.Enabled";

    /// <summary>Số ngày lưu tin nhắn Chat nội bộ; chưa đặt là 90.</summary>
    public const string ChatRetentionDays = "Chat.RetentionDays";

    /// <summary>Tên miền email Teams của bệnh viện, cho nút "Mở Teams"; chưa đặt hoặc <c>-</c> là không có nút.</summary>
    public const string ChatTeamsDomain = "Chat.TeamsDomain";

    /// <summary>Chat nội bộ: cho người gửi chọn "Che, cho mở xem" (máy chủ giữ thêm hình gốc 7 ngày); chưa đặt là tắt.</summary>
    public const string ChatAllowReveal = "Chat.AllowReveal";

    /// <summary>Giờ bắt đầu ca trực ngày, ca trực đêm (quyết định 152), dạng <c>HH:mm</c>; chưa đặt là 07:00 và 19:00.</summary>
    public const string ChatDayShiftStart = "Chat.DayShiftStart";

    public const string ChatNightShiftStart = "Chat.NightShiftStart";

    /// <summary>Tin ưu tiên chưa đọc sau mấy phút thì tự chuyển (quyết định 152); 0 là không chuyển, chưa đặt là 5.</summary>
    public const string ChatEscalateMinutes = "Chat.EscalateMinutes";

    /// <summary>Tự báo kết quả nguy cấp qua Trao đổi nội bộ (quyết định 156): <c>true</c> hoặc <c>false</c>; chưa đặt là tắt.</summary>
    public const string ChatCriticalEnabled = "Chat.CriticalEnabled";

    /// <summary>Khoa chưa nhận kết quả nguy cấp sau mấy phút thì chuyển bước kế tiếp; chưa đặt là 3.</summary>
    public const string ChatCriticalMinutes = "Chat.CriticalMinutes";

    /// <summary>Giờ hành chánh, dạng <c>HH:mm</c>: trong giờ thì bước cuối báo Phòng KHTH; chưa đặt là 07:00 và 17:00.</summary>
    public const string ChatOfficeStart = "Chat.OfficeStart";

    public const string ChatOfficeEnd = "Chat.OfficeEnd";

    /// <summary>Tên lịch trực toàn viện của trực lãnh đạo: ngoài giờ thì bước cuối báo người trực trên lịch này; chưa đặt là "Trực lãnh đạo".</summary>
    public const string ChatLeaderRoster = "Chat.LeaderRoster";

    /// <summary>Giao diện theo dịp lễ (quyết định 159): <c>true</c> hoặc <c>false</c>; chưa đặt là tắt.</summary>
    public const string FestiveEnabled = "Festive.Enabled";

    /// <summary>Từng dịp: <c>mã:bật (1/0):số ngày trước:số ngày sau</c>, nối bằng dấu phẩy; dịp không có trong danh sách theo mặc định.</summary>
    public const string FestiveOccasions = "Festive.Occasions";

    /// <summary>Ngày thành lập bệnh viện, dạng <c>yyyy-MM-dd</c>; chưa đặt hoặc <c>-</c> là chưa có dịp kỷ niệm thành lập.</summary>
    public const string FestiveFoundingDate = "Festive.FoundingDate";

    /// <summary>
    /// Khóa lưu trữ của ảnh khung chữ ký: ảnh nền thiết kế của bệnh viện hiện quanh khung ký trên màn hình (điện thoại, kiosk,
    /// máy tính). Chỉ để hiển thị, không in vào ảnh chữ ký hay PDF. File nằm trong kho tài liệu.
    /// </summary>
    public const string SignatureFrameStorageKey = "SignatureFrame.StorageKey";

    /// <summary>Kiểu ảnh của khung chữ ký: <c>image/png</c> hoặc <c>image/jpeg</c>.</summary>
    public const string SignatureFrameContentType = "SignatureFrame.ContentType";

    /// <summary>
    /// Số ngày được kế thừa phiếu lần trước (quyết định 27): người bệnh làm lại cùng mẫu ở cùng khoa trong số ngày này thì
    /// phiếu mới điền sẵn câu trả lời của phiếu đã hoàn tất gần nhất. <c>0</c> hoặc chưa đặt là tắt.
    /// </summary>
    public const string FormInheritanceDays = "Forms.InheritanceDays";

    /// <summary>
    /// Khoa nhập tay từng chỉ số toàn viện của bảng tổng hợp điều dưỡng khi HIS lỗi (quyết định 35), do Phòng Điều dưỡng giao:
    /// <c>chỉ số:mã khoa (Guid)</c> phân tách bằng dấu phẩy, ví dụ <c>outpatientVisits:…,ultrasound:…</c>. Chỉ số chưa giao thì
    /// chưa khoa nào nhập được.
    /// </summary>
    public const string NursingHisEntryDepartments = "NursingReports.HisEntryDepartments";

    /// <summary>
    /// Chế độ bảo trì (quyết định 53): lý do hiện cho người dùng. Có dòng này là đang bảo trì; tắt bảo trì thì xóa cả bốn dòng
    /// <c>Maintenance.*</c> (tắt khẩn cấp bằng SQL: xóa các dòng có khóa bắt đầu bằng <c>Maintenance.</c>).
    /// </summary>
    public const string MaintenanceReason = "Maintenance.Reason";

    /// <summary>Giờ dự kiến xong bảo trì (UTC, định dạng ISO 8601), chỉ để hiển thị: hết giờ không tự tắt. Không có = chưa rõ.</summary>
    public const string MaintenanceExpectedEndAtUtc = "Maintenance.ExpectedEndAtUtc";

    /// <summary>Thời điểm bật bảo trì (UTC, ISO 8601).</summary>
    public const string MaintenanceStartedAtUtc = "Maintenance.StartedAtUtc";

    /// <summary>Người bật bảo trì: họ tên và tên đăng nhập.</summary>
    public const string MaintenanceStartedBy = "Maintenance.StartedBy";

    /// <summary>
    /// Quy tắc đặt tên file khi xuất PDF phiếu đã ký ra thư mục (quyết định 113): chữ cố định xen các trường trong ngoặc nhọn, ví dụ
    /// <c>{SoTiepNhan}-{MaNguoiBenh}</c>; đuôi <c>.pdf</c> tự thêm. Chưa đặt là quy tắc mặc định.
    /// </summary>
    public const string PdfExportFileNameRule = "PdfExport.FileNameRule";

    /// <summary>Tiền tố các dòng cấu hình truy cập theo mạng (quyết định 80).</summary>
    public const string NetworkAccessPrefix = "NetworkAccess.";

    /// <summary>
    /// Các dải địa chỉ mạng của bệnh viện (quyết định 80), nối bằng dấu phẩy, ví dụ <c>192.168.0.0/16,10.10.5.7</c>
    /// (<see cref="InternalNetworks"/>). Giữ lại khi tắt giới hạn để bật lại không phải nhập lại.
    /// </summary>
    public const string NetworkAccessNetworks = "NetworkAccess.Networks";

    /// <summary>
    /// Có dòng này (giá trị <c>true</c>) là đang giới hạn truy cập theo mạng: tài khoản không có quyền dùng phần mềm từ ngoài chỉ dùng
    /// được từ các dải <see cref="NetworkAccessNetworks"/>. Tắt khẩn cấp bằng SQL: xóa dòng này (có hiệu lực sau vài giây).
    /// </summary>
    public const string NetworkAccessEnabled = "NetworkAccess.Enabled";

    /// <summary>Người lưu cấu hình truy cập theo mạng lần cuối: họ tên và tên đăng nhập.</summary>
    public const string NetworkAccessUpdatedBy = "NetworkAccess.UpdatedBy";

    /// <summary>
    /// Thông số vận hành kết quả nguy cấp (quyết định 60): khóa <c>Critical.{tên thông số}</c>, mỗi thông số một dòng (thời hạn,
    /// cảnh báo, mục tiêu, mã số sổ) và người sửa cuối (<c>Critical.UpdatedBy</c>).
    /// </summary>
    public const string CriticalPrefix = "Critical.";

    /// <summary>Tên các thông số kết quả nguy cấp (không có tiền tố <see cref="CriticalPrefix"/>).</summary>
    public static IReadOnlyList<string> CriticalNames { get; } =
    [
        "NotifyMinutes", "ActionMinutes", "WarnMinutes", "PollSeconds", "SoundEnabled", "SoundRepeatSeconds", "FlashEnabled",
        "FlashPeriodMs", "KeepHours", "LateEntryMinutes", "RequireAddress", "DisplayFullName", "TargetNotifyPercent",
        "TargetActionPercent", "TargetReadBackPercent", "TargetCompletePercent", "CodeLaboratory", "CodeClinical", "CodeMicrobiology",
        "RequireTreatmentOrder", "UpdatedBy",
    ];

    /// <summary>
    /// Tham số phân hệ thiết bị CNTT (quyết định 70): khóa <c>Equipment.{tên tham số}</c>, mỗi tham số một dòng và người sửa cuối
    /// (<c>Equipment.UpdatedBy</c>).
    /// </summary>
    public const string EquipmentPrefix = "Equipment.";

    /// <summary>
    /// Tên các tham số trang thiết bị (không có tiền tố <see cref="EquipmentPrefix"/>; nhắc kiểm định: quyết định 74; báo đến hạn: quyết
    /// định 82).
    /// </summary>
    public static IReadOnlyList<string> EquipmentNames { get; } =
    [
        "AssetCodePattern", "AutoAssetCode", "WarrantyWarnDays", "SlaEmergencyHours", "SlaHighHours", "SlaMediumHours", "SlaLowHours",
        "SlaCriticalFactor", "SlaCritical24h", "WorkdayStart", "WorkdayEnd", "WorkDays", "PauseSlaOnWait", "AutoAcceptDays",
        "TransferDirectorThreshold", "InspectionWarnDays", "InspectionDueDays", "UpdatedBy",
    ];

    /// <summary>
    /// Tham số chấm công (quyết định 81): khóa <c>Attendance.{tên tham số}</c>. <c>PeriodStartDay</c> là ngày bắt đầu kỳ chấm công
    /// (1–28; mặc định 21 như mẫu bảng chấm công của bệnh viện: 21 tháng trước đến 20 tháng này; 1 là tháng dương lịch).
    /// </summary>
    public const string AttendancePrefix = "Attendance.";

    /// <summary>
    /// Tên các tham số chấm công (không có tiền tố <see cref="AttendancePrefix"/>); <c>Overtime*Hours</c> là mức cảnh báo làm thêm giờ
    /// (quyết định 81d): mỗi ngày thường, mỗi ngày nghỉ hoặc lễ, mỗi kỳ, mỗi năm.
    /// </summary>
    public static IReadOnlyList<string> AttendanceNames { get; } =
    [
        "PeriodStartDay", "PunchFromDate", "UpdatedBy", "OvertimeWorkdayHours", "OvertimeRestDayHours", "OvertimeMonthHours", "OvertimeYearHours",
    ];

    /// <summary>
    /// Tham số phân hệ gửi mẫu cận lâm sàng (quyết định 119): khóa <c>Samples.{tên tham số}</c>. <c>ValidHours</c> là hạn nhận mẫu: số
    /// giờ phiếu đăng ký có giá trị kể từ lúc lập (mặc định 24); <c>UpdatedBy</c> là người sửa cuối.
    /// </summary>
    public const string SamplesPrefix = "Samples.";

    /// <summary>Tên các tham số gửi mẫu cận lâm sàng (không có tiền tố <see cref="SamplesPrefix"/>).</summary>
    public static IReadOnlyList<string> SampleNames { get; } = ["ValidHours", "UpdatedBy"];

    /// <summary>
    /// Hạn ký của nhân viên (quyết định 178): số phút kể từ lúc tiếp nhận người bệnh; quá hạn thì phải được duyệt thời gian ký mới ký được.
    /// Chưa đặt hoặc 0 là không giới hạn.
    /// </summary>
    public const string SigningLimitMinutes = "SigningTimes.LimitMinutes";

    /// <summary>Giờ ký đề xuất được lùi tối đa số phút này so với lúc gửi đề xuất (quyết định 178). Chưa đặt hoặc 0 là không giới hạn.</summary>
    public const string SigningBackdateMinutes = "SigningTimes.BackdateMinutes";

    /// <summary>Thứ tự thời gian của phiếu ngoại trú (quyết định 185): <c>Off</c> (mặc định), <c>Warn</c> cảnh báo hoặc <c>Block</c> phải được duyệt (quyết định 186).</summary>
    public const string SigningRegistrationBeforeReception = "SigningTimes.RegistrationBeforeReception";

    public const string SigningNurseBeforeExamination = "SigningTimes.NurseBeforeExamination";

    public const string SigningDoctorBeforeExamination = "SigningTimes.DoctorBeforeExamination";

    /// <summary>
    /// Báo bác sĩ đã khám mà chưa lập phiếu nhận định (quyết định 181): <c>true</c> là bật (mặc định tắt), số phút sau giờ khám, số phút
    /// giữa hai lần hỏi HIS, khung giờ chạy (<c>HH:mm</c>).
    /// </summary>
    public const string ExaminationAlertsEnabled = "ExaminationAlerts.Enabled";

    public const string ExaminationAlertsWaitMinutes = "ExaminationAlerts.WaitMinutes";

    public const string ExaminationAlertsPollMinutes = "ExaminationAlerts.PollMinutes";

    public const string ExaminationAlertsStart = "ExaminationAlerts.Start";

    public const string ExaminationAlertsEnd = "ExaminationAlerts.End";

    /// <summary>
    /// Lập phiếu nhận định sau giờ tiếp nhận quá số phút này thì phải ghi lý do; chỉ lập bù được cho lượt trong số ngày này (quyết định
    /// 183). Chưa đặt hoặc 0 là không áp dụng.
    /// </summary>
    public const string AssessmentLateMinutes = "OutpatientAssessments.LateMinutes";

    public const string AssessmentBackfillDays = "OutpatientAssessments.BackfillDays";

    /// <summary>Nhắc điều dưỡng về phiếu nhận định chưa ký, chưa lập (quyết định 184), mặc định tắt.</summary>
    public const string NurseAlertsUnsignedEnabled = "NurseAssessmentAlerts.UnsignedEnabled";

    public const string NurseAlertsUnsignedMinutes = "NurseAssessmentAlerts.UnsignedMinutes";

    public const string NurseAlertsMissingEnabled = "NurseAssessmentAlerts.MissingEnabled";

    public const string NurseAlertsMissingMinutes = "NurseAssessmentAlerts.MissingMinutes";

    /// <summary>Lượt chưa có phiếu thì báo ai: <c>Nurses</c> hoặc <c>Heads</c>.</summary>
    public const string NurseAlertsMissingTo = "NurseAssessmentAlerts.MissingTo";

    public const string NurseAlertsStart = "NurseAssessmentAlerts.Start";

    public const string NurseAlertsEnd = "NurseAssessmentAlerts.End";

    /// <summary>Đẩy PDF phiếu đã ký lên HIS (quyết định 196): <c>true</c> hoặc <c>false</c>; chưa đặt là tắt.</summary>
    public const string EmrSendEnabled = "Emr.SendEnabled";

    /// <summary>
    /// Tự gửi phiếu ký xong lên HIS (quyết định 206): tên HIS đang nối lúc bật, hoặc <c>false</c>; mặc định tắt, chỉ chạy khi
    /// <see cref="EmrSendEnabled"/> bật. Máy chủ đổi sang HIS khác thì coi như đang tắt. Lúc bật cũng là mốc bắt đầu: phiếu ký trước đó không tự gửi.
    /// </summary>
    public const string EmrAutoEnabled = "Emr.AutoEnabled";

    /// <summary>Chỉ tự gửi phiếu ký hoàn tất từ ngày này (<c>yyyy-MM-dd</c>, giờ Việt Nam).</summary>
    public const string EmrAutoSince = "Emr.AutoSince";

    /// <summary>Ký xong bao nhiêu phút thì tự gửi, để người ký kịp mở lại hoặc thu hồi khi thấy sai.</summary>
    public const string EmrAutoWaitMinutes = "Emr.AutoWaitMinutes";

    /// <summary>Tài khoản nhận báo lỗi khi đẩy lên HIS: các ID ngăn nhau bằng dấu phẩy, <c>-</c> là chưa chọn ai.</summary>
    public const string EmrAlertTo = "Emr.AlertTo";

    /// <summary>Lần gần nhất phần mềm báo người phụ trách về việc đẩy lên HIS; phần mềm tự ghi, không sửa ở giao diện.</summary>
    public const string EmrNoticeAtUtc = "Emr.NoticeAtUtc";

    public static IReadOnlySet<string> All { get; } =
        new HashSet<string>(
            [
                HospitalParentAgency, HospitalName, HospitalPlace, LogoStorageKey, LogoContentType, KioskTemplateCodes, KioskPhotoAfterSeconds, EncountersEnabled,
                DictationEnabled, AssessmentPediatricMonths, AssessmentInheritanceDays, ChatEnabled, ChatRetentionDays, ChatTeamsDomain, ChatAllowReveal,
                ChatDayShiftStart, ChatNightShiftStart, ChatEscalateMinutes,
                ChatCriticalEnabled, ChatCriticalMinutes, ChatOfficeStart, ChatOfficeEnd, ChatLeaderRoster,
                FestiveEnabled, FestiveOccasions, FestiveFoundingDate,
                SignatureFrameStorageKey, SignatureFrameContentType, FormInheritanceDays, NursingHisEntryDepartments,
                MaintenanceReason, MaintenanceExpectedEndAtUtc, MaintenanceStartedAtUtc, MaintenanceStartedBy,
                NetworkAccessNetworks, NetworkAccessEnabled, NetworkAccessUpdatedBy, PdfExportFileNameRule, SigningLimitMinutes, SigningBackdateMinutes,
                SigningRegistrationBeforeReception, SigningNurseBeforeExamination, SigningDoctorBeforeExamination,
                ExaminationAlertsEnabled, ExaminationAlertsWaitMinutes, ExaminationAlertsPollMinutes, ExaminationAlertsStart, ExaminationAlertsEnd,
                AssessmentLateMinutes, AssessmentBackfillDays,
                NurseAlertsUnsignedEnabled, NurseAlertsUnsignedMinutes, NurseAlertsMissingEnabled, NurseAlertsMissingMinutes, NurseAlertsMissingTo,
                NurseAlertsStart, NurseAlertsEnd,
                EmrSendEnabled, EmrAutoEnabled, EmrAutoSince, EmrAutoWaitMinutes, EmrAlertTo, EmrNoticeAtUtc,
                .. CriticalNames.Select(name => CriticalPrefix + name),
                .. EquipmentNames.Select(name => EquipmentPrefix + name),
                .. AttendanceNames.Select(name => AttendancePrefix + name),
                .. SampleNames.Select(name => SamplesPrefix + name),
            ],
            StringComparer.Ordinal);

    public static bool IsDefined(string key) => key is not null && All.Contains(key);
}

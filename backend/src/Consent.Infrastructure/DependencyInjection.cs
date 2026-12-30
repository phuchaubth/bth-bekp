using Consent.Application.Abstractions;
using Consent.Application.CriticalResults;
using Consent.Application.ConsentForms;
using Consent.Application.Equipment;
using Consent.Application.Attendance;
using Consent.Application.Meetings;
using Consent.Application.Notifications;
using Consent.Application.NursingReports;
using Consent.Application.Personnel;
using Consent.Application.QualityControl;
using Consent.Application.SampleRegistrations;
using Consent.Domain.Emr;
using Consent.Infrastructure.Emr;
using Consent.Infrastructure.Exports;
using Consent.Infrastructure.His;
using Consent.Infrastructure.Pdf;
using Consent.Infrastructure.DigitalSigning;
using Consent.Infrastructure.PatientSource;
using Consent.Infrastructure.Push;
using Consent.Infrastructure.Security;
using Consent.Infrastructure.Storage;
using Consent.Infrastructure.Time;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Consent.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Đăng ký dịch vụ hạ tầng: đồng hồ, băm mật khẩu, JWT, mã hóa dữ liệu, HIS (sau này: SmartCA, PDF…).</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IPasswordHasher, IdentityPasswordHasher>();
        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddSingleton<IFieldEncryptor, AesGcmFieldEncryptor>();
        services.AddSingleton<IBlindIndexer, HmacBlindIndexer>();
        services.AddSingleton<IConsentPdfRenderer, MigraDocConsentPdfRenderer>();
        services.AddSingleton<Application.Exports.IPdfWatermarker, PdfSharpWatermarker>();
        services.AddSingleton<INursingReportPdfRenderer, MigraDocNursingReportPdfRenderer>();
        services.AddSingleton<INursingSummaryWorkbookWriter, XlsxNursingSummaryWriter>();
        services.AddSingleton<ILeaveFormWorkbookWriter, XlsxLeaveFormWriter>();
        services.AddSingleton<Application.Attendance.IAttendanceWorkbookWriter, XlsxAttendanceWorkbookWriter>();
        services.AddSingleton<IQcLogPdfRenderer, MigraDocQcLogPdfRenderer>();
        services.AddSingleton<ICriticalLogbookPdfRenderer, MigraDocCriticalLogbookPdfRenderer>();
        services.AddSingleton<ISampleRegistrationPdfRenderer, MigraDocSampleRegistrationPdfRenderer>();
        services.AddSingleton<ISampleRegistrationListPdfRenderer, MigraDocSampleRegistrationListPdfRenderer>();
        services.AddSingleton<IMeetingPdfRenderer, MigraDocMeetingPdfRenderer>();
        services.AddSingleton<IDutyRosterPdfRenderer, MigraDocDutyRosterPdfRenderer>();
        services.AddSingleton<IOvertimeSummaryPdfRenderer, MigraDocOvertimeSummaryPdfRenderer>();
        services.AddSingleton<IOvertimeSummaryWorkbookWriter, XlsxOvertimeSummaryWriter>();
        services.AddSingleton<IBonusWorkbookWriter, XlsxBonusWorkbookWriter>();
        services.AddSingleton<IBonusPdfRenderer, MigraDocBonusPdfRenderer>();
        services.AddSingleton<IDepreciationPdfRenderer, MigraDocDepreciationPdfRenderer>();
        services.AddSingleton<IDocumentStore, EncryptedFileDocumentStore>();
        services.AddSingleton<ITabularFileWriter, XlsxTabularFileWriter>();
        services.AddSingleton<ITabularFileWriter, CsvTabularFileWriter>();
        services.AddSingleton<ITabularFileReader, XlsxTableReader>();
        services.AddOptions<DocumentStorageOptions>()
            .Bind(configuration.GetSection(DocumentStorageOptions.SectionName))
            .Validate(o => !string.IsNullOrWhiteSpace(o.DocumentsPath),
                "Thiếu Storage:DocumentsPath (thư mục lưu PDF phiếu đã ký).")
            .ValidateOnStart();
        services.AddOptions<HospitalOptions>().Bind(configuration.GetSection(HospitalOptions.SectionName));

        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(o => o.HasValidSigningKey,
                $"Thiếu hoặc khóa ký JWT quá ngắn (cần ≥ {JwtOptions.MinimumSigningKeyBytes} byte). Hãy cấu hình biến môi trường Jwt__SigningKey.")
            .Validate(o => o.AccessTokenMinutes is > 0 and <= 60, "Jwt:AccessTokenMinutes phải trong khoảng 1–60 phút.")
            .Validate(o => o.SigningTokenMinutes is >= 5 and <= 120, "Jwt:SigningTokenMinutes phải trong khoảng 5–120 phút.")
            .ValidateOnStart();

        services.AddOptions<DataProtectionOptions>()
            .Bind(configuration.GetSection(DataProtectionOptions.SectionName))
            .Validate(o => DataProtectionOptions.IsValidKey(o.FieldEncryptionKey) && DataProtectionOptions.IsValidKey(o.BlindIndexKey),
                "Thiếu khóa bảo vệ dữ liệu: DataProtection__FieldEncryptionKey và DataProtection__BlindIndexKey phải là Base64 của 32 byte ngẫu nhiên.")
            .Validate(o => o.FieldEncryptionKey != o.BlindIndexKey, "Khóa mã hóa và khóa chỉ mục mù phải khác nhau.")
            .ValidateOnStart();

        // Hiện chưa kết nối HIS (mặc định "None"). "Fake" chỉ để phát triển/kiểm thử; Program.cs chặn ở Production.
        services.AddOptions<HisGatewayOptions>()
            .Bind(configuration.GetSection(HisGatewayOptions.SectionName))
            .Validate(o => o.IsKnownProvider,
                "His:Provider chỉ nhận 'None' (chưa kết nối HIS, mặc định) hoặc 'Fake' (HIS giả lập để phát triển và kiểm thử).")
            .ValidateOnStart();
        services.AddSingleton<IHisGateway>(sp => sp.GetRequiredService<IOptions<HisGatewayOptions>>().Value.IsFake
            ? ActivatorUtilities.CreateInstance<FakeHisGateway>(sp)
            : new DisabledHisGateway());

        // Ký số biên bản họp (quyết định 96): mặc định tắt; "EasySign" gọi dịch vụ ký số theo địa chỉ cấu hình (demo hoặc chính thức).
        services.AddOptions<DigitalSigningOptions>()
            .Bind(configuration.GetSection(DigitalSigningOptions.SectionName))
            .Validate(o => o.IsKnownProvider, "DigitalSigning:Provider chỉ nhận 'None' (mặc định) hoặc 'EasySign'.")
            .Validate(o => !o.IsEasySign || o.HasValidBaseUrl,
                "DigitalSigning:BaseUrl phải là địa chỉ HTTPS của dịch vụ ký số (HTTP chỉ khi bật DigitalSigning:AllowInsecureHttp để thử bản demo).")
            .Validate(o => !o.IsEasySign || o.HasCredentials,
                "Thiếu tài khoản kết nối dịch vụ ký số: đặt biến môi trường DigitalSigning__Username và DigitalSigning__Password.")
            .Validate(o => o.HasValidTimeout, "DigitalSigning:TimeoutSeconds nhận từ 5 đến 300 giây.")
            .ValidateOnStart();
        services.TryAddSingleton(_ => new DigitalSigningHttp(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }));
        services.AddSingleton<IDigitalSigner>(sp => sp.GetRequiredService<IOptions<DigitalSigningOptions>>().Value.IsEasySign
            ? ActivatorUtilities.CreateInstance<EasySignDigitalSigner>(sp)
            : new DisabledDigitalSigner());

        // Thông báo đẩy (quyết định 98): mặc định tắt; bật khi đặt cặp khóa VAPID và địa chỉ liên hệ bằng biến môi trường WebPush__*.
        services.AddOptions<WebPushOptions>()
            .Bind(configuration.GetSection(WebPushOptions.SectionName))
            .Validate(o => !o.IsEnabled || o.HasValidKeys,
                "WebPush__PublicKey (65 byte) và WebPush__PrivateKey (32 byte) phải là cặp khóa VAPID Base64url; tạo bằng lệnh: dotnet Consent.Api.dll --tao-khoa-thong-bao.")
            .Validate(o => !o.IsEnabled || o.HasValidSubject,
                "Thiếu WebPush__Subject: địa chỉ liên hệ dạng mailto:email hoặc https://… gửi kèm cho dịch vụ thông báo.")
            .Validate(o => o.HasValidTimeout, "WebPush:TimeoutSeconds nhận từ 3 đến 120 giây.")
            .ValidateOnStart();
        services.TryAddSingleton(_ => WebPushHttp.CreateDefault());
        services.AddSingleton<IPushSender>(sp => sp.GetRequiredService<IOptions<WebPushOptions>>().Value.IsEnabled
            ? ActivatorUtilities.CreateInstance<WebPushSender>(sp)
            : new DisabledPushSender());

        // Nguồn thông tin hành chính người bệnh: mặc định tắt; "Api" gọi dịch vụ riêng PatientInfo.Api (chỉ đọc CSDL bệnh viện);
        // "Database" (quyết định 103) đọc thẳng các view trên CSDL chung bằng tài khoản SQL chỉ đọc.
        services.AddOptions<PatientSourceOptions>()
            .Bind(configuration.GetSection(PatientSourceOptions.SectionName))
            .Validate(o => o.IsKnownProvider, "PatientSource:Provider chỉ nhận 'None' (mặc định), 'Api' hoặc 'Database'.")
            .Validate(o => !o.IsApi || o.HasValidBaseUrl,
                "PatientSource:BaseUrl phải là địa chỉ HTTPS của API thông tin người bệnh (chỉ cho phép HTTP khi cùng máy: localhost).")
            .Validate(o => !o.IsApi || o.HasValidApiKey,
                $"Thiếu khóa API: đặt biến môi trường PatientSource__ApiKey (≥ {PatientSourceOptions.MinimumApiKeyLength} ký tự).")
            .Validate(o => !o.IsDatabase || o.HasConnectionString,
                "Thiếu PatientSource__ConnectionString (chuỗi kết nối CSDL chung có các view, tài khoản chỉ đọc).")
            .Validate(o => !o.IsDatabase || o.HasValidQuery,
                "PatientSource:Query phải là một câu SELECT (hoặc WITH … SELECT) dùng tham số @PatientCode và/hoặc @CitizenId, không có dấu ';' giữa câu.")
            .Validate(o => !o.IsDatabase || o.HasValidEncounterQuery,
                "PatientSource:EncounterQuery (nếu đặt) phải là một câu SELECT dùng @From, @To và @PatientCode/@CitizenId (dùng @FullName thì dùng cả @BirthYear), không có dấu ';' giữa câu.")
            .Validate(o => !o.IsDatabase || o.HasValidDailyStatisticsQuery,
                "PatientSource:DailyStatisticsQuery (nếu đặt) phải là một câu SELECT dùng @From và @To, không có dấu ';' giữa câu.")
            .Validate(o => !o.IsDatabase || o.HasValidCatalogQueries,
                "PatientSource:DepartmentQuery (nếu đặt) phải là một câu SELECT (hoặc WITH … SELECT), không có dấu ';' giữa câu.")
            .Validate(o => !o.IsDatabase || o.HasValidTreatmentOrderQuery,
                "PatientSource:TreatmentOrderQuery (nếu đặt) phải là một câu SELECT dùng @PatientCode, @From và @To, không có dấu ';' giữa câu.")
            .Validate(o => !o.IsDatabase || o.QueryTimeoutSeconds is >= 1 and <= 60, "PatientSource:QueryTimeoutSeconds phải trong khoảng 1–60 giây.")
            .Validate(o => !o.IsDatabase || o.HasUnambiguousGenderValues,
                "Giá trị giới tính bị trùng giữa Nam và Nữ: đặt cả PatientSource__MaleValues__0… và PatientSource__FemaleValues__0….")
            .ValidateOnStart();
        services.TryAddSingleton(_ => new PatientSourceHttp(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }));
        services.TryAddSingleton<HisDatabaseReader>();
        services.AddSingleton<IPatientSource>(sp => PatientSourceFor<IPatientSource, ApiPatientSource, DatabasePatientSource>(
            sp, new DisabledPatientSource()));
        // Lượt tiếp nhận (quyết định 25); bắt buộc gắn hay không do quản trị bật/tắt ở Cấu hình hệ thống.
        services.AddSingleton<IEncounterSource>(sp => PatientSourceFor<IEncounterSource, ApiEncounterSource, DatabaseEncounterSource>(
            sp, new DisabledEncounterSource()));
        // Số liệu trong ngày cho bảng tổng hợp điều dưỡng (quyết định 31).
        services.AddSingleton<IDailyStatisticsSource>(sp =>
            PatientSourceFor<IDailyStatisticsSource, ApiDailyStatisticsSource, DatabaseDailyStatisticsSource>(sp, new DisabledDailyStatisticsSource()));
        // Danh mục khoa/phòng (quyết định 42): đã bật nguồn thì chỉ cập nhật từ HIS, không thêm/sửa/xóa trong phần mềm.
        services.AddSingleton<IDepartmentSource>(sp => PatientSourceFor<IDepartmentSource, ApiDepartmentSource, DatabaseDepartmentSource>(
            sp, new DisabledDepartmentSource()));

        // Đẩy PDF phiếu đã ký lên HIS (quyết định 196): mặc định tắt; bật khi phòng CNTT đặt các biến EmrSend__* (tài khoản SQL riêng chỉ đọc
        // bảng tra cứu và ghi thêm bảng đính kèm). Đặt thiếu, sai quy tắc hoặc sai môi trường thì không khởi động.
        services.AddOptions<EmrSendOptions>()
            .Bind(configuration.GetSection(EmrSendOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<EmrSendOptions>>(new EmrSendOptionsValidator(configuration["App:EnvironmentLabel"]));
        services.TryAddSingleton(_ => EmrSendHttp.CreateDefault());
        services.AddSingleton<IEmrGateway>(sp => sp.GetRequiredService<IOptions<EmrSendOptions>>().Value.Target switch
        {
            null => new DisabledEmrGateway(),
            EmrTarget.Simulated => new SimulatedEmrGateway(),
            _ => ActivatorUtilities.CreateInstance<EmrGateway>(sp),
        });
        // Y lệnh điều trị để bác sĩ chọn làm hướng xử trí kết quả nguy cấp (quyết định 135).
        services.AddSingleton<ITreatmentOrderSource>(sp =>
            PatientSourceFor<ITreatmentOrderSource, ApiTreatmentOrderSource, DatabaseTreatmentOrderSource>(sp, new DisabledTreatmentOrderSource()));
        // Giờ khám của lượt đang chờ phiếu bác sĩ (quyết định 181): chỉ qua API, là nơi giới hạn số lượt và thời gian hỏi HIS.
        services.AddSingleton<IExaminationSource>(sp =>
            PatientSourceFor<IExaminationSource, ApiExaminationSource, DisabledExaminationSource>(sp, new DisabledExaminationSource()));
        // Tài khoản HIS (quyết định 149): chỉ qua API thông tin người bệnh, vì API giữ tài khoản SQL riêng được chạy thủ tục xem quyền.
        services.AddSingleton<IHisAccountSource>(sp =>
            PatientSourceFor<IHisAccountSource, ApiHisAccountSource, DisabledHisAccountSource>(sp, new DisabledHisAccountSource()));

        return services;
    }

    /// <summary>Chọn cách lấy dữ liệu HIS theo <c>PatientSource:Provider</c>: qua API, đọc thẳng CSDL chung, hoặc tắt.</summary>
    private static TService PatientSourceFor<TService, TApi, TDatabase>(IServiceProvider sp, TService disabled)
        where TApi : TService
        where TDatabase : TService
    {
        var settings = sp.GetRequiredService<IOptions<PatientSourceOptions>>().Value;
        return settings.IsApi
            ? ActivatorUtilities.CreateInstance<TApi>(sp)
            : settings.IsDatabase ? ActivatorUtilities.CreateInstance<TDatabase>(sp) : disabled;
    }
}

using System.Globalization;
using Consent.Domain.Common;

namespace Consent.Domain.Equipment;

/// <summary>
/// Loại lịch có thời hạn của thiết bị: kiểm định, hiệu chuẩn, kiểm xạ (quyết định 74) do đơn vị có thẩm quyền thực hiện và cấp giấy
/// chứng nhận hoặc tem có thời hạn; bảo hiểm xe máy, xe ô tô (quyết định 77) do công ty bảo hiểm cấp giấy chứng nhận có thời hạn.
/// Mỗi thiết bị có tối đa một lịch cho mỗi loại; chỉ lập được lịch loại mà loại thiết bị đã ghi cần theo dõi (quyết định 82). Lưu
/// trong CSDL theo tên (chuỗi), thêm loại không cần migration.
/// </summary>
public enum InspectionKind
{
    /// <summary>Kiểm định (an toàn, tính năng kỹ thuật; phương tiện đo; thiết bị áp lực; đăng kiểm xe…).</summary>
    Verification,

    /// <summary>Hiệu chuẩn.</summary>
    Calibration,

    /// <summary>Kiểm xạ: đo kiểm tra an toàn bức xạ (thiết bị X-quang, CT…).</summary>
    RadiationSafety,

    /// <summary>Bảo hiểm bắt buộc trách nhiệm dân sự của chủ xe cơ giới (xe máy, xe ô tô; quyết định 77).</summary>
    CompulsoryInsurance,

    /// <summary>Bảo hiểm tự nguyện của xe: vật chất xe, tai nạn người ngồi trên xe… (quyết định 77).</summary>
    VoluntaryInsurance,
}

/// <summary>Kết luận của một lần kiểm định.</summary>
public enum InspectionResult
{
    Pass,
    Fail,
}

/// <summary>
/// Tình trạng của lịch kiểm định so với hôm nay (để nhắc). Ba mức nhắc theo hạn (quyết định 82): gần hạn, đến hạn, hết hạn; số ngày
/// báo trước của mức gần hạn và đến hạn là tham số. Không lưu trong CSDL (tính khi đọc), gửi ra API theo tên.
/// </summary>
public enum InspectionState
{
    /// <summary>Còn hạn, chưa tới lúc nhắc.</summary>
    Valid,

    /// <summary>Gần hạn: hạn nằm trong số ngày nhắc trước (tham số, mặc định 30 ngày) nhưng chưa tới mức đến hạn.</summary>
    DueSoon,

    /// <summary>Đến hạn (quyết định 82): hạn nằm trong số ngày báo đến hạn (tham số, mặc định 7 ngày), kể cả hôm nay là ngày hết hạn.</summary>
    Due,

    /// <summary>Hết hạn: đã qua ngày hết hạn mà chưa ghi lần kiểm định mới.</summary>
    Overdue,

    /// <summary>Lần gần nhất không đạt: sửa rồi kiểm định lại.</summary>
    Failed,

    /// <summary>Tạm ngưng theo dõi (thiết bị niêm cất, chờ thanh lý…): không nhắc.</summary>
    Paused,
}

/// <summary>Kết quả một lần kiểm định do phòng quản lý thiết bị hoặc kỹ thuật viên ghi theo giấy chứng nhận.</summary>
/// <param name="ValidUntil">Hiệu lực đến (bắt buộc khi Đạt): là hạn kiểm định tiếp theo.</param>
/// <param name="Organization">Đơn vị thực hiện (tên tổ chức kiểm định, hiệu chuẩn).</param>
/// <param name="CertificateNumber">Số giấy chứng nhận hoặc số tem.</param>
public sealed record InspectionRecordDetails(
    DateOnly PerformedOn,
    InspectionResult Result,
    DateOnly? ValidUntil,
    string? Organization,
    string? CertificateNumber,
    string? Note);

/// <summary>
/// Lịch kiểm định của một thiết bị theo một loại (quyết định 74): chu kỳ tháng (để gợi ý hiệu lực khi ghi kết quả), hạn tiếp theo
/// (ngày hết hiệu lực của lần đạt gần nhất, hoặc hạn người quản lý đặt khi lập lịch), kết quả lần gần nhất. Phần mềm nhắc khi sắp
/// đến hạn, quá hạn hoặc lần gần nhất không đạt. Không đạt: hạn tính là ngày kiểm định đó (phải kiểm định lại sau khi sửa).
/// </summary>
public sealed class InspectionSchedule : Entity, IAuditableEntity
{
    public const int MaxIntervalMonths = 120;
    public const int NoteMaxLength = 500;

    /// <summary>Hiệu lực tối đa của một lần kiểm định (chặn gõ nhầm năm).</summary>
    public const int MaxValidityYears = 10;

    private InspectionSchedule(Guid id)
        : base(id)
    {
    }

    public Guid AssetId { get; private set; }

    public InspectionKind Kind { get; private set; }

    /// <summary>Chu kỳ (tháng) theo quy định của loại thiết bị, gợi ý ngày hiệu lực khi ghi kết quả.</summary>
    public int IntervalMonths { get; private set; }

    /// <summary>Hạn kiểm định tiếp theo.</summary>
    public DateOnly DueDate { get; private set; }

    /// <summary>Đang theo dõi; tạm ngưng thì không nhắc.</summary>
    public bool IsActive { get; private set; }

    public string? Note { get; private set; }

    public DateOnly? LastPerformedOn { get; private set; }

    public InspectionResult? LastResult { get; private set; }

    public string? LastCertificateNumber { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static InspectionSchedule Create(Guid assetId, InspectionKind kind, int intervalMonths, DateOnly dueDate, string? note, DateTimeOffset nowUtc)
    {
        if (assetId == Guid.Empty)
        {
            throw new DomainException("Chọn thiết bị.");
        }

        if (!Enum.IsDefined(kind))
        {
            throw new DomainException("Chọn loại kiểm định.");
        }

        var schedule = new InspectionSchedule(Guid.CreateVersion7()) { AssetId = assetId, Kind = kind, IsActive = true, CreatedAtUtc = nowUtc };
        schedule.Apply(intervalMonths, dueDate, isActive: true, note, nowUtc);
        return schedule;
    }

    /// <summary>Sửa chu kỳ, hạn, ghi chú; tạm ngưng hoặc theo dõi lại.</summary>
    public void Update(int intervalMonths, DateOnly dueDate, bool isActive, string? note, DateTimeOffset nowUtc) =>
        Apply(intervalMonths, dueDate, isActive, note, nowUtc);

    /// <summary>
    /// Ghi kết quả một lần kiểm định: ngày không sau hôm nay và không trước lần đã ghi; Đạt thì bắt buộc hiệu lực đến (sau ngày kiểm
    /// định, tối đa 10 năm) và đó là hạn tiếp theo; Không đạt thì hạn là chính ngày kiểm định. Lịch đang tạm ngưng phải theo dõi lại
    /// trước. Bảo hiểm (quyết định 77): ghi lần cấp mới, gia hạn theo giấy chứng nhận (ngày cấp, hiệu lực đến), không có Không đạt.
    /// </summary>
    public InspectionRecord Record(InspectionRecordDetails details, RepairActor by, DateOnly today, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(by);
        var insurance = IsInsurance(Kind);
        var dateName = insurance ? "Ngày cấp" : "Ngày kiểm định";
        if (!IsActive)
        {
            throw new DomainException("Lịch kiểm định đang tạm ngưng: bật theo dõi lại trước khi ghi kết quả.");
        }

        if (!Enum.IsDefined(details.Result))
        {
            throw new DomainException("Chọn kết quả Đạt hoặc Không đạt.");
        }

        if (insurance && details.Result != InspectionResult.Pass)
        {
            throw new DomainException("Bảo hiểm chỉ ghi lần cấp mới, gia hạn (không có kết quả Không đạt).");
        }

        if (details.PerformedOn > today)
        {
            throw new DomainException($"{dateName} không được sau hôm nay.");
        }

        if (LastPerformedOn is { } last && details.PerformedOn < last)
        {
            throw new DomainException($"{dateName} không được trước lần đã ghi gần nhất ({Format(last)}).");
        }

        DateOnly? validUntil = null;
        if (details.Result == InspectionResult.Pass)
        {
            if (details.ValidUntil is not { } until)
            {
                throw new DomainException("Nhập ngày hiệu lực đến (theo giấy chứng nhận).");
            }

            if (until <= details.PerformedOn || until > details.PerformedOn.AddYears(MaxValidityYears))
            {
                throw new DomainException($"Hiệu lực đến phải sau {EquipmentText.LowerFirst(dateName)}, tối đa {MaxValidityYears} năm.");
            }

            validUntil = until;
        }

        if (string.IsNullOrWhiteSpace(by.Name))
        {
            throw new DomainException("Thiếu tên người ghi.");
        }

        var record = InspectionRecord.Create(this, details with { ValidUntil = validUntil }, by, nowUtc);
        LastPerformedOn = details.PerformedOn;
        LastResult = details.Result;
        LastCertificateNumber = record.CertificateNumber;
        DueDate = validUntil ?? details.PerformedOn;
        UpdatedAtUtc = nowUtc;
        return record;
    }

    /// <summary>
    /// Tình trạng để nhắc: tạm ngưng, không đạt, hết hạn (đã qua ngày hết hạn), đến hạn (hạn trong <paramref name="dueDays"/> ngày tới,
    /// kể cả hôm nay), gần hạn (trong <paramref name="warnDays"/> ngày tới) hoặc còn hạn.
    /// </summary>
    public InspectionState State(DateOnly today, int warnDays, int dueDays) =>
        !IsActive ? InspectionState.Paused
        : LastResult == InspectionResult.Fail ? InspectionState.Failed
        : DueDate < today ? InspectionState.Overdue
        : DueDate <= today.AddDays(Math.Max(0, dueDays)) ? InspectionState.Due
        : DueDate <= today.AddDays(Math.Max(0, warnDays)) ? InspectionState.DueSoon
        : InspectionState.Valid;

    /// <summary>Số ngày còn đến hạn (âm là đã quá hạn bấy nhiêu ngày).</summary>
    public int DaysLeft(DateOnly today) => DueDate.DayNumber - today.DayNumber;

    public static string KindLabel(InspectionKind kind) => kind switch
    {
        InspectionKind.Verification => "Kiểm định",
        InspectionKind.Calibration => "Hiệu chuẩn",
        InspectionKind.RadiationSafety => "Kiểm xạ",
        InspectionKind.CompulsoryInsurance => "Bảo hiểm bắt buộc",
        InspectionKind.VoluntaryInsurance => "Bảo hiểm tự nguyện",
        _ => kind.ToString(),
    };

    /// <summary>Loại bảo hiểm (quyết định 77): ghi lần cấp mới, gia hạn, không có kết quả Không đạt.</summary>
    public static bool IsInsurance(InspectionKind kind) => kind is InspectionKind.CompulsoryInsurance or InspectionKind.VoluntaryInsurance;

    public static string ResultLabel(InspectionResult result) => result == InspectionResult.Pass ? "Đạt" : "Không đạt";

    internal static string Format(DateOnly date) => date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private void Apply(int intervalMonths, DateOnly dueDate, bool isActive, string? note, DateTimeOffset nowUtc)
    {
        if (intervalMonths is < 1 or > MaxIntervalMonths)
        {
            throw new DomainException($"Chu kỳ từ 1 đến {MaxIntervalMonths} tháng.");
        }

        if (dueDate.Year < 2000 || dueDate.Year > 2100)
        {
            throw new DomainException("Hạn kiểm định không hợp lệ.");
        }

        var noteText = EquipmentText.Multiline(note, NoteMaxLength, "Ghi chú");
        IntervalMonths = intervalMonths;
        DueDate = dueDate;
        IsActive = isActive;
        Note = noteText;
        UpdatedAtUtc = nowUtc;
    }
}

/// <summary>Một lần kiểm định đã ghi (chỉ thêm, không sửa): ngày, kết quả, hiệu lực, đơn vị, số giấy chứng nhận, người ghi.</summary>
public sealed class InspectionRecord : Entity, IAuditableEntity
{
    public const int OrganizationMaxLength = 200;
    public const int CertificateMaxLength = 100;
    public const int NoteMaxLength = 1000;

    private InspectionRecord(Guid id)
        : base(id)
    {
    }

    public Guid ScheduleId { get; private set; }

    public Guid AssetId { get; private set; }

    public InspectionKind Kind { get; private set; }

    public DateOnly PerformedOn { get; private set; }

    public InspectionResult Result { get; private set; }

    public DateOnly? ValidUntil { get; private set; }

    public string Organization { get; private set; } = string.Empty;

    public string? CertificateNumber { get; private set; }

    public string? Note { get; private set; }

    public Guid? RecordedByUserId { get; private set; }

    public string RecordedByName { get; private set; } = string.Empty;

    public DateTimeOffset RecordedAtUtc { get; private set; }

    internal static InspectionRecord Create(InspectionSchedule schedule, InspectionRecordDetails details, RepairActor by, DateTimeOffset nowUtc)
    {
        var organization = EquipmentText.Required(
            details.Organization, OrganizationMaxLength, InspectionSchedule.IsInsurance(schedule.Kind) ? "Công ty bảo hiểm" : "Đơn vị thực hiện");
        var certificate = EquipmentText.Optional(details.CertificateNumber, CertificateMaxLength, "Số giấy chứng nhận/tem");
        var note = EquipmentText.Multiline(details.Note, NoteMaxLength, "Ghi chú");
        var name = by.Name.Trim();
        return new InspectionRecord(Guid.CreateVersion7())
        {
            ScheduleId = schedule.Id,
            AssetId = schedule.AssetId,
            Kind = schedule.Kind,
            PerformedOn = details.PerformedOn,
            Result = details.Result,
            ValidUntil = details.ValidUntil,
            Organization = organization,
            CertificateNumber = certificate,
            Note = note,
            RecordedByUserId = by.UserId,
            RecordedByName = name.Length <= RepairTicket.NameMaxLength ? name : name[..RepairTicket.NameMaxLength],
            RecordedAtUtc = nowUtc,
        };
    }
}

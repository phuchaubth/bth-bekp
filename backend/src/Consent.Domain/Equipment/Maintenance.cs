using Consent.Domain.Common;

namespace Consent.Domain.Equipment;

/// <summary>Trạng thái phiếu bảo trì định kỳ.</summary>
public enum MaintenanceStatus
{
    /// <summary>Đến kỳ, chưa làm.</summary>
    Open,

    /// <summary>Đã làm xong, ghi đủ kết quả các mục kiểm tra.</summary>
    Done,

    /// <summary>Bỏ qua kỳ này (thiết bị không có mặt, đang sửa…), có ghi lý do.</summary>
    Skipped,
}

/// <summary>Kết quả một mục kiểm tra của phiếu bảo trì.</summary>
public enum MaintenanceItemResult
{
    Pass,
    Fail,
}

/// <summary>Thông tin kế hoạch bảo trì khi lập, sửa.</summary>
/// <param name="DepartmentId">Chỉ thiết bị của khoa này; trống là thiết bị của mọi khoa.</param>
/// <param name="IntervalMonths">Chu kỳ (tháng): 1 là hằng tháng, 3 là hằng quý, 12 là hằng năm.</param>
/// <param name="LeadDays">Sinh phiếu trước ngày đến hạn bấy nhiêu ngày.</param>
/// <param name="Items">Các mục kiểm tra (checklist), mỗi mục một dòng.</param>
public sealed record MaintenancePlanDetails(
    string? Name,
    Guid TypeId,
    Guid? DepartmentId,
    int IntervalMonths,
    DateOnly StartDate,
    DateOnly? EndDate,
    int LeadDays,
    IReadOnlyList<string?>? Items,
    bool IsActive);

/// <summary>Kết quả kỹ thuật viên ghi cho một mục kiểm tra.</summary>
public sealed record MaintenanceItemInput(MaintenanceItemResult? Result, string? Note);

/// <summary>
/// Kế hoạch bảo trì định kỳ (quyết định 70, phần 70c; SRS 4.4 bảo trì phòng ngừa): áp dụng cho thiết bị đang sử dụng của một loại
/// (có thể giới hạn một khoa), chu kỳ theo tháng tính từ ngày bắt đầu, có ngày kết thúc (không bắt buộc) và danh sách mục kiểm tra.
/// Phiếu bảo trì của từng thiết bị sinh trước ngày đến hạn <see cref="LeadDays"/> ngày.
/// </summary>
public sealed class MaintenancePlan : Entity, IAuditableEntity
{
    public const int NameMaxLength = 200;
    public const int ItemMaxLength = 200;
    public const int MaxItems = 30;
    public const int MaxIntervalMonths = 60;
    public const int MaxLeadDays = 60;

    private MaintenancePlan(Guid id)
        : base(id)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public Guid TypeId { get; private set; }

    /// <summary>Chỉ thiết bị của khoa này; trống là thiết bị của mọi khoa.</summary>
    public Guid? DepartmentId { get; private set; }

    public int IntervalMonths { get; private set; }

    public DateOnly StartDate { get; private set; }

    public DateOnly? EndDate { get; private set; }

    public int LeadDays { get; private set; }

    /// <summary>Ngưng thì không sinh phiếu mới (phiếu đã sinh vẫn làm hoặc bỏ qua được).</summary>
    public bool IsActive { get; private set; }

    /// <summary>Các mục kiểm tra, mỗi mục một dòng.</summary>
    public string Checklist { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public IReadOnlyList<string> Items => Checklist.Split('\n');

    public static MaintenancePlan Create(MaintenancePlanDetails details, DateTimeOffset nowUtc)
    {
        var plan = new MaintenancePlan(Guid.CreateVersion7()) { CreatedAtUtc = nowUtc };
        plan.Apply(details, nowUtc);
        return plan;
    }

    /// <summary>Sửa kế hoạch: phiếu đã sinh giữ nguyên; kỳ sau tính theo chu kỳ, ngày bắt đầu mới.</summary>
    public void Update(MaintenancePlanDetails details, DateTimeOffset nowUtc) => Apply(details, nowUtc);

    /// <summary>
    /// Ngày đến hạn kỳ thứ <paramref name="period"/> (từ 0): cộng số tháng vào ngày bắt đầu (31/01 cộng 1 tháng là cuối tháng 2, kỳ
    /// sau vẫn là 31/03 vì luôn tính từ ngày bắt đầu).
    /// </summary>
    public DateOnly DueDate(int period) => StartDate.AddMonths(period * IntervalMonths);

    /// <summary>Kỳ đầu tiên đến hạn sau ngày <paramref name="after"/> (không tính chính ngày đó); <c>null</c> nếu đã quá ngày kết thúc.</summary>
    public DateOnly? NextDueAfter(DateOnly after)
    {
        // Ước số kỳ theo số tháng chênh lệch rồi tiến dần (không lặp từ ngày bắt đầu khi kế hoạch chạy nhiều năm).
        var months = ((after.Year - StartDate.Year) * 12) + after.Month - StartDate.Month;
        var period = Math.Max(0, (months / IntervalMonths) - 1);
        var due = DueDate(period);
        while (due <= after)
        {
            period++;
            due = DueDate(period);
        }

        return EndDate is { } end && due > end ? null : due;
    }

    private void Apply(MaintenancePlanDetails details, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(details);
        var name = EquipmentText.Required(details.Name, NameMaxLength, "Tên kế hoạch");
        if (details.TypeId == Guid.Empty)
        {
            throw new DomainException("Chọn loại thiết bị.");
        }

        if (details.DepartmentId == Guid.Empty)
        {
            throw new DomainException("Khoa không hợp lệ.");
        }

        if (details.IntervalMonths is < 1 or > MaxIntervalMonths)
        {
            throw new DomainException($"Chu kỳ từ 1 đến {MaxIntervalMonths} tháng.");
        }

        if (details.LeadDays is < 0 or > MaxLeadDays)
        {
            throw new DomainException($"Số ngày sinh phiếu trước hạn từ 0 đến {MaxLeadDays}.");
        }

        if (details.EndDate is { } end && end < details.StartDate)
        {
            throw new DomainException("Ngày kết thúc không được trước ngày bắt đầu.");
        }

        var items = (details.Items ?? []).Select(i => EquipmentText.Optional(i, ItemMaxLength, "Mục kiểm tra")).OfType<string>().ToList();
        if (items.Count == 0)
        {
            throw new DomainException("Mục kiểm tra: nhập ít nhất một mục.");
        }

        if (items.Count > MaxItems)
        {
            throw new DomainException($"Mục kiểm tra: tối đa {MaxItems} mục.");
        }

        if (items.Distinct(StringComparer.OrdinalIgnoreCase).Count() != items.Count)
        {
            throw new DomainException("Mục kiểm tra bị trùng.");
        }

        Name = name;
        TypeId = details.TypeId;
        DepartmentId = details.DepartmentId;
        IntervalMonths = details.IntervalMonths;
        StartDate = details.StartDate;
        EndDate = details.EndDate;
        LeadDays = details.LeadDays;
        IsActive = details.IsActive;
        Checklist = string.Join('\n', items);
        UpdatedAtUtc = nowUtc;
    }
}

/// <summary>
/// Phiếu bảo trì định kỳ của một thiết bị trong một kỳ kế hoạch (quyết định 70, phần 70c): kỹ thuật viên ghi Đạt hoặc Không đạt cho
/// đủ các mục kiểm tra (BR-PM-03) rồi hoàn thành, hoặc bỏ qua kỳ có lý do. Mỗi kế hoạch và thiết bị chỉ có một phiếu chưa làm
/// (BR-PM-01); làm đúng hạn là hoàn thành trước hoặc trong ngày đến hạn.
/// </summary>
public sealed class MaintenanceOrder : Entity, IAuditableEntity
{
    public const int NumberMaxLength = 20;
    public const int NoteMaxLength = 1000;
    public const int ItemNoteMaxLength = 500;
    public const decimal MaxLaborHours = 1000m;

    private readonly List<MaintenanceOrderItem> _items = [];

    private MaintenanceOrder(Guid id)
        : base(id)
    {
    }

    public string Number { get; private set; } = string.Empty;

    public Guid PlanId { get; private set; }

    /// <summary>Tên kế hoạch lúc sinh phiếu.</summary>
    public string PlanName { get; private set; } = string.Empty;

    public Guid AssetId { get; private set; }

    /// <summary>Mã, tên tài sản lúc sinh phiếu.</summary>
    public string AssetCode { get; private set; } = string.Empty;

    public string AssetName { get; private set; } = string.Empty;

    /// <summary>Khoa sử dụng thiết bị lúc sinh phiếu.</summary>
    public Guid? DepartmentId { get; private set; }

    public DateOnly DueDate { get; private set; }

    public MaintenanceStatus Status { get; private set; }

    public string? Note { get; private set; }

    public decimal LaborHours { get; private set; }

    public string? SkipReason { get; private set; }

    /// <summary>Lúc hoàn thành hoặc bỏ qua.</summary>
    public DateTimeOffset? ClosedAtUtc { get; private set; }

    /// <summary>Ngày (giờ Việt Nam) hoàn thành hoặc bỏ qua: so với ngày đến hạn để tính đúng hạn.</summary>
    public DateOnly? ClosedOn { get; private set; }

    public Guid? ClosedByUserId { get; private set; }

    public string? ClosedByName { get; private set; }

    /// <summary>Phiếu sửa chữa tạo từ mục không đạt (hoặc phiếu đang mở của thiết bị).</summary>
    public Guid? RepairTicketId { get; private set; }

    public string? RepairTicketNumber { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public IReadOnlyList<MaintenanceOrderItem> Items => _items;

    /// <summary>Làm đúng hạn: hoàn thành trước hoặc trong ngày đến hạn.</summary>
    public bool DoneOnTime => Status == MaintenanceStatus.Done && ClosedOn is { } closed && closed <= DueDate;

    public int FailedCount => _items.Count(i => i.Result == MaintenanceItemResult.Fail);

    /// <summary>Sinh phiếu cho một thiết bị đang sử dụng: chép tên kế hoạch, mã, tên, khoa của thiết bị và các mục kiểm tra.</summary>
    public static MaintenanceOrder Generate(string number, MaintenancePlan plan, Asset asset, DateOnly dueDate, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(asset);
        var order = new MaintenanceOrder(Guid.CreateVersion7())
        {
            Number = EquipmentText.Required(number, NumberMaxLength, "Số phiếu"),
            PlanId = plan.Id,
            PlanName = plan.Name,
            AssetId = asset.Id,
            AssetCode = asset.Code,
            AssetName = asset.Name,
            DepartmentId = asset.DepartmentId,
            DueDate = dueDate,
            Status = MaintenanceStatus.Open,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc,
        };
        var position = 0;
        foreach (var text in plan.Items)
        {
            order._items.Add(MaintenanceOrderItem.Create(order.Id, ++position, text));
        }

        return order;
    }

    public bool IsOverdue(DateOnly today) => Status == MaintenanceStatus.Open && DueDate < today;

    /// <summary>Hoàn thành: mục nào cũng có kết quả Đạt hoặc Không đạt (BR-PM-03); ghi chú, giờ công không bắt buộc.</summary>
    public void Complete(
        IReadOnlyList<MaintenanceItemInput> results, string? note, decimal laborHours, RepairActor by, DateOnly today, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(results);
        RequireOpen();
        CheckActor(by);
        var items = _items.OrderBy(i => i.Position).ToList();
        if (results.Count != items.Count)
        {
            throw new DomainException("Ghi kết quả đủ các mục kiểm tra.");
        }

        if (laborHours < 0 || laborHours > MaxLaborHours)
        {
            throw new DomainException($"Giờ công từ 0 đến {MaxLaborHours:0}.");
        }

        var notes = new string?[items.Count];
        for (var i = 0; i < items.Count; i++)
        {
            if (results[i].Result is not { } result || !Enum.IsDefined(result))
            {
                throw new DomainException($"Chọn Đạt hoặc Không đạt cho mục {i + 1}: {items[i].Text}.");
            }

            notes[i] = EquipmentText.Optional(results[i].Note, ItemNoteMaxLength, $"Ghi chú mục {i + 1}");
        }

        var orderNote = EquipmentText.Multiline(note, NoteMaxLength, "Ghi chú");
        for (var i = 0; i < items.Count; i++)
        {
            items[i].Record(results[i].Result!.Value, notes[i]);
        }

        Note = orderNote;
        LaborHours = Math.Round(laborHours, 2);
        Close(MaintenanceStatus.Done, by, today, nowUtc);
    }

    /// <summary>Bỏ qua kỳ này (thiết bị không có mặt, đang sửa, đã chuyển đi…): bắt buộc ghi lý do.</summary>
    public void Skip(string? reason, RepairActor by, DateOnly today, DateTimeOffset nowUtc)
    {
        RequireOpen();
        CheckActor(by);
        SkipReason = EquipmentText.RequiredMultiline(reason, NoteMaxLength, "Lý do bỏ qua");
        Close(MaintenanceStatus.Skipped, by, today, nowUtc);
    }

    /// <summary>Gắn phiếu sửa chữa lập cho các mục không đạt.</summary>
    public void LinkRepair(Guid ticketId, string ticketNumber, DateTimeOffset nowUtc)
    {
        if (Status != MaintenanceStatus.Done || FailedCount == 0)
        {
            throw new DomainException("Chỉ lập phiếu sửa chữa khi phiếu bảo trì đã xong và có mục không đạt.");
        }

        RepairTicketId = ticketId;
        RepairTicketNumber = EquipmentText.Required(ticketNumber, RepairTicket.NumberMaxLength, "Số phiếu sửa chữa");
        UpdatedAtUtc = nowUtc;
    }

    private static void CheckActor(RepairActor by)
    {
        ArgumentNullException.ThrowIfNull(by);
        if (string.IsNullOrWhiteSpace(by.Name))
        {
            throw new DomainException("Thiếu tên người thao tác.");
        }
    }

    private void RequireOpen()
    {
        if (Status != MaintenanceStatus.Open)
        {
            throw new DomainException(Status == MaintenanceStatus.Done ? "Phiếu bảo trì đã hoàn thành." : "Phiếu bảo trì đã bỏ qua.");
        }
    }

    private void Close(MaintenanceStatus status, RepairActor by, DateOnly today, DateTimeOffset nowUtc)
    {
        var name = by.Name.Trim();
        Status = status;
        ClosedAtUtc = nowUtc;
        ClosedOn = today;
        ClosedByUserId = by.UserId;
        ClosedByName = name.Length <= RepairTicket.NameMaxLength ? name : name[..RepairTicket.NameMaxLength];
        UpdatedAtUtc = nowUtc;
    }
}

/// <summary>Một mục kiểm tra của phiếu bảo trì: chữ chép từ kế hoạch, kết quả và ghi chú do kỹ thuật viên ghi.</summary>
public sealed class MaintenanceOrderItem : Entity
{
    private MaintenanceOrderItem(Guid id)
        : base(id)
    {
    }

    public Guid OrderId { get; private set; }

    /// <summary>Thứ tự trong phiếu, từ 1.</summary>
    public int Position { get; private set; }

    public string Text { get; private set; } = string.Empty;

    public MaintenanceItemResult? Result { get; private set; }

    public string? Note { get; private set; }

    internal static MaintenanceOrderItem Create(Guid orderId, int position, string text) =>
        new(Guid.CreateVersion7()) { OrderId = orderId, Position = position, Text = text };

    internal void Record(MaintenanceItemResult result, string? note)
    {
        Result = result;
        Note = note;
    }
}

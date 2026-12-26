using Consent.Domain.Common;

namespace Consent.Domain.NursingReports;

/// <summary>
/// Một khoa phải gửi báo cáo điều dưỡng hằng ngày, kèm số giường thực kê (không tính băng ca) in ở bảng tổng hợp. Phòng
/// Điều dưỡng cài cho từng khoa và sửa khi khoa đổi số giường (quyết định 31), xếp thứ tự các khoa trên bảng tổng hợp (quyết
/// định 45), chọn mẫu báo cáo của khoa và các khoa có trong hai bảng theo khoa của mẫu Khám bệnh (quyết định 131).
/// </summary>
public sealed class NursingReportDepartment : Entity, IAuditableEntity
{
    public const int MaxBedCount = 10_000;

    private NursingReportDepartment(Guid id, Guid departmentId, int bedCount, int sortOrder, DateTimeOffset updatedAtUtc)
        : base(id)
    {
        DepartmentId = departmentId;
        BedCount = bedCount;
        SortOrder = sortOrder;
        UpdatedAtUtc = updatedAtUtc;
    }

    public Guid DepartmentId { get; private set; }

    /// <summary>Số giường thực kê, không tính băng ca.</summary>
    public int BedCount { get; private set; }

    /// <summary>
    /// Thứ tự trên bảng tổng hợp (1 là đầu bảng). 0 là chưa xếp (khoa cài trước quyết định 45): đứng đầu, xếp theo tên viết tắt
    /// như trước, cho tới khi Phòng Điều dưỡng lưu lại danh sách.
    /// </summary>
    public int SortOrder { get; private set; }

    /// <summary>Mẫu báo cáo của khoa (quyết định 131). Đổi mẫu chỉ áp dụng cho báo cáo lập sau đó; báo cáo đã lưu giữ mẫu cũ.</summary>
    public NursingReportFormKind FormKind { get; private set; }

    /// <summary>
    /// Khoa là một dòng của hai bảng "Số lượng BN chờ nhập viện" và "Số lượng người bệnh chưa có giường" trên báo cáo của khoa
    /// dùng mẫu Khám bệnh (quyết định 131). Khoa dùng mẫu Khám bệnh không nằm trong bảng của chính mẫu này.
    /// </summary>
    public bool ListedInOutpatientTables { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static NursingReportDepartment Create(
        Guid departmentId,
        int bedCount,
        DateTimeOffset nowUtc,
        int sortOrder = 0,
        NursingReportFormKind formKind = NursingReportFormKind.Clinical,
        bool listedInOutpatientTables = false)
    {
        if (departmentId == Guid.Empty)
        {
            throw new DomainException("Thiếu khoa báo cáo.");
        }

        EnsureBedCount(bedCount);
        EnsureSortOrder(sortOrder);
        EnsureFormKind(formKind);
        EnsureListing(formKind, listedInOutpatientTables);
        return new NursingReportDepartment(Guid.CreateVersion7(), departmentId, bedCount, sortOrder, nowUtc)
        {
            FormKind = formKind,
            ListedInOutpatientTables = listedInOutpatientTables,
        };
    }

    /// <summary>Đổi mẫu báo cáo của khoa. Chuyển sang mẫu Khám bệnh thì khoa ra khỏi hai bảng theo khoa của mẫu này.</summary>
    public void SetFormKind(NursingReportFormKind formKind, DateTimeOffset nowUtc)
    {
        EnsureFormKind(formKind);
        if (FormKind == formKind)
        {
            return;
        }

        FormKind = formKind;
        if (formKind == NursingReportFormKind.Outpatient)
        {
            ListedInOutpatientTables = false;
        }

        UpdatedAtUtc = nowUtc;
    }

    public void SetListedInOutpatientTables(bool listed, DateTimeOffset nowUtc)
    {
        EnsureListing(FormKind, listed);
        if (ListedInOutpatientTables != listed)
        {
            ListedInOutpatientTables = listed;
            UpdatedAtUtc = nowUtc;
        }
    }

    private static void EnsureFormKind(NursingReportFormKind formKind)
    {
        if (!Enum.IsDefined(formKind))
        {
            throw new DomainException("Mẫu báo cáo không hợp lệ.");
        }
    }

    private static void EnsureListing(NursingReportFormKind formKind, bool listed)
    {
        if (listed && formKind == NursingReportFormKind.Outpatient)
        {
            throw new DomainException("Khoa dùng mẫu Khám bệnh không nằm trong bảng của chính mẫu này.");
        }
    }

    public void SetSortOrder(int sortOrder, DateTimeOffset nowUtc)
    {
        EnsureSortOrder(sortOrder);
        if (SortOrder != sortOrder)
        {
            SortOrder = sortOrder;
            UpdatedAtUtc = nowUtc;
        }
    }

    private static void EnsureSortOrder(int sortOrder)
    {
        if (sortOrder < 0)
        {
            throw new DomainException("Thứ tự khoa không được âm.");
        }
    }

    public void SetBedCount(int bedCount, DateTimeOffset nowUtc)
    {
        EnsureBedCount(bedCount);
        if (BedCount != bedCount)
        {
            BedCount = bedCount;
            UpdatedAtUtc = nowUtc;
        }
    }

    private static void EnsureBedCount(int bedCount)
    {
        if (bedCount is < 0 or > MaxBedCount)
        {
            throw new DomainException($"Số giường phải từ 0 đến {MaxBedCount}.");
        }
    }
}

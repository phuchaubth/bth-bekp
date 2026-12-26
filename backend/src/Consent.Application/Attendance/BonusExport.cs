using Consent.Application.Settings;
using Consent.Domain.Attendance;

namespace Consent.Application.Attendance;

/// <summary>Ghi bảng thu nhập tăng thêm ra Excel theo mẫu trang TH1, TH2 của bảng chấm công (tầng Infrastructure).</summary>
public interface IBonusWorkbookWriter
{
    byte[] Write(BonusDocument document);
}

/// <summary>Dựng PDF bảng thu nhập tăng thêm, có chỗ ký (tầng Infrastructure).</summary>
public interface IBonusPdfRenderer
{
    byte[] Render(BonusDocument document);
}

/// <summary>
/// Bảng thu nhập tăng thêm của một tháng để xuất Excel (mỗi trang một trang tính) và in PDF (quyết định 81e): tên đơn vị lấy ở Cấu hình hệ
/// thống; <paramref name="StatusText"/> in chữ đỏ khi bảng chưa chốt; <paramref name="Signers"/>: chức danh ký cuối mỗi trang.
/// </summary>
public sealed record BonusDocument(
    string ParentAgency,
    string HospitalName,
    LogoImage? Logo,
    int Year,
    int Month,
    DateOnly FromDate,
    DateOnly ToDate,
    string? StatusText,
    IReadOnlyList<BonusDocumentPage> Pages,
    IReadOnlyList<string> Notes,
    IReadOnlyList<string> Signers,
    string PrintedText);

/// <summary>Một trang (TH1 hoặc TH2): tên trang tính, tên bảng, các nhóm theo thứ tự, các dòng tổng hợp cuối trang.</summary>
public sealed record BonusDocumentPage(
    BonusPage Page,
    string SheetName,
    string Title,
    IReadOnlyList<BonusDocumentGroup> Groups,
    IReadOnlyList<BonusDocumentSummaryLine> Summary);

/// <summary>Một nhóm: tên nhóm, các dòng (số thứ tự đánh lại từ 1 ở mỗi nhóm).</summary>
public sealed record BonusDocumentGroup(string Name, IReadOnlyList<BonusDocumentRow> Rows);

/// <summary>Một người: mức hưởng dạng phần (0,7 là 70%), số ngày không tính thu nhập tăng thêm, ghi chú.</summary>
public sealed record BonusDocumentRow(
    int Number,
    string FullName,
    string DepartmentName,
    string? EmployeeCode,
    string? FinanceCode,
    decimal Rate,
    decimal ExcludedDays,
    string? Note);

/// <summary>Một dòng tổng hợp cuối trang: nội dung và số (số người hoặc số ngày); <paramref name="Bold"/>: in đậm số.</summary>
public sealed record BonusDocumentSummaryLine(string Label, decimal Value, bool Bold = false);

public sealed record BonusFile(byte[] Content, string ContentType, string FileName);

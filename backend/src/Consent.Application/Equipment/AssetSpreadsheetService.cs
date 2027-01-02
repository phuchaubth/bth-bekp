using System.Globalization;
using Consent.Application.Abstractions;
using Consent.Application.Common;
using Consent.Application.ConsentForms;
using Consent.Domain.Authorization;
using Consent.Domain.Common;
using Consent.Domain.Departments;
using Consent.Domain.Equipment;
using Consent.Domain.Exports;
using Consent.Shared;

namespace Consent.Application.Equipment;

/// <summary>
/// Danh sách tài sản CNTT dạng Excel (quyết định 72): xuất theo bộ lọc của danh sách (phạm vi khoa như khi xem), file mẫu để nhập,
/// nhập nhiều tài sản mới một lần. Nhập kiểm tra cả file trước: có lỗi thì không lưu dòng nào; không lỗi thì lưu tất cả trong một
/// lần ghi, mỗi tài sản một dòng "Lập hồ sơ" trong lý lịch thiết bị.
/// </summary>
public sealed class AssetSpreadsheetService(
    IEquipmentRepository equipment,
    IAssetNumberGenerator numbers,
    IDepartmentRepository departments,
    IUserRepository users,
    EquipmentSettingsService settings,
    ITabularFileReader reader,
    IEnumerable<ITabularFileWriter> writers,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IClock clock)
{
    /// <summary>Số dòng tài sản tối đa của một file nhập.</summary>
    public const int MaxImportRows = 1000;

    /// <summary>Dung lượng tối đa của file nhập (yêu cầu gửi lên tối đa 2 MB, Base64 tăng khoảng một phần ba).</summary>
    public const int MaxImportBytes = 1024 * 1024;

    /// <summary>Số tài sản tối đa một lần xuất.</summary>
    public const int MaxExportRows = 20_000;

    /// <summary>Số lỗi tối đa trả về (đủ để sửa file; nhiều hơn thì báo còn bao nhiêu lỗi khác).</summary>
    public const int MaxErrors = 300;

    /// <summary>Dòng tiêu đề tìm trong bấy nhiêu dòng đầu (file tự làm có thể có dòng tên bảng phía trên).</summary>
    private const int HeaderSearchRows = 10;

    private const string Warehouse = EquipmentText.Warehouse;

    /// <summary>Mã tạm hợp lệ để kiểm tra một dòng khi chưa sinh mã thật.</summary>
    private const string CheckCode = "KIEM-TRA";

    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");
    private static readonly Error NoAccess = Error.Forbidden("equipment.forbidden", "Không có quyền phân hệ trang thiết bị.");
    private static readonly Error OtherDepartment = Error.Forbidden("equipment.other_department", "Thiết bị thuộc khoa khác, không xem được.");
    private static readonly Error ManageOnly = Error.Forbidden("equipment.forbidden", "Chỉ phòng quản lý thiết bị nhập danh sách tài sản.");

    private bool CanManage => currentUser.HasPermission(Permissions.EquipmentManage);

    /// <summary>Excel các tài sản theo bộ lọc của danh sách (bỏ qua chia trang), cột như file mẫu nhập.</summary>
    public async Task<Result<AssetFile>> ExportAsync(AssetListQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!EquipmentAccess.CanUse(currentUser))
        {
            return NoAccess;
        }

        var scope = EquipmentAccess.Scope(currentUser);
        if ((query.DepartmentId is { } department && scope is not null && !scope.Contains(department)) || (query.WarehouseOnly && scope is not null))
        {
            return OtherDepartment;
        }

        var text = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();
        var search = new AssetSearch(text, scope, query.DepartmentId, query.WarehouseOnly, query.TypeId, query.Status, 1, MaxExportRows + 1);
        var assets = await equipment.ListAssetsForExportAsync(search, MaxExportRows + 1, cancellationToken).ConfigureAwait(false);
        if (assets.Count > MaxExportRows)
        {
            return Error.ValidationField(
                "search", $"Có hơn {MaxExportRows.ToString("N0", Vietnamese)} tài sản theo điều kiện này; hãy lọc bớt rồi xuất.");
        }

        var types = (await equipment.ListTypesAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(t => t.Id);
        var names = await DepartmentNamesAsync(cancellationToken).ConfigureAwait(false);
        var exportedAt = clock.UtcNow.ToOffset(ConsentFormService.VietnamOffset);
        var (_, actorName) = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var data = new TabularData(
            AssetSheet.SheetName,
            WriterColumns(),
            Rows(assets.Select(a => ExportRow(a, types, names))),
            [
                new("Người xuất", actorName),
                new("Thời điểm xuất", exportedAt.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)),
                new("Điều kiện lọc", DescribeFilter(query, text, types, names, scope is not null)),
                new("Số tài sản", assets.Count.ToString("N0", Vietnamese)),
                new("Dùng làm file nhập", "File này cùng cột với file mẫu nhập: nhập lại để thêm tài sản mới thì xóa hoặc đổi mã ở cột Mã tài sản."),
            ]);
        return await WriteAsync(data, $"danh-sach-thiet-bi-{exportedAt:yyyyMMdd-HHmm}", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>File mẫu nhập: trang "Thiết bị" chỉ có dòng tiêu đề; trang "Hướng dẫn" ghi cách ghi từng cột, các loại, các khoa.</summary>
    public async Task<Result<AssetFile>> TemplateAsync(CancellationToken cancellationToken)
    {
        if (!CanManage)
        {
            return ManageOnly;
        }

        var current = await settings.CurrentAsync(cancellationToken).ConfigureAwait(false);
        var types = (await equipment.ListTypesAsync(cancellationToken).ConfigureAwait(false))
            .Where(t => t.IsActive)
            .OrderBy(t => t.Code, StringComparer.Ordinal)
            .ToList();
        var activeDepartments = (await departments.ListAsync(includeInactive: false, cancellationToken).ConfigureAwait(false))
            .OrderBy(d => d.Name, StringComparer.Create(Vietnamese, ignoreCase: true))
            .ToList();
        var guide = new List<KeyValuePair<string, string>>
        {
            new("Cách dùng", $"Mỗi dòng ở trang \"{AssetSheet.SheetName}\" là một tài sản mới. Giữ dòng tiêu đề; thêm, bỏ, đổi thứ tự cột đều được. "
                + $"Cột có (*) bắt buộc. Tối đa {MaxImportRows.ToString("N0", Vietnamese)} dòng mỗi file, file không quá 1 MB."),
            new("Kiểm tra trước khi nhập", "Phần mềm kiểm tra cả file trước: có lỗi thì không nhập dòng nào và liệt kê lỗi theo số dòng; sửa file rồi tải lên lại."),
            new("Chỉ thêm tài sản mới", "Nhập file không sửa tài sản đã có (sửa trên phần mềm). File xuất danh sách cũng dùng làm mẫu được."),
            new("Mã tự sinh", current.AutoAssetCode
                ? $"Đang bật: để trống Mã tài sản thì phần mềm sinh theo mẫu {current.AssetCodePattern} (ví dụ {AssetCodeFormat.Format(current.AssetCodePattern, "PC", "NOI", clock.UtcNow.Year, 12)})."
                : "Đang tắt: phải ghi Mã tài sản ở mọi dòng."),
        };
        guide.AddRange(AssetSheet.Columns.Where(c => c.Guide is not null).Select(c => new KeyValuePair<string, string>(c.Header, c.Guide!)));
        guide.Add(new("LOẠI THIẾT BỊ", types.Count == 0
            ? "Chưa có loại nào: phòng quản lý thiết bị thêm loại ở Trang thiết bị → Danh mục và tham số trước khi nhập."
            : "Ghi mã (cột trái) hoặc tên vào cột Loại thiết bị."));
        guide.AddRange(types.Select(t => new KeyValuePair<string, string>(t.Code, t.Name + (t.HasStorage ? " (có ổ lưu trữ)" : string.Empty))));
        guide.Add(new("KHOA", $"Ghi mã (cột trái) hoặc tên vào cột Khoa sử dụng; để trống là {Warehouse}."));
        guide.AddRange(activeDepartments.Select(d => new KeyValuePair<string, string>(d.Code, d.Name)));
        guide.Add(new("TRẠNG THÁI", string.Join("; ", Asset.ManualStatuses.Order().Select(Asset.StatusLabel))));
        var data = new TabularData(AssetSheet.SheetName, WriterColumns(), Rows([]), guide, AssetSheet.GuideSheetName);
        return await WriteAsync(data, "mau-nhap-thiet-bi", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Kiểm tra file nhập; nếu <see cref="ImportAssetsRequest.Commit"/> và không có lỗi thì lưu tất cả tài sản (mã trống thì sinh theo
    /// mẫu, không trùng mã đã có và mã các dòng khác của file). Lỗi theo dòng trả về trong kết quả; lỗi của cả file trả về lỗi xác thực.
    /// </summary>
    public async Task<Result<AssetImportResultDto>> ImportAsync(ImportAssetsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanManage)
        {
            return ManageOnly;
        }

        var bytes = Decode(request.ContentBase64);
        if (bytes is null)
        {
            return Error.ValidationField("file", "Chọn file Excel (.xlsx) để nhập.");
        }

        if (bytes.Length > MaxImportBytes)
        {
            return Error.ValidationField("file", "File quá 1 MB; hãy chia thành nhiều file nhỏ hơn.");
        }

        TabularSheet sheet;
        try
        {
            sheet = reader.ReadXlsx(bytes, AssetSheet.SheetName, MaxImportRows + HeaderSearchRows);
        }
        catch (TabularFileException ex)
        {
            return Error.ValidationField("file", ex.Message);
        }

        if (FindHeader(sheet) is not { } header)
        {
            return Error.ValidationField(
                "file", "Không thấy dòng tiêu đề có cột \"Tên tài sản\" và \"Loại thiết bị\" ở 10 dòng đầu. Hãy dùng file mẫu của phần mềm.");
        }

        var rows = sheet.Rows.Skip(header.Index + 1).ToList();
        if (rows.Count == 0)
        {
            return Error.ValidationField("file", "File không có dòng tài sản nào dưới dòng tiêu đề.");
        }

        if (rows.Count > MaxImportRows)
        {
            return Error.ValidationField(
                "file", $"File có {rows.Count.ToString("N0", Vietnamese)} dòng; mỗi lần nhập tối đa {MaxImportRows.ToString("N0", Vietnamese)} dòng.");
        }

        var context = await LoadContextAsync(cancellationToken).ConfigureAwait(false);
        var errors = new List<AssetImportErrorDto>();
        var plans = new List<RowPlan>();
        var codes = new List<(int Row, string Code)>();
        var serials = new List<(int Row, string Serial)>();
        foreach (var row in rows)
        {
            if (Plan(row, header, context, errors, codes, serials) is { } plan)
            {
                plans.Add(plan);
            }
        }

        await CheckDuplicatesAsync(header, codes, serials, errors, cancellationToken).ConfigureAwait(false);
        var failedRows = errors.Select(e => e.Row).ToHashSet();
        plans.RemoveAll(p => failedRows.Contains(p.Row));
        if (errors.Count > 0 || !request.Commit)
        {
            return new AssetImportResultDto(false, rows.Count, Limit(errors), [.. plans.Select(p => p.ToDto(p.Code))]);
        }

        return await CommitAsync(plans, rows.Count, context, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<AssetImportResultDto>> CommitAsync(
        List<RowPlan> plans, int rowCount, ImportContext context, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var year = now.ToOffset(ConsentFormService.VietnamOffset).Year;
        var reserved = plans.Where(p => p.Code is not null).Select(p => p.Code!).ToHashSet(StringComparer.Ordinal);
        var (actorId, actorName) = await ActorAsync(cancellationToken).ConfigureAwait(false);
        var created = new List<AssetImportRowDto>(plans.Count);
        try
        {
            foreach (var plan in plans)
            {
                var code = plan.Code ?? await AssetCodes.GenerateAsync(
                    numbers, equipment, context.Settings, plan.Type, plan.Department, year, reserved, cancellationToken).ConfigureAwait(false);
                if (code is null)
                {
                    return Error.Conflict(
                        "equipment.code_conflict", $"Dòng {plan.Row}: không sinh được mã tài sản không trùng, hãy ghi mã. Chưa tài sản nào được nhập.");
                }

                reserved.Add(code);
                var asset = Asset.Create(code, plan.Details, plan.Status, plan.Configuration, now);
                equipment.Add(asset);
                equipment.Add(AssetEvent.Create(
                    asset.Id,
                    AssetEventKind.Created,
                    $"Lập hồ sơ tài sản (nhập từ file Excel, dòng {plan.Row}): {asset.Name} ({plan.Type.Name}), "
                    + $"{plan.Department?.Name ?? Warehouse}, {EquipmentText.LowerFirst(Asset.StatusLabel(asset.Status))}.",
                    actorId,
                    actorName,
                    now));
                created.Add(plan.ToDto(asset.Code));
            }

            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException ex)
        {
            return EquipmentErrors.Rule(ex);
        }
        catch (ConflictException)
        {
            return Error.Conflict(
                "equipment.code_conflict", "Có mã tài sản vừa được dùng cùng lúc ở nơi khác; chưa tài sản nào được nhập. Hãy bấm nhập lại.");
        }

        return new AssetImportResultDto(true, rowCount, [], created);
    }

    /// <summary>Dựng tài sản của một dòng; lỗi ghi vào <paramref name="errors"/> (một dòng có thể có nhiều lỗi), có lỗi thì null.</summary>
    private RowPlan? Plan(
        TabularSheetRow row,
        Header header,
        ImportContext context,
        List<AssetImportErrorDto> errors,
        List<(int Row, string Code)> codes,
        List<(int Row, string Serial)> serials)
    {
        var before = errors.Count;
        void Fail(AssetSheetField? field, string message) =>
            errors.Add(new AssetImportErrorDto(row.Number, field is { } f ? header.Label(f) : null, message));

        object? Cell(AssetSheetField field) =>
            header.Columns.TryGetValue(field, out var column) && column < row.Cells.Count ? row.Cells[column] : null;

        string? Text(AssetSheetField field) => AssetSheet.Text(Cell(field), AssetSheet.Columns.First(c => c.Field == field).Multiline);

        var name = Text(AssetSheetField.Name);
        if (name is null)
        {
            Fail(AssetSheetField.Name, "Thiếu tên tài sản.");
        }

        var type = ResolveType(Text(AssetSheetField.Type), context, message => Fail(AssetSheetField.Type, message));
        var department = ResolveDepartment(Text(AssetSheetField.Department), context, message => Fail(AssetSheetField.Department, message));

        var (status, statusError) = AssetSheet.Status(Cell(AssetSheetField.Status));
        if (statusError is not null)
        {
            Fail(AssetSheetField.Status, statusError);
        }

        var finalStatus = status ?? (department is null ? AssetStatus.InStock : AssetStatus.InUse);
        if (statusError is null && finalStatus == AssetStatus.InUse && department is null && Text(AssetSheetField.Department) is null)
        {
            Fail(AssetSheetField.Department, "Thiết bị Đang sử dụng phải có khoa sử dụng.");
        }

        DateOnly? DateOf(AssetSheetField field)
        {
            var (value, error) = AssetSheet.Date(Cell(field));
            if (error is not null)
            {
                Fail(field, error);
            }

            return value;
        }

        var purchaseDate = DateOf(AssetSheetField.PurchaseDate);
        var inServiceDate = DateOf(AssetSheetField.InServiceDate);
        var warrantyUntil = DateOf(AssetSheetField.WarrantyUntil);
        var (cost, costError) = AssetSheet.Money(Cell(AssetSheetField.Cost));
        if (costError is not null)
        {
            Fail(AssetSheetField.Cost, costError);
        }

        string? code = null;
        if (Text(AssetSheetField.Code) is { } typedCode)
        {
            code = EquipmentText.NormalizeCode(typedCode);
            if (!EquipmentText.IsAssetCode(code))
            {
                Fail(AssetSheetField.Code, $"Mã \"{typedCode}\" không hợp lệ: 1 đến {Asset.CodeMaxLength} ký tự gồm chữ không dấu, chữ số và - _ . /.");
                code = null;
            }
            else
            {
                codes.Add((row.Number, code));
            }
        }
        else if (!context.Settings.AutoAssetCode)
        {
            Fail(AssetSheetField.Code, "Ghi mã tài sản (tham số đang tắt tự sinh mã).");
        }

        var serial = Text(AssetSheetField.SerialNumber);
        if (serial is not null)
        {
            serials.Add((row.Number, serial));
        }

        AssetConfiguration configuration = AssetConfiguration.Empty;
        try
        {
            configuration = AssetConfiguration.Create(
                Text(AssetSheetField.Hostname),
                Text(AssetSheetField.IpAddress),
                Text(AssetSheetField.MacAddress),
                Text(AssetSheetField.Cpu),
                Text(AssetSheetField.Ram),
                Text(AssetSheetField.Storage),
                Text(AssetSheetField.OperatingSystem),
                Text(AssetSheetField.License),
                Text(AssetSheetField.Software),
                Text(AssetSheetField.Detail));
        }
        catch (DomainException ex)
        {
            Fail(null, ex.Message);
        }

        if (name is null || type is null || errors.Count > before)
        {
            return null;
        }

        var details = new AssetDetails(
            name,
            type.Id,
            Text(AssetSheetField.Manufacturer),
            Text(AssetSheetField.Model),
            serial,
            department?.Id,
            Text(AssetSheetField.Location),
            Text(AssetSheetField.AssignedTo),
            purchaseDate,
            inServiceDate,
            cost,
            Text(AssetSheetField.Supplier),
            warrantyUntil,
            Text(AssetSheetField.ContractNumber),
            Text(AssetSheetField.Notes));
        try
        {
            // Kiểm tra mọi quy tắc của hồ sơ (độ dài, ngày, trạng thái) bằng mã tạm; mã thật sinh lúc lưu.
            _ = Asset.Create(code ?? CheckCode, details, finalStatus, configuration, clock.UtcNow);
        }
        catch (DomainException ex)
        {
            Fail(null, ex.Message);
            return null;
        }

        return new RowPlan(row.Number, code, details, finalStatus, configuration, type, department);
    }

    private static EquipmentType? ResolveType(string? text, ImportContext context, Action<string> fail)
    {
        if (text is null)
        {
            fail("Thiếu loại thiết bị.");
            return null;
        }

        var code = EquipmentText.NormalizeCode(text);
        var key = AssetSheet.Normalize(text);
        var matches = context.Types.Where(t => t.Code == code).ToList();
        if (matches.Count == 0)
        {
            matches = [.. context.Types.Where(t => AssetSheet.Normalize(t.Name) == key)];
        }

        if (matches.Count == 0)
        {
            fail($"Không có loại thiết bị \"{text}\" (xem trang Hướng dẫn của file mẫu).");
            return null;
        }

        if (matches.Count > 1)
        {
            fail($"Có nhiều loại tên \"{text}\"; hãy ghi mã loại.");
            return null;
        }

        if (!matches[0].IsActive)
        {
            fail($"Loại \"{matches[0].Name}\" đã ngưng sử dụng.");
            return null;
        }

        return matches[0];
    }

    private static Department? ResolveDepartment(string? text, ImportContext context, Action<string> fail)
    {
        if (text is null)
        {
            return null;
        }

        var key = AssetSheet.Normalize(text);
        var matches = context.Departments.Where(d => string.Equals(d.Code, text.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count == 0)
        {
            matches = [.. context.Departments.Where(d => AssetSheet.Normalize(d.Name) == key || (d.ShortName is { } s && AssetSheet.Normalize(s) == key))];
        }

        if (matches.Count > 1 && matches.Count(d => d.IsActive) == 1)
        {
            matches = [.. matches.Where(d => d.IsActive)];
        }

        if (matches.Count == 0)
        {
            fail($"Không có khoa \"{text}\" (ghi mã hoặc tên khoa như trang Hướng dẫn của file mẫu; để trống là {Warehouse}).");
            return null;
        }

        if (matches.Count > 1)
        {
            fail($"Có nhiều khoa tên \"{text}\"; hãy ghi mã khoa.");
            return null;
        }

        if (!matches[0].IsActive)
        {
            fail($"Khoa \"{matches[0].Name}\" đã ngưng sử dụng.");
            return null;
        }

        return matches[0];
    }

    /// <summary>Mã, số serial lặp trong file hoặc đã có trên phần mềm (tránh nhập một máy hai lần).</summary>
    private async Task CheckDuplicatesAsync(
        Header header,
        List<(int Row, string Code)> codes,
        List<(int Row, string Serial)> serials,
        List<AssetImportErrorDto> errors,
        CancellationToken cancellationToken)
    {
        var codeLabel = header.Label(AssetSheetField.Code);
        foreach (var group in codes.GroupBy(c => c.Code, StringComparer.Ordinal).Where(g => g.Count() > 1))
        {
            var first = group.First().Row;
            errors.AddRange(group.Skip(1).Select(c => new AssetImportErrorDto(c.Row, codeLabel, $"Mã {c.Code} lặp với dòng {first}.")));
        }

        var existing = await equipment.FindExistingCodesAsync([.. codes.Select(c => c.Code)], cancellationToken).ConfigureAwait(false);
        var taken = existing.ToHashSet(StringComparer.Ordinal);
        errors.AddRange(codes.Where(c => taken.Contains(c.Code))
            .Select(c => new AssetImportErrorDto(c.Row, codeLabel, $"Mã {c.Code} đã có trên phần mềm.")));

        var serialLabel = header.Label(AssetSheetField.SerialNumber);
        foreach (var group in serials.GroupBy(s => s.Serial, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            var first = group.First().Row;
            errors.AddRange(group.Skip(1).Select(s => new AssetImportErrorDto(s.Row, serialLabel, $"Số serial {s.Serial} lặp với dòng {first}.")));
        }

        var owners = await equipment.FindCodesBySerialAsync([.. serials.Select(s => s.Serial)], cancellationToken).ConfigureAwait(false);
        errors.AddRange(serials.Where(s => owners.ContainsKey(s.Serial))
            .Select(s => new AssetImportErrorDto(s.Row, serialLabel, $"Số serial {s.Serial} đã có ở tài sản {owners[s.Serial]}.")));
        // Sắp theo dòng, giữ thứ tự lỗi trong cùng một dòng (OrderBy ổn định, List.Sort thì không).
        var sorted = errors.OrderBy(e => e.Row).ToList();
        errors.Clear();
        errors.AddRange(sorted);
    }

    private static List<AssetImportErrorDto> Limit(List<AssetImportErrorDto> errors)
    {
        if (errors.Count <= MaxErrors)
        {
            return errors;
        }

        var shown = errors.Take(MaxErrors).ToList();
        shown.Add(new AssetImportErrorDto(
            errors[MaxErrors].Row, null, $"Còn {(errors.Count - MaxErrors).ToString("N0", Vietnamese)} lỗi khác; sửa các lỗi trên rồi kiểm tra lại."));
        return shown;
    }

    /// <summary>Dòng tiêu đề: dòng đầu tiên (trong 10 dòng đầu) có cột Tên tài sản và Loại thiết bị; cột lặp tên thì lấy cột đầu.</summary>
    private static Header? FindHeader(TabularSheet sheet)
    {
        for (var i = 0; i < Math.Min(HeaderSearchRows, sheet.Rows.Count); i++)
        {
            var columns = new Dictionary<AssetSheetField, int>();
            var labels = new Dictionary<AssetSheetField, string>();
            var cells = sheet.Rows[i].Cells;
            for (var c = 0; c < cells.Count; c++)
            {
                if (cells[c] is string text && AssetSheet.Match(text) is { } field && columns.TryAdd(field, c))
                {
                    labels[field] = text.Trim();
                }
            }

            if (columns.ContainsKey(AssetSheetField.Name) && columns.ContainsKey(AssetSheetField.Type))
            {
                return new Header(i, columns, labels);
            }
        }

        return null;
    }

    private async Task<ImportContext> LoadContextAsync(CancellationToken cancellationToken) => new(
        await settings.CurrentAsync(cancellationToken).ConfigureAwait(false),
        await equipment.ListTypesAsync(cancellationToken).ConfigureAwait(false),
        await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false));

    private static byte[]? Decode(string? base64)
    {
        if (string.IsNullOrWhiteSpace(base64))
        {
            return null;
        }

        var comma = base64.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? base64.IndexOf(',', StringComparison.Ordinal) : -1;
        var payload = (comma >= 0 ? base64[(comma + 1)..] : base64).Trim();
        if (payload.Length > (MaxImportBytes * 4 / 3) + 8)
        {
            // Lớn hơn giới hạn: trả về mảng vượt cỡ để báo "File quá 1 MB" mà không phải giải mã.
            return new byte[MaxImportBytes + 1];
        }

        var buffer = new byte[(payload.Length * 3 / 4) + 3];
        return Convert.TryFromBase64String(payload, buffer, out var written) && written > 0 ? buffer[..written] : null;
    }

    private async Task<Result<AssetFile>> WriteAsync(TabularData data, string fileName, CancellationToken cancellationToken)
    {
        var writer = writers.First(w => w.Format == ExportFormat.Xlsx);
        using var stream = new MemoryStream();
        await writer.WriteAsync(data, stream, cancellationToken).ConfigureAwait(false);
        return new AssetFile(stream.ToArray(), writer.ContentType, $"{fileName}.{writer.FileExtension}");
    }

    private static List<TabularColumn> WriterColumns() => [.. AssetSheet.Columns.Select(c => new TabularColumn(c.Header, c.Kind, c.Width))];

    private static IReadOnlyList<object?> ExportRow(Asset a, IReadOnlyDictionary<Guid, EquipmentType> types, IReadOnlyDictionary<Guid, string> names)
    {
        var c = a.Configuration;
        return AssetSheet.Columns.Select(column => column.Field switch
        {
            AssetSheetField.Code => a.Code,
            AssetSheetField.Name => a.Name,
            AssetSheetField.Type => types.TryGetValue(a.TypeId, out var type) ? type.Name : null,
            AssetSheetField.Manufacturer => a.Manufacturer,
            AssetSheetField.Model => a.Model,
            AssetSheetField.SerialNumber => a.SerialNumber,
            AssetSheetField.Department => AssetService.DepartmentName(a.DepartmentId, names),
            AssetSheetField.Location => a.Location,
            AssetSheetField.AssignedTo => a.AssignedTo,
            AssetSheetField.Status => Asset.StatusLabel(a.Status),
            AssetSheetField.PurchaseDate => a.PurchaseDate,
            AssetSheetField.InServiceDate => a.InServiceDate,
            AssetSheetField.Cost => (long)decimal.Round(a.Cost, 0),
            AssetSheetField.Supplier => a.Supplier,
            AssetSheetField.WarrantyUntil => a.WarrantyUntil,
            AssetSheetField.ContractNumber => a.ContractNumber,
            AssetSheetField.Notes => a.Notes,
            AssetSheetField.Hostname => c.Hostname,
            AssetSheetField.IpAddress => c.IpAddress,
            AssetSheetField.MacAddress => c.MacAddress,
            AssetSheetField.Cpu => c.Cpu,
            AssetSheetField.Ram => c.Ram,
            AssetSheetField.Storage => c.Storage,
            AssetSheetField.OperatingSystem => c.OperatingSystem,
            AssetSheetField.License => c.License,
            AssetSheetField.Software => c.Software,
            AssetSheetField.Detail => c.Detail,
            _ => (object?)null,
        }).ToList();
    }

    private static async IAsyncEnumerable<IReadOnlyList<object?>> Rows(IEnumerable<IReadOnlyList<object?>> rows)
    {
        foreach (var row in rows)
        {
            yield return row;
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }

    private static string DescribeFilter(
        AssetListQuery query, string? text, IReadOnlyDictionary<Guid, EquipmentType> types, IReadOnlyDictionary<Guid, string> names, bool scoped)
    {
        var parts = new List<string>();
        if (text is not null)
        {
            parts.Add($"tìm \"{text}\"");
        }

        if (query.DepartmentId is { } department)
        {
            parts.Add(names.GetValueOrDefault(department) ?? department.ToString());
        }

        if (query.WarehouseOnly)
        {
            parts.Add(Warehouse);
        }

        if (query.TypeId is { } typeId)
        {
            parts.Add("loại " + (types.TryGetValue(typeId, out var type) ? type.Name : typeId.ToString()));
        }

        if (query.Status is { } status)
        {
            parts.Add("trạng thái " + Asset.StatusLabel(status));
        }

        var joined = string.Join("; ", parts);
        var filter = parts.Count == 0 ? "Mọi tài sản" : char.ToUpper(joined[0], Vietnamese) + joined[1..];
        return scoped ? filter + " (các khoa của người xuất)" : filter;
    }

    private async Task<IReadOnlyDictionary<Guid, string>> DepartmentNamesAsync(CancellationToken cancellationToken) =>
        (await departments.ListAsync(includeInactive: true, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id, d => d.Name);

    private async Task<(Guid? Id, string Name)> ActorAsync(CancellationToken cancellationToken)
    {
        var user = currentUser.UserId is { } id ? await users.GetByIdAsync(id, cancellationToken).ConfigureAwait(false) : null;
        return (currentUser.UserId, user?.FullName ?? currentUser.UserName ?? "Không rõ");
    }

    /// <summary>Dòng tiêu đề: vị trí trong các dòng đã đọc, cột của từng trường, tên cột như trên file (dùng trong thông báo lỗi).</summary>
    private sealed record Header(int Index, IReadOnlyDictionary<AssetSheetField, int> Columns, IReadOnlyDictionary<AssetSheetField, string> Labels)
    {
        public string Label(AssetSheetField field) =>
            Labels.TryGetValue(field, out var label) ? label : AssetSheet.Columns.First(c => c.Field == field).Header;
    }

    private sealed record ImportContext(EquipmentSettings Settings, IReadOnlyList<EquipmentType> Types, IReadOnlyList<Department> Departments);

    private sealed record RowPlan(
        int Row, string? Code, AssetDetails Details, AssetStatus Status, AssetConfiguration Configuration, EquipmentType Type, Department? Department)
    {
        public AssetImportRowDto ToDto(string? code) => new(Row, code, Details.Name, Type.Name, Department?.Name, Status);
    }
}

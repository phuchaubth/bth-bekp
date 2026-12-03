using Consent.Domain.Departments;
using Consent.Domain.Equipment;

namespace Consent.Application.Equipment;

/// <summary>Sinh mã tài sản theo mẫu trong tham số (quyết định 70), dùng khi lập một hồ sơ và khi nhập nhiều tài sản từ Excel (quyết định 72).</summary>
internal static class AssetCodes
{
    /// <summary>Số lần thử khi mã sinh ra trùng mã đã gõ tay trước đó.</summary>
    internal const int Attempts = 5;

    /// <summary>
    /// Mã mới theo mẫu: số thứ tự tăng dần (sequence) nên không trùng nhau; vẫn bỏ qua mã đã có trên phần mềm hoặc trong
    /// <paramref name="reserved"/> (mã các dòng khác của cùng file nhập). Thử <see cref="Attempts"/> lần không được thì null.
    /// </summary>
    internal static async Task<string?> GenerateAsync(
        IAssetNumberGenerator numbers,
        IEquipmentRepository equipment,
        EquipmentSettings settings,
        EquipmentType type,
        Department? department,
        int year,
        IReadOnlySet<string>? reserved,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            var number = await numbers.NextAsync(cancellationToken).ConfigureAwait(false);
            var generated = AssetCodeFormat.Format(
                settings.AssetCodePattern,
                type.Code,
                AssetCodeFormat.DepartmentToken(department?.ShortName, department?.Code),
                year,
                number);
            if (reserved?.Contains(generated) != true
                && !await equipment.AssetCodeExistsAsync(generated, null, cancellationToken).ConfigureAwait(false))
            {
                return generated;
            }
        }

        return null;
    }
}

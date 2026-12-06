using System.Text.RegularExpressions;

namespace CEMIS.Common;

/// <summary>
/// Chuẩn hóa nhãn hiển thị tên kỳ báo cáo khi xuất báo cáo (loại bỏ hậu tố trình bày "(Demo)")
/// mà không sửa dữ liệu gốc trong PostgreSQL hay mã chứng từ nghiệp vụ.
/// </summary>
public static partial class DisplayTextHelper
{
    private static readonly Regex ParentheticalDemoRegex = new(@"\s*\(\s*demo\s*\)\s*", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex TrailingDashDemoRegex = new(@"\s*[-–—]\s*demo\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex MultiSpaceRegex = new(@"\s+", RegexOptions.Compiled);

    public static string FormatPeriodName(string? tenKy)
    {
        if (string.IsNullOrWhiteSpace(tenKy))
            return string.Empty;

        var cleaned = ParentheticalDemoRegex.Replace(tenKy, " ");
        cleaned = TrailingDashDemoRegex.Replace(cleaned, string.Empty);
        cleaned = MultiSpaceRegex.Replace(cleaned, " ").Trim();
        return string.IsNullOrEmpty(cleaned) ? tenKy.Trim() : cleaned;
    }
}

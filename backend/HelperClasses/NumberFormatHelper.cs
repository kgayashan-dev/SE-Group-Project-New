namespace backend.HelperClasses;

/// <summary>
/// Unified Number & Quantity Formatting Helper for Reports, Exports, and Documents.
/// 
/// Enforces enterprise consistency:
/// - Whole-number counts without decimal places (e.g. 22 employees, 5 records, 22 scheduled days).
/// - Preserve meaningful fractions for leave days, worked days, and hours (e.g. 0.5 day, 7.5 hrs)
///   without forcing a trailing .0 on whole values.
/// - Monetary amounts with 2 decimal places and currency label (e.g. LKR 1,000.25, LKR 0.00).
/// - Percentages and multipliers formatted according to actual precision without unnecessary trailing zeros.
/// </summary>
public static class NumberFormatHelper
{
    // Whole counts (employees, records, etc.)
    public static string FormatCount(long val) => val.ToString("#,##0");
    public static string FormatCount(int val) => val.ToString("#,##0");
    public static string FormatCount(decimal val) => Math.Round(val).ToString("#,##0");

    // Meaningful quantities (days, hours, leave balances) preserving fractions without trailing zeros
    public static string FormatQuantity(decimal val) => val.ToString("#,##0.##");
    public static string FormatQuantity(double val) => val.ToString("#,##0.##");
    public static string FormatQuantity(float val) => val.ToString("#,##0.##");

    // Days with unit: 1 or 0.5 -> "day", other -> "days"
    public static string FormatDays(decimal val, bool showUnit = false)
    {
        var formatted = FormatQuantity(val);
        return showUnit ? $"{formatted} {(val == 1m || val == 0.5m ? "day" : "days")}" : formatted;
    }
    public static string FormatDays(double val, bool showUnit = false)
    {
        var formatted = FormatQuantity(val);
        return showUnit ? $"{formatted} {(val == 1.0 || val == 0.5 ? "day" : "days")}" : formatted;
    }

    // Hours with unit: 1 or 0.5 -> "hr", other -> "hrs"
    public static string FormatHours(decimal val, bool showUnit = false)
    {
        var formatted = FormatQuantity(val);
        return showUnit ? $"{formatted} {(val == 1m || val == 0.5m ? "hr" : "hrs")}" : formatted;
    }
    public static string FormatHours(double val, bool showUnit = false)
    {
        var formatted = FormatQuantity(val);
        return showUnit ? $"{formatted} {(val == 1.0 || val == 0.5 ? "hr" : "hrs")}" : formatted;
    }

    // Minutes with unit: "mins"
    public static string FormatMinutes(decimal val, bool showUnit = false)
    {
        var formatted = FormatCount(val);
        return showUnit ? $"{formatted} mins" : formatted;
    }

    // Monetary amounts: 2 decimal places with currency prefix (safe against pre-existing currency strings)
    public static string FormatCurrency(decimal val, string currency = "LKR") => $"{currency} {val:N2}";
    public static string FormatCurrency(double val, string currency = "LKR") => $"{currency} {val:N2}";
    public static string FormatCurrency(string? val, string currency = "LKR")
    {
        if (string.IsNullOrWhiteSpace(val)) return $"{currency} 0.00";
        var cleaned = val.Trim();
        // If string already starts with "LKR", "LKR LKR", "Rs.", etc., strip leading non-numeric currency labels to prevent double-prefixing
        cleaned = System.Text.RegularExpressions.Regex.Replace(cleaned, @"^(?:[A-Za-z$€£¥.]+\s*)+", "");
        cleaned = cleaned.Replace(",", "");
        if (decimal.TryParse(cleaned, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out decimal dec))
        {
            return $"{currency} {dec:N2}";
        }
        return $"{currency} 0.00";
    }

    // Percentages without unnecessary trailing zeros
    public static string FormatPercentage(decimal val) => val.ToString("0.##") + "%";
    public static string FormatPercentage(double val) => val.ToString("0.##") + "%";

    // Multipliers
    public static string FormatMultiplier(decimal val) => val.ToString("0.##") + "x";
    public static string FormatMultiplier(double val) => val.ToString("0.##") + "x";
}

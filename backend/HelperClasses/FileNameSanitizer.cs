using System.Text;
using System.Text.RegularExpressions;

namespace backend.HelperClasses;

// Defines the file name sanitizer behavior and data used by this feature.
public static class FileNameSanitizer
{
    private static readonly HashSet<char> InvalidChars = new(
        Path.GetInvalidFileNameChars().Concat(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|', '\r', '\n', '\t' }));

    /// <summary>
    /// Sanitizes an input string to create a safe, valid file name across Windows, macOS, and Linux filesystems.
    /// Removes path delimiters, control characters, CR/LF, quotes, and invalid symbols.
    /// Collapses consecutive whitespace and replaces unsafe sequences with underscores.
    /// Truncates to maxLength (default 100) while preserving the file extension, falling back to a safe default if empty.
    /// </summary>
    public static string Sanitize(string? input, string fallback = "document", int maxLength = 100)
    {
        if (string.IsNullOrWhiteSpace(input))
            return string.IsNullOrWhiteSpace(fallback) ? "document" : fallback.Trim();

        var sb = new StringBuilder();
        foreach (char c in input)
        {
            if (char.IsControl(c) || InvalidChars.Contains(c))
            {
                sb.Append('_');
            }
            else
            {
                sb.Append(c);
            }
        }

        string result = sb.ToString();

        // Collapse multiple whitespace or underscore characters into single underscore
        result = Regex.Replace(result, @"[\s_]+", "_").Trim('_', ' ', '.');

        if (string.IsNullOrWhiteSpace(result))
            result = string.IsNullOrWhiteSpace(fallback) ? "document" : fallback.Trim();

        if (result.Length > maxLength)
        {
            var ext = Path.GetExtension(result);
            if (!string.IsNullOrEmpty(ext) && ext.Length < maxLength)
            {
                var baseName = Path.GetFileNameWithoutExtension(result);
                var allowedBaseLength = maxLength - ext.Length;
                if (allowedBaseLength > 0 && baseName.Length > allowedBaseLength)
                {
                    baseName = baseName.Substring(0, allowedBaseLength).TrimEnd('_', ' ', '.');
                }
                result = baseName + ext;
            }
            else
            {
                result = result.Substring(0, maxLength).TrimEnd('_', ' ', '.');
            }
        }

        return string.IsNullOrWhiteSpace(result) ? "document" : result;
    }
}

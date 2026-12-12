using System;
using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;

namespace backend.Services.Notification;

// Defines the operations that notification template renderer implementations must provide.
public interface INotificationTemplateRenderer
{
    string Render(string template, IReadOnlyDictionary<string, object?> payload);
    string SanitizeActionUrl(string? rawUrl);
}

// Defines the notification template renderer behavior and data used by this feature.
public class NotificationTemplateRenderer : INotificationTemplateRenderer
{
    private static readonly Regex PlaceholderRegex = new(@"\{{1,2}([a-zA-Z0-9_]+)\}{1,2}", RegexOptions.Compiled);
    private static readonly string[] ApprovedRoutePrefixes =
    {
        "/main/leave/",
        "/main/attendance/",
        "/main/hr/",
        "/main/payroll/",
        "/main/reports",
        "/main/dashboard",
        "/main/audit",
        "/main/settings",
        "/main/my-reports",
        "/main/notifications"
    };

    // Builds the output for render from the supplied data.
    public string Render(string template, IReadOnlyDictionary<string, object?> payload)
    {
        if (string.IsNullOrWhiteSpace(template)) return string.Empty;

        return PlaceholderRegex.Replace(template, match =>
        {
            var key = match.Groups[1].Value;
            if (payload != null && payload.TryGetValue(key, out var rawVal) && rawVal != null)
            {
                var strVal = rawVal.ToString() ?? string.Empty;

                // Format Dates cleanly if ISO or parseable
                if (DateTime.TryParse(strVal, out var dtVal))
                {
                    if (strVal.Length <= 10) // Date only
                    {
                        strVal = dtVal.ToString("yyyy-MM-dd");
                    }
                    else
                    {
                        strVal = dtVal.ToString("yyyy-MM-dd HH:mm");
                    }
                }

                // Sanitize / HTML encode user-provided string to prevent script injection
                return WebUtility.HtmlEncode(strVal);
            }

            // Fallback for missing optional placeholder: return empty string
            return string.Empty;
        });
    }

    // Performs sanitize action url for this feature.
    public string SanitizeActionUrl(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl)) return "/main/dashboard";

        var trimmed = rawUrl.Trim();

        // Reject external URLs or protocols (javascript:, http:, https:, data:, //)
        if (trimmed.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            return "/main/dashboard";
        }

        // Must begin with /
        if (!trimmed.StartsWith("/"))
        {
            trimmed = "/" + trimmed;
        }

        // Must match approved application route prefix
        foreach (var prefix in ApprovedRoutePrefixes)
        {
            if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return trimmed;
            }
        }

        return "/main/dashboard";
    }
}

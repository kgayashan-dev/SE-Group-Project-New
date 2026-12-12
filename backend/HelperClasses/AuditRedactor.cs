using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace backend.HelperClasses;

// Defines the audit redactor behavior and data used by this feature.
public static class AuditRedactor
{
    private static readonly HashSet<string> SensitiveKeyWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "pwd", "passwordhash", "storedhash", "token", "accesstoken",
        "refreshtoken", "secret", "gatewaysecret", "authheader", "authorization",
        "cookie", "sessionid", "biometric", "biometrictemplate", "privatekey",
        "encryptionkey", "cvv", "pin", "salt"
    };

    private static readonly HashSet<string> BankAccountKeyWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "bankaccount", "bankaccountnumber", "accountnumber", "accountno",
        "accno", "accnumber", "bankacc", "bankaccno"
    };

    /// <summary>
    /// Redacts sensitive credentials and masks bank account details from JSON strings.
    /// Returns safely redacted JSON or sanitized text.
    /// </summary>
    public static string? RedactJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return json;

        try
        {
            var node = JsonNode.Parse(json);
            if (node != null)
            {
                RedactJsonNode(node);
                return node.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
            }
        }
        catch
        {
            // If not JSON, apply regex redaction on sensitive patterns
            return RedactPlainText(json);
        }

        return json;
    }

    /// <summary>
    /// Masks a bank account string into standard enterprise format (e.g., ******4821).
    /// </summary>
    public static string MaskBankAccount(string? account)
    {
        if (string.IsNullOrWhiteSpace(account))
            return string.Empty;

        var trimmed = account.Trim();
        if (trimmed.Length <= 4)
            return "****";

        var suffix = trimmed[^4..];
        return $"******{suffix}";
    }

    /// <summary>
    /// Recursively traverses and redacts a JSON node.
    /// </summary>
    private static void RedactJsonNode(JsonNode? node)
    {
        if (node is JsonObject obj)
        {
            var propertyNames = obj.Select(kvp => kvp.Key).ToList();
            foreach (var prop in propertyNames)
            {
                var val = obj[prop];
                if (IsSensitiveKey(prop))
                {
                    obj[prop] = "[REDACTED]";
                }
                else if (IsBankAccountKey(prop))
                {
                    var rawVal = val?.ToString();
                    obj[prop] = MaskBankAccount(rawVal);
                }
                else if (val is JsonObject or JsonArray)
                {
                    RedactJsonNode(val);
                }
            }
        }
        else if (node is JsonArray arr)
        {
            foreach (var item in arr)
            {
                RedactJsonNode(item);
            }
        }
    }

    // Checks whether the sensitive key meets the required conditions.
    private static bool IsSensitiveKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return false;
        var cleanKey = Regex.Replace(key, "[^a-zA-Z0-9]", "");
        return SensitiveKeyWords.Any(s => cleanKey.Contains(s, StringComparison.OrdinalIgnoreCase));
    }

    // Checks whether the bank account key meets the required conditions.
    private static bool IsBankAccountKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return false;
        var cleanKey = Regex.Replace(key, "[^a-zA-Z0-9]", "");
        return BankAccountKeyWords.Any(b => cleanKey.Contains(b, StringComparison.OrdinalIgnoreCase));
    }

    // Performs redact plain text for this feature.
    private static string RedactPlainText(string text)
    {
        var redacted = Regex.Replace(text, @"(password|pwd|secret|token)\s*[:=]\s*['""]?[^'"";\s]+['""]?", "$1=[REDACTED]", RegexOptions.IgnoreCase);
        redacted = Regex.Replace(redacted, @"\b(\d{6,14})(\d{4})\b", "******$2");
        return redacted;
    }
}

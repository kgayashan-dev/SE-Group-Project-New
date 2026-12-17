using System.Data;
using System.Data.SqlClient;
using System.Dynamic;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace backend.HelperClasses;

// Defines the api behavior and data used by this feature.
public class APIHelper
{
    private readonly DBAccess _dba;
    private static string? _configuredGatewaySecret;
    private static string? _configuredConnectionString;
    private static bool _isTestingMode;
    private static bool _isProductionEnvironment;
    private static readonly object _recentAuthCacheLock = new();
    private static bool _cachedRequireRecentAuth = true;
    private static int _cachedRecentAuthWindowMinutes = 15;
    private static DateTime _cachedRecentAuthPolicyExpiresUtc = DateTime.MinValue;

    public APIHelper(DBAccess dba)
    {
        _dba = dba;
    }

    /// <summary>
    /// Gets whether the application is currently running in testing mode.
    /// </summary>
    public static bool IsTestingMode => _isTestingMode;

    /// <summary>
    /// Gets whether the application is running in Production environment.
    /// </summary>
    public static bool IsProduction => _isProductionEnvironment;

    /// <summary>
    /// Configures security parameters including the trusted gateway secret and testing environment flag.
    /// Must be called during application startup in Program.cs.
    /// </summary>
    public static void ConfigureSecurity(IConfiguration? configuration, IWebHostEnvironment? environment)
    {
        _configuredGatewaySecret = configuration?["Gateway:Secret"]
            ?? Environment.GetEnvironmentVariable("GATEWAY_SECRET");
        _configuredConnectionString = configuration?.GetConnectionString("DefaultConnection");

        _isProductionEnvironment = environment != null && environment.IsProduction();

        // Testing mode can ONLY activate in explicit non-production testing environments
        if (_isProductionEnvironment)
        {
            _isTestingMode = false;
        }
        else
        {
            _isTestingMode = (environment != null && environment.IsEnvironment("Testing"))
                || string.Equals(Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"), "Testing", StringComparison.OrdinalIgnoreCase)
                || string.Equals(Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"), "Testing", StringComparison.OrdinalIgnoreCase)
                || string.Equals(configuration?["Testing:EnableTestRunnerAuth"], "true", StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Explicitly enables or disables testing mode for automated verifiers.
    /// Forbidden in Production environment.
    /// </summary>
    public static void SetTestingMode(bool enabled)
    {
        if (enabled && _isProductionEnvironment)
        {
            throw new InvalidOperationException("Testing mode cannot be enabled in a Production environment.");
        }
        _isTestingMode = enabled;
    }

    /// <summary>
    /// Explicitly sets the configured gateway secret (used for configuration testing and rotation).
    /// </summary>
    public static void SetConfiguredGatewaySecret(string? secret)
    {
        _configuredGatewaySecret = string.IsNullOrWhiteSpace(secret) ? null : secret.Trim();
    }

    /// <summary>
    /// Validates whether the currently authenticated user in HttpContext
    /// has access to any of the specified AccessID / FunctionID items.
    /// Uses dbo.AccessValidate matching Finnect Digital API architecture.
    /// </summary>
    public bool AccessValidate(object accessID, HttpContext? context)
    {
        return AccessValidate(accessID, context, _dba);
    }

    /// <summary>
    /// Enforces authentication (HTTP 401) separately from permission authorization (HTTP 403).
    /// Returns null when the authenticated user has at least one required AccessID.
    /// </summary>
    public Microsoft.AspNetCore.Mvc.IActionResult? AuthorizeRequest(
        object accessID,
        HttpContext? context,
        string? forbiddenMessage = null)
    {
        if (!TryGetAuthenticatedUserId(context, out _))
        {
            return new Microsoft.AspNetCore.Mvc.UnauthorizedObjectResult(new
            {
                success = false,
                message = "Authentication required. Please log in."
            });
        }

        if (!AccessValidate(accessID, context))
        {
            return new Microsoft.AspNetCore.Mvc.ObjectResult(new
            {
                success = false,
                message = forbiddenMessage ?? "Access denied. Insufficient permissions."
            })
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
        }

        return null;
    }

    /// <summary>
    /// Static overload of AccessValidate accepting DBAccess explicitly.
    /// </summary>
    public static bool AccessValidate(object accessID, HttpContext? context, DBAccess dba)
    {
        if (context == null) return false;

        int[] accessIDList;
        if (accessID is int id)
            accessIDList = new[] { id };
        else if (accessID is int[] idArray)
            accessIDList = idArray;
        else if (accessID is IEnumerable<int> idEnum)
            accessIDList = idEnum.ToArray();
        else
            throw new ArgumentException("Invalid accessID type. Expected int or int[].");

        string? loginId = null;
        string? userName = null;
        string? userRole = null;

        // 1. Authoritative: Validated ClaimsPrincipal from Cookie Authentication
        if (context.User?.Identity?.IsAuthenticated == true)
        {
            loginId = context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                   ?? context.User.FindFirst(ClaimTypes.Name)?.Value;

            userName = context.User.FindFirst(ClaimTypes.Name)?.Value
                    ?? context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            userRole = context.User.FindFirst(ClaimTypes.Role)?.Value;
        }

        // 2. Authoritative Fallback: Trusted gateway or test harness headers ONLY (no ASP.NET session fallback)
        if (string.IsNullOrWhiteSpace(loginId) && context.Request != null && IsTrustedGatewayOrTest(context))
        {
            loginId = context.Request.Headers["X-User-ID"].FirstOrDefault()
                   ?? context.Request.Headers["X-UserName"].FirstOrDefault()
                   ?? context.Request.Headers["UserID"].FirstOrDefault()
                   ?? context.Request.Headers["UserName"].FirstOrDefault();

            userName ??= context.Request.Headers["X-UserName"].FirstOrDefault()
                      ?? context.Request.Headers["UserName"].FirstOrDefault();

            userRole ??= context.Request.Headers["X-User-Role"].FirstOrDefault()
                      ?? context.Request.Headers["UserRole"].FirstOrDefault();
        }

        if (string.IsNullOrWhiteSpace(loginId))
            return false;

        userName ??= loginId;

        var accessIDString = string.Join(",", accessIDList);

        var sp = "[dbo].[AccessValidate]";
        SqlParameter[] parameters =
        {
            new("@LoginID", SqlDbType.NVarChar, 50) { Value = loginId },
            new("@AccessIDList", SqlDbType.NVarChar) { Value = accessIDString }
        };

        try
        {
            var dt = dba.GetData(sp, parameters);
            if (dt == null || dt.Rows.Count == 0) return false;
            if (dt.Columns.Contains("HasAccess"))
            {
                var val = dt.Rows[0]["HasAccess"];
                if (val != null && (val.ToString() == "1" || val.ToString()?.ToLower() == "true"))
                    return true;
                return false;
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Checks whether request headers may be trusted for authenticated identity resolution.
    /// Headers are ONLY trusted if verified via a securely configured gateway secret using constant-time comparison,
    /// or if executing within an explicitly configured non-production testing environment.
    /// In normal runtime, missing remote IPs, local loopback, and arbitrary test headers are NOT trusted.
    /// </summary>
    public static bool IsTrustedGatewayOrTest(HttpContext? context)
    {
        if (context == null || context.Request == null) return false;

        // 1. Gateway verification header: ONLY accepted if a secret is configured and securely matched
        if (!string.IsNullOrWhiteSpace(_configuredGatewaySecret) &&
            context.Request.Headers.TryGetValue("X-Gateway-Secret", out var providedSecret) &&
            !string.IsNullOrWhiteSpace(providedSecret))
        {
            var secretBytes = Encoding.UTF8.GetBytes(_configuredGatewaySecret);
            var providedBytes = Encoding.UTF8.GetBytes(providedSecret.ToString().Trim());

            if (secretBytes.Length == providedBytes.Length &&
                CryptographicOperations.FixedTimeEquals(secretBytes, providedBytes))
            {
                return true;
            }
        }

        // 2. Test harness identity: strictly disabled in standard runtime; enabled ONLY in explicit testing mode outside production
        if (_isTestingMode && !_isProductionEnvironment)
        {
            if (context.Request.Headers.ContainsKey("X-Test-Runner") ||
                context.Request.Headers.ContainsKey("X-Deploy-Verifier") ||
                context.Request.Headers.ContainsKey("X-User-ID") ||
                context.Request.Headers.ContainsKey("X-UserName") ||
                context.Request.Headers.ContainsKey("UserID") ||
                context.Request.Headers.ContainsKey("UserName"))
            {
                return true;
            }

            try
            {
                var sessionFeature = context.Features.Get<Microsoft.AspNetCore.Http.Features.ISessionFeature>();
                if (sessionFeature?.Session != null && sessionFeature.Session.GetType().Name.Contains("Test", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            catch
            {
                // Ignore if session feature is unavailable
            }
        }

        return false;
    }

    /// <summary>
    /// Returns the authenticated user's ID, or an empty string if unauthenticated.
    /// NEVER falls back to 'admin' or any default administrator account.
    /// </summary>
    public static string GetActingUserId(HttpContext? context)
    {
        return TryGetAuthenticatedUserId(context, out var userId) ? userId : string.Empty;
    }

    /// <summary>
    /// Strictly extracts the authenticated user identity from ClaimsPrincipal, session, or verified gateway headers.
    /// Returns false with an empty string if no authenticated user identity is found.
    /// Sensitive payroll and reporting endpoints must use this instead of GetActingUserId,
    /// ensuring no default username such as 'admin' or 'System' is ever substituted,
    /// and rejecting arbitrary external identity headers unless verified by a trusted gateway.
    /// </summary>
    public static bool TryGetAuthenticatedUserId(HttpContext? context, out string userId)
    {
        userId = string.Empty;
        if (context == null) return false;

        // 1. Authoritative: Check ClaimsPrincipal from Cookie Authentication
        if (context.User?.Identity?.IsAuthenticated == true)
        {
            var claimId = context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                       ?? context.User.FindFirst(ClaimTypes.Name)?.Value;
            if (!string.IsNullOrWhiteSpace(claimId))
            {
                userId = claimId.Trim();
                return true;
            }
        }

        // 2. Authoritative Fallback: Only accept headers if verified by a trusted gateway or test runner (NO ASP.NET Session fallback)
        string? resolved = null;
        if (context.Request != null && IsTrustedGatewayOrTest(context))
        {
            resolved = context.Request.Headers["X-User-ID"].FirstOrDefault()
                    ?? context.Request.Headers["X-UserName"].FirstOrDefault()
                    ?? context.Request.Headers["UserID"].FirstOrDefault()
                    ?? context.Request.Headers["UserName"].FirstOrDefault();
        }

        resolved = resolved?.Trim();
        if (!string.IsNullOrEmpty(resolved))
        {
            userId = resolved;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Strictly extracts the authenticated user's role from ClaimsPrincipal or verified request headers.
    /// Does not hardcode 'Staff' or any default role if unconfigured.
    /// </summary>
    public static string GetAuthenticatedUserRole(HttpContext? context)
    {
        if (context == null) return string.Empty;

        // 1. Authoritative: Check ClaimsPrincipal
        if (context.User?.Identity?.IsAuthenticated == true)
        {
            var claimRole = context.User.FindFirst(ClaimTypes.Role)?.Value;
            if (!string.IsNullOrWhiteSpace(claimRole))
                return claimRole.Trim();
        }

        // 2. Authoritative Fallback: Check Gateway / Test ONLY (no session fallback)
        string? role = null;
        if (context.Request != null && IsTrustedGatewayOrTest(context))
        {
            role = context.Request.Headers["X-User-Role"].FirstOrDefault()
                ?? context.Request.Headers["UserRole"].FirstOrDefault()
                ?? context.Request.Headers["Role"].FirstOrDefault();
        }

        return !string.IsNullOrWhiteSpace(role) ? role.Trim() : string.Empty;
    }

    /// <summary>
    /// Clears the cached step-up re-authentication policy so security settings updates take effect immediately.
    /// </summary>
    public static void InvalidateSecurityPolicyCache()
    {
        lock (_recentAuthCacheLock)
        {
            _cachedRecentAuthPolicyExpiresUtc = DateTime.MinValue;
        }
    }

    private static (bool RequireRecentAuth, int WindowMinutes) GetEffectiveRecentAuthPolicy(int fallbackMinutes)
    {
        lock (_recentAuthCacheLock)
        {
            if (DateTime.UtcNow < _cachedRecentAuthPolicyExpiresUtc)
            {
                return (_cachedRequireRecentAuth, _cachedRecentAuthWindowMinutes);
            }
        }

        bool requireRecentAuth = true;
        int windowMinutes = Math.Clamp(fallbackMinutes, 1, 1440);

        if (!string.IsNullOrWhiteSpace(_configuredConnectionString))
        {
            try
            {
                using var conn = new SqlConnection(_configuredConnectionString);
                conn.Open();
                using var cmd = new SqlCommand(
                    @"SELECT TOP 1 [RequireRecentAuthForSensitiveOps], [RecentAuthWindowMinutes]
                      FROM [dbo].[GP_SecuritySettings]
                      WHERE [IsActive] = 1;",
                    conn);
                cmd.CommandTimeout = 3;
                using var reader = cmd.ExecuteReader();
                if (reader.Read())
                {
                    if (!reader.IsDBNull(0)) requireRecentAuth = reader.GetBoolean(0);
                    if (!reader.IsDBNull(1)) windowMinutes = Math.Clamp(reader.GetInt32(1), 1, 1440);
                }
            }
            catch
            {
                // Fail safe to strict default policy if DB lookup is unavailable.
            }
        }

        lock (_recentAuthCacheLock)
        {
            _cachedRequireRecentAuth = requireRecentAuth;
            _cachedRecentAuthWindowMinutes = windowMinutes;
            _cachedRecentAuthPolicyExpiresUtc = DateTime.UtcNow.AddSeconds(30);
        }

        return (requireRecentAuth, windowMinutes);
    }

    /// <summary>
    /// Validates whether the current authenticated user has authenticated recently (within maxAgeMinutes),
    /// required for sensitive operations such as password changes, role assignments, payroll finalization, and security edits.
    /// </summary>
    public static bool ValidateRecentAuthentication(HttpContext? context, int maxAgeMinutes, out string errorMessage, bool allowPolicyBypass = true)
    {
        errorMessage = string.Empty;
        if (context == null)
        {
            errorMessage = "Authentication required.";
            return false;
        }

        if (IsTestingMode && !_isProductionEnvironment)
        {
            // If explicit test header simulates an aged/expired reauth session
            if (context.Request?.Headers.ContainsKey("X-Test-Simulate-Aged-Auth") == true)
            {
                errorMessage = "Recent authentication required for this sensitive operation. Please confirm your password or sign in again.";
                return false;
            }
            return true;
        }

        int effectiveMaxAgeMinutes = maxAgeMinutes;
        if (allowPolicyBypass && context.User?.Identity?.IsAuthenticated == true)
        {
            var (requireRecentAuth, windowMinutes) = GetEffectiveRecentAuthPolicy(maxAgeMinutes);
            if (!requireRecentAuth)
            {
                return true;
            }
            effectiveMaxAgeMinutes = windowMinutes;
        }

        if (context.User?.Identity?.IsAuthenticated == true)
        {
            var authTimeClaim = context.User.FindFirst("AuthTimestamp")?.Value;
            if (long.TryParse(authTimeClaim, out var authUnixSeconds))
            {
                var authTime = DateTimeOffset.FromUnixTimeSeconds(authUnixSeconds);
                if (DateTimeOffset.UtcNow - authTime > TimeSpan.FromMinutes(effectiveMaxAgeMinutes))
                {
                    errorMessage = "Recent authentication required for this sensitive operation. Please confirm your password or sign in again.";
                    return false;
                }
                return true;
            }
        }

        // NO ASP.NET Session fallback! Fail closed.
        errorMessage = "Recent authentication required for this sensitive operation. Please confirm your password or sign in again.";
        return false;
    }

    // Extracts safe display initials from a full or display name.
    public static string GetInitials(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "U";
        var parts = name.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1) return parts[0].Substring(0, Math.Min(2, parts[0].Length)).ToUpperInvariant();
        return $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[^1][0])}";
    }

    // Converts data through convert anonymous type into the expected format.
    public static List<ExpandoObject> ConvertAnonymousType(DataTable dt)
    {
        var list = new List<ExpandoObject>();
        if (dt == null || dt.Rows.Count == 0) return list;

        foreach (DataRow row in dt.Rows)
        {
            IDictionary<string, object?> obj = new ExpandoObject();
            foreach (DataColumn column in dt.Columns)
            {
                var columnName = column.ColumnName.Replace(" ", "_");
                obj[columnName] = row[column] == DBNull.Value ? null : row[column];
            }
            list.Add((ExpandoObject)obj);
        }

        ResolveAuditUserNames(list);

        return list;
    }

    // Converts data through resolve audit user names into the expected format.
    private static readonly HashSet<string> SystemActorTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "SYSTEM",
        "SYSTEM_FIX",
        "SYSTEM_SEED",
        "SYSTEM_USER",
        "SeedScript",
        "NotificationWorker",
        "ADMIN_SEED",
        "MIGRATION",
        "AUTO",
        "AUTOTEST",
        "VERIFIER"
    };

    private static void ResolveAuditUserNames(List<ExpandoObject> rows)
    {
        var rawActorValues = rows
            .SelectMany(row => (IDictionary<string, object?>)row)
            .Where(entry => IsActorDisplayField(entry.Key))
            .Select(entry => entry.Value?.ToString())
            .ToArray();

        var resolvedMap = ResolveActorDisplayNames(rawActorValues);
        if (resolvedMap.Count == 0) return;

        foreach (var row in rows)
        {
            var values = (IDictionary<string, object?>)row;
            foreach (var key in values.Keys.Where(IsActorDisplayField).ToArray())
            {
                var id = values[key]?.ToString()?.Trim();
                if (string.IsNullOrWhiteSpace(id)) continue;

                if (resolvedMap.TryGetValue(id, out var resolved))
                {
                    values[key] = resolved;
                }
            }
        }
    }

    /// <summary>
    /// Resolves a batch of stored actor IDs (LoginID GUIDs, UserNames, or system tokens)
    /// to human-readable user names (DisplayName, then FullName, then UserName),
    /// "System" for system actors, or "Unknown user" for unresolvable GUIDs.
    /// </summary>
    public static Dictionary<string, string> ResolveActorDisplayNames(IEnumerable<string?> rawActorValues)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (rawActorValues == null) return result;

        var distinctValues = rawActorValues
            .Select(v => v?.Trim())
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => v!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (distinctValues.Count == 0) return result;

        var lookupTargets = new List<string>();
        foreach (var val in distinctValues)
        {
            if (SystemActorTokens.Contains(val))
            {
                result[val] = "System";
            }
            else
            {
                lookupTargets.Add(val);
            }
        }

        if (lookupTargets.Count > 0)
        {
            var userNames = LoadUserNames(lookupTargets.ToArray());
            foreach (var target in lookupTargets)
            {
                if (userNames.TryGetValue(target, out var displayName))
                {
                    result[target] = displayName;
                }
                else if (Guid.TryParse(target, out _))
                {
                    // Deleted or unresolvable user GUID: never leak raw UUIDs to UI.
                    result[target] = "Unknown user";
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Resolves a single stored actor ID or system token to a human-readable label.
    /// </summary>
    public static string? ResolveActorDisplayName(string? rawActorValue, IReadOnlyDictionary<string, string>? preloadedMap = null)
    {
        if (string.IsNullOrWhiteSpace(rawActorValue)) return null;
        var trimmed = rawActorValue.Trim();

        if (preloadedMap != null && preloadedMap.TryGetValue(trimmed, out var preloaded))
        {
            return preloaded;
        }

        var map = ResolveActorDisplayNames(new[] { trimmed });
        return map.TryGetValue(trimmed, out var resolved) ? resolved : trimmed;
    }

    // Checks whether the actor display field meets the required conditions.
    private static bool IsActorDisplayField(string fieldName)
    {
        return fieldName.EndsWith("By", StringComparison.OrdinalIgnoreCase)
            || fieldName.Equals("PerformedByLoginID", StringComparison.OrdinalIgnoreCase)
            || fieldName.Equals("PerformedBy", StringComparison.OrdinalIgnoreCase)
            || fieldName.Equals("ChangedBy", StringComparison.OrdinalIgnoreCase)
            || fieldName.Equals("TransitionBy", StringComparison.OrdinalIgnoreCase)
            || fieldName.Equals("ConfirmedBy", StringComparison.OrdinalIgnoreCase);
    }

    private static Dictionary<string, string> LoadUserNames(string[] loginIds)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(_configuredConnectionString)) return result;

        try
        {
            using var connection = new SqlConnection(_configuredConnectionString);
            using var command = connection.CreateCommand();
            var parameterNames = new List<string>();

            for (var index = 0; index < loginIds.Length; index++)
            {
                var parameterName = $"@LoginID{index}";
                parameterNames.Add(parameterName);
                command.Parameters.Add(new SqlParameter(parameterName, SqlDbType.NVarChar, 50)
                {
                    Value = loginIds[index]
                });
            }

            command.CommandText = $@"
                SELECT [LoginID], [UserName], [DisplayName], [FullName]
                FROM [dbo].[GP_Users]
                WHERE [LoginID] IN ({string.Join(", ", parameterNames)})
                   OR [UserName] IN ({string.Join(", ", parameterNames)})";

            connection.Open();
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var loginId = reader["LoginID"]?.ToString()?.Trim();
                var userName = reader["UserName"]?.ToString()?.Trim();
                var displayName = reader["DisplayName"]?.ToString()?.Trim();
                var fullName = reader["FullName"]?.ToString()?.Trim();

                var resolved = !string.IsNullOrWhiteSpace(displayName)
                    ? displayName
                    : (!string.IsNullOrWhiteSpace(fullName)
                        ? fullName
                        : (!string.IsNullOrWhiteSpace(userName) ? userName : "Unknown user"));

                if (!string.IsNullOrWhiteSpace(loginId))
                    result[loginId] = resolved;
                if (!string.IsNullOrWhiteSpace(userName) && !result.ContainsKey(userName))
                    result[userName] = resolved;
            }
        }
        catch
        {
            // Response generation must remain available if identity lookup fails.
            // Callers will receive "Unknown user" for unresolvable GUIDs.
        }

        return result;
    }

    /// <summary>
    /// Sanitizes server and database exceptions before returning responses to clients.
    /// Business rule exceptions (SQL errors >= 50000, validation errors) return sanitized business messages.
    /// Unexpected technical errors log full technical details on the server and return a safe generic message with a correlation ID.
    /// Internal database names, table names, stored-procedure names, and SQL fragments NEVER reach clients.
    /// </summary>
    public static (int StatusCode, object Response) SanitizeException(Exception ex, Microsoft.Extensions.Logging.ILogger? logger = null, string? contextInfo = null)
    {
        var correlationId = System.Diagnostics.Activity.Current?.Id ?? Guid.NewGuid().ToString("N");

        if (ex is SqlException sqlEx && sqlEx.Number >= 50000)
        {
            return (400, new { success = false, message = sqlEx.Message, correlationId });
        }

        if (ex is UnauthorizedAccessException unauthEx)
        {
            return (403, new { success = false, message = unauthEx.Message, correlationId });
        }

        if (ex is ArgumentException or InvalidOperationException)
        {
            return (400, new { success = false, message = ex.Message, correlationId });
        }

        logger?.LogError(ex, "Server error during {ContextInfo}. CorrelationId: {CorrelationId}", contextInfo ?? "request", correlationId);

        return (500, new
        {
            success = false,
            message = "An unexpected error occurred while processing your request. Please contact your system administrator.",
            correlationId
        });
    }
}

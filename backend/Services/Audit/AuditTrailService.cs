using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using backend.HelperClasses;
using backend.Model;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace backend.Services.Audit;

// Provides the audit trail business operations used by the application.
public class AuditTrailService : IAuditTrailService
{
    private readonly string _connectionString;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<AuditTrailService> _logger;

    public AuditTrailService(
        IConfiguration configuration,
        IHttpContextAccessor httpContextAccessor,
        ILogger<AuditTrailService> logger)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection is missing.");
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    private HttpContext? CurrentContext => _httpContextAccessor.HttpContext;

    /// <summary>
    /// AuditTrail.EventDateTime is persisted via SYSUTCDATETIME(); ensure serialized strings
    /// carry an explicit 'Z' suffix when SQL CONVERT(..., 127) omits it.
    /// </summary>
    private static string NormalizeUtcIsoTimestamp(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        var trimmed = raw.Trim();
        if (trimmed.EndsWith("Z", StringComparison.OrdinalIgnoreCase))
            return trimmed;

        if (trimmed.Length > 10 && (trimmed[10] == 'T' || trimmed[10] == ' '))
        {
            var tail = trimmed[10..];
            if (tail.Contains('+') || tail.LastIndexOf('-') > 0)
                return trimmed;
        }

        return trimmed + "Z";
    }

    private static TimeZoneInfo GetApplicationTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Colombo");
        }
        catch
        {
            return TimeZoneInfo.CreateCustomTimeZone("IST", TimeSpan.FromMinutes(330), "India Standard Time", "IST");
        }
    }

    private static string FormatAuditTimestampIst(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "—";

        var normalized = NormalizeUtcIsoTimestamp(raw);
        if (DateTimeOffset.TryParse(normalized, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto))
        {
            var local = TimeZoneInfo.ConvertTime(dto, GetApplicationTimeZone());
            return $"{local.ToString("d MMM yyyy, h:mm:ss tt", CultureInfo.InvariantCulture)} IST";
        }

        return raw;
    }

    private static string FormatGeneratedTimeIst()
    {
        var local = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, GetApplicationTimeZone());
        return $"{local.ToString("d MMM yyyy, h:mm:ss tt", CultureInfo.InvariantCulture)} IST";
    }

    // Converts data through resolve correlation id into the expected format.
    private string ResolveCorrelationId()
    {
        var context = CurrentContext;
        if (context == null)
            return $"REQ-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";

        if (context.Items.TryGetValue("CorrelationID", out var cVal) && cVal is string s && !string.IsNullOrWhiteSpace(s))
            return s;

        if (!string.IsNullOrWhiteSpace(context.TraceIdentifier))
            return context.TraceIdentifier;

        var generated = $"REQ-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        context.Items["CorrelationID"] = generated;
        return generated;
    }

    // Converts data through resolve acting user into the expected format.
    private string ResolveActingUser()
    {
        var context = CurrentContext;
        if (context == null) return "System";

        if (APIHelper.TryGetAuthenticatedUserId(context, out var userId) && !string.IsNullOrWhiteSpace(userId))
            return userId;

        if (context.User?.Identity?.IsAuthenticated == true && !string.IsNullOrWhiteSpace(context.User.Identity.Name))
            return context.User.Identity.Name;

        return "Anonymous";
    }

    // Converts data through resolve ip address into the expected format.
    private string? ResolveIpAddress()
    {
        return CurrentContext?.Connection.RemoteIpAddress?.ToString();
    }

    // Converts data through resolve user agent into the expected format.
    private string? ResolveUserAgent()
    {
        var ua = CurrentContext?.Request.Headers.UserAgent.ToString();
        if (string.IsNullOrWhiteSpace(ua)) return null;
        return ua.Length > 500 ? ua[..500] : ua;
    }

    // Performs record for this feature.
    public async Task<long> RecordAsync(AuditEntryRequest request)
    {
        try
        {
            var correlationId = !string.IsNullOrWhiteSpace(request.CorrelationId)
                ? request.CorrelationId
                : ResolveCorrelationId();

            var actingUser = !string.IsNullOrWhiteSpace(request.PerformedByLoginID)
                ? request.PerformedByLoginID
                : ResolveActingUser();

            var ipAddress = !string.IsNullOrWhiteSpace(request.IPAddress)
                ? request.IPAddress
                : ResolveIpAddress();

            var userAgent = !string.IsNullOrWhiteSpace(request.UserAgent)
                ? request.UserAgent
                : ResolveUserAgent();

            var method = !string.IsNullOrWhiteSpace(request.HttpMethod)
                ? request.HttpMethod
                : CurrentContext?.Request.Method;

            var path = !string.IsNullOrWhiteSpace(request.RequestPath)
                ? request.RequestPath
                : CurrentContext?.Request.Path.Value;

            // Apply strict credential and bank redaction
            var safeOldValues = AuditRedactor.RedactJson(request.OldValues);
            var safeNewValues = AuditRedactor.RedactJson(request.NewValues);

            using var con = new SqlConnection(_connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("[dbo].[usp_InsertAuditTrail]", con)
            {
                CommandType = CommandType.StoredProcedure
            };

            cmd.Parameters.AddWithValue("@TableName", string.IsNullOrWhiteSpace(request.TableName) ? "General" : request.TableName);
            cmd.Parameters.AddWithValue("@RecordId", string.IsNullOrWhiteSpace(request.RecordId) ? "N/A" : request.RecordId);
            cmd.Parameters.AddWithValue("@ActionType", string.IsNullOrWhiteSpace(request.ActionType) ? "EXECUTE" : request.ActionType);
            cmd.Parameters.AddWithValue("@OldValues", (object?)safeOldValues ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@NewValues", (object?)safeNewValues ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@AffectedColumns", (object?)request.AffectedColumns ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Module", (object?)request.Module ?? "General");
            cmd.Parameters.AddWithValue("@Narration", (object?)request.Narration ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@UserId", actingUser);
            cmd.Parameters.AddWithValue("@IPAddress", (object?)ipAddress ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@UserAgent", (object?)userAgent ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@CorrelationId", correlationId);
            cmd.Parameters.AddWithValue("@EventCategory", (object?)request.EventCategory ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@PerformedByLoginID", actingUser);
            cmd.Parameters.AddWithValue("@PerformedByEmployeeID", (object?)request.PerformedByEmployeeId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@AffectedUserID", (object?)request.AffectedUserId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@HttpMethod", (object?)method ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@RequestPath", (object?)path ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Result", string.IsNullOrWhiteSpace(request.Result) ? "SUCCESS" : request.Result);
            cmd.Parameters.AddWithValue("@FailureReason", (object?)request.FailureReason ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Severity", string.IsNullOrWhiteSpace(request.Severity) ? "INFORMATION" : request.Severity);
            cmd.Parameters.AddWithValue("@Source", string.IsNullOrWhiteSpace(request.Source) ? "WEB_API" : request.Source);

            var auditIdParam = new SqlParameter("@AuditId", SqlDbType.BigInt)
            {
                Direction = ParameterDirection.Output
            };
            cmd.Parameters.Add(auditIdParam);

            await cmd.ExecuteNonQueryAsync();

            return auditIdParam.Value != DBNull.Value ? Convert.ToInt64(auditIdParam.Value) : 0;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to record audit trail entry for table {TableName}", request.TableName);
            return 0;
        }
    }

    // Performs record security event for this feature.
    public async Task<long> RecordSecurityEventAsync(
        string actionType,
        string narration,
        string? recordId = null,
        string? affectedUserId = null,
        string result = "SUCCESS",
        string? failureReason = null,
        string severity = "INFORMATION")
    {
        var req = new AuditEntryRequest
        {
            EventCategory = "SECURITY",
            Module = "Security",
            TableName = "SecurityEvents",
            RecordId = recordId ?? "AUTH",
            ActionType = actionType,
            Narration = narration,
            AffectedUserId = affectedUserId,
            Result = result,
            FailureReason = failureReason,
            Severity = severity,
            Source = "WEB_API"
        };

        return await RecordAsync(req);
    }

    // Performs record business event for this feature.
    public async Task<long> RecordBusinessEventAsync(
        string module,
        string tableName,
        string recordId,
        string actionType,
        string narration,
        object? oldValues = null,
        object? newValues = null,
        string result = "SUCCESS")
    {
        string? oldJson = null;
        if (oldValues != null)
        {
            oldJson = oldValues is string s ? s : JsonSerializer.Serialize(oldValues);
        }

        string? newJson = null;
        if (newValues != null)
        {
            newJson = newValues is string s ? s : JsonSerializer.Serialize(newValues);
        }

        var req = new AuditEntryRequest
        {
            EventCategory = "BUSINESS",
            Module = module,
            TableName = tableName,
            RecordId = recordId,
            ActionType = actionType,
            Narration = narration,
            OldValues = oldJson,
            NewValues = newJson,
            Result = result,
            Severity = "INFORMATION",
            Source = "WEB_API"
        };

        return await RecordAsync(req);
    }

    // Performs record error for this feature.
    public async Task<long> RecordErrorAsync(Exception ex, string? module = null, string? procName = null)
    {
        try
        {
            var correlationId = ResolveCorrelationId();
            var actingUser = ResolveActingUser();
            var ipAddress = ResolveIpAddress();
            var userAgent = ResolveUserAgent();
            var method = CurrentContext?.Request.Method;
            var path = CurrentContext?.Request.Path.Value;

            using var con = new SqlConnection(_connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("[dbo].[Insert_ErrorLog]", con)
            {
                CommandType = CommandType.StoredProcedure
            };

            cmd.Parameters.AddWithValue("@ErrorMessage", ex.Message);
            cmd.Parameters.AddWithValue("@Module", module ?? "General");
            cmd.Parameters.AddWithValue("@ProcName", (object?)procName ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@ErrorProcedure", (object?)ex.TargetSite?.Name ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@StackTrace", (object?)ex.ToString() ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@RequestPath", (object?)path ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@HttpMethod", (object?)method ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@UserID", actingUser);
            cmd.Parameters.AddWithValue("@IPAddress", (object?)ipAddress ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@UserAgent", (object?)userAgent ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@CorrelationId", correlationId);

            if (ex is SqlException sqlEx)
            {
                cmd.Parameters.AddWithValue("@ErrorNumber", sqlEx.Number);
                cmd.Parameters.AddWithValue("@ErrorSeverity", sqlEx.Class);
                cmd.Parameters.AddWithValue("@ErrorState", sqlEx.State);
                cmd.Parameters.AddWithValue("@ErrorLine", sqlEx.LineNumber);
            }

            await cmd.ExecuteNonQueryAsync();
            return 1;
        }
        catch (Exception logEx)
        {
            _logger.LogError(logEx, "Failed to record technical error log");
            return 0;
        }
    }

    // Returns the result produced by get paged audit trail.
    public async Task<AuditTrailPagedResult> GetPagedAuditTrailAsync(AuditTrailQueryParameters query)
    {
        var result = new AuditTrailPagedResult
        {
            PageNumber = query.PageNumber,
            PageSize = query.PageSize
        };

        using var con = new SqlConnection(_connectionString);
        await con.OpenAsync();

        using var cmd = new SqlCommand("[dbo].[usp_GetAuditTrailPaged]", con)
        {
            CommandType = CommandType.StoredProcedure
        };

        cmd.Parameters.AddWithValue("@PageNumber", query.PageNumber);
        cmd.Parameters.AddWithValue("@PageSize", query.PageSize);
        cmd.Parameters.AddWithValue("@EventCategory", (object?)query.Category ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Module", (object?)query.Module ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@ActionType", (object?)query.ActionType ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Result", (object?)query.Result ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Severity", (object?)query.Severity ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@UserId", (object?)query.UserId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@SearchText", (object?)query.SearchText ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@StartDate", (object?)query.StartDate ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@EndDate", (object?)query.EndDate ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@CorrelationId", (object?)query.CorrelationId ?? DBNull.Value);

        using var reader = await cmd.ExecuteReaderAsync();
        var totalCount = 0;

        while (await reader.ReadAsync())
        {
            if (totalCount == 0 && !reader.IsDBNull(reader.GetOrdinal("TotalCount")))
            {
                totalCount = reader.GetInt32(reader.GetOrdinal("TotalCount"));
            }

            var item = new AuditTrailItemDTO
            {
                AuditId = reader.GetInt64(reader.GetOrdinal("AuditId")),
                EventDateTime = NormalizeUtcIsoTimestamp(reader.GetString(reader.GetOrdinal("EventDateTime"))),
                CorrelationId = reader.IsDBNull(reader.GetOrdinal("CorrelationID")) ? null : reader.GetString(reader.GetOrdinal("CorrelationID")),
                Module = reader.IsDBNull(reader.GetOrdinal("Module")) ? null : reader.GetString(reader.GetOrdinal("Module")),
                EventCategory = reader.GetString(reader.GetOrdinal("EventCategory")),
                ActionType = reader.GetString(reader.GetOrdinal("ActionType")),
                TableName = reader.GetString(reader.GetOrdinal("TableName")),
                RecordId = reader.GetString(reader.GetOrdinal("RecordId")),
                PerformedByLoginID = reader.IsDBNull(reader.GetOrdinal("PerformedByLoginID")) ? null : reader.GetString(reader.GetOrdinal("PerformedByLoginID")),
                PerformedByEmployeeID = reader.IsDBNull(reader.GetOrdinal("PerformedByEmployeeID")) ? null : reader.GetInt32(reader.GetOrdinal("PerformedByEmployeeID")),
                AffectedUserID = reader.IsDBNull(reader.GetOrdinal("AffectedUserID")) ? null : reader.GetString(reader.GetOrdinal("AffectedUserID")),
                UserId = reader.IsDBNull(reader.GetOrdinal("UserId")) ? null : reader.GetString(reader.GetOrdinal("UserId")),
                UserRole = reader.IsDBNull(reader.GetOrdinal("UserRole")) ? null : reader.GetString(reader.GetOrdinal("UserRole")),
                IPAddress = reader.IsDBNull(reader.GetOrdinal("IPAddress")) ? null : reader.GetString(reader.GetOrdinal("IPAddress")),
                UserAgent = reader.IsDBNull(reader.GetOrdinal("UserAgent")) ? null : reader.GetString(reader.GetOrdinal("UserAgent")),
                HttpMethod = reader.IsDBNull(reader.GetOrdinal("HttpMethod")) ? null : reader.GetString(reader.GetOrdinal("HttpMethod")),
                RequestPath = reader.IsDBNull(reader.GetOrdinal("RequestPath")) ? null : reader.GetString(reader.GetOrdinal("RequestPath")),
                Result = reader.GetString(reader.GetOrdinal("Result")),
                FailureReason = reader.IsDBNull(reader.GetOrdinal("FailureReason")) ? null : reader.GetString(reader.GetOrdinal("FailureReason")),
                Narration = reader.IsDBNull(reader.GetOrdinal("Narration")) ? null : reader.GetString(reader.GetOrdinal("Narration")),
                Severity = reader.GetString(reader.GetOrdinal("Severity")),
                Source = reader.GetString(reader.GetOrdinal("Source")),
                HasValueDiff = reader.GetInt32(reader.GetOrdinal("HasValueDiff")) == 1
            };

            result.Items.Add(item);
        }

        await reader.CloseAsync();

        if (result.Items.Count > 0)
        {
            var actorMap = APIHelper.ResolveActorDisplayNames(
                result.Items.Select(i => !string.IsNullOrWhiteSpace(i.PerformedByLoginID) ? i.PerformedByLoginID : i.UserId));
            foreach (var item in result.Items)
            {
                var rawActor = !string.IsNullOrWhiteSpace(item.PerformedByLoginID) ? item.PerformedByLoginID : item.UserId;
                item.ActorDisplayName = string.IsNullOrWhiteSpace(rawActor)
                    ? "System"
                    : (APIHelper.ResolveActorDisplayName(rawActor, actorMap) ?? rawActor);
            }
        }

        result.TotalCount = totalCount;
        result.Summary = await ComputeAuditSummaryAsync(con, query);
        return result;
    }

    private static async Task<AuditTrailSummaryDTO> ComputeAuditSummaryAsync(
        SqlConnection con,
        AuditTrailQueryParameters query)
    {
        var searchText = string.IsNullOrWhiteSpace(query.SearchText) ? null : query.SearchText.Trim();
        const string sql = @"
SELECT
    COUNT(*) AS TotalEntries,
    COUNT(DISTINCT NULLIF(LTRIM(RTRIM(COALESCE(a.[PerformedByLoginID], a.[UserId]))), N'')) AS UniqueUsers,
    ISNULL(SUM(CASE WHEN a.[Result] = 'SUCCESS' THEN 1 ELSE 0 END), 0) AS SuccessCount,
    ISNULL(SUM(CASE WHEN a.[Result] IN ('FAILURE', 'DENIED') THEN 1 ELSE 0 END), 0) AS FailedOrDeniedCount,
    ISNULL(SUM(CASE WHEN a.[Severity] IN ('WARNING', 'ERROR', 'CRITICAL') THEN 1 ELSE 0 END), 0) AS WarningOrErrorCount
FROM [dbo].[AuditTrail] a
OUTER APPLY (
    SELECT TOP (1) u.[UserName]
    FROM [dbo].[GP_Users] u
    WHERE u.[LoginID] = COALESCE(a.[PerformedByLoginID], a.[UserId])
       OR u.[UserName] = COALESCE(a.[PerformedByLoginID], a.[UserId])
    ORDER BY CASE WHEN u.[LoginID] = a.[PerformedByLoginID] THEN 0 ELSE 1 END
) actor
WHERE (@EventCategory IS NULL OR a.[EventCategory] = @EventCategory)
  AND (@Module IS NULL OR a.[Module] = @Module)
  AND (@ActionType IS NULL OR a.[ActionType] = @ActionType)
  AND (@Result IS NULL OR a.[Result] = @Result)
  AND (@Severity IS NULL OR a.[Severity] = @Severity)
  AND (@UserId IS NULL OR a.[PerformedByLoginID] = @UserId OR a.[UserId] = @UserId OR a.[AffectedUserID] = @UserId)
  AND (@CorrelationId IS NULL OR a.[CorrelationID] = @CorrelationId)
  AND (@StartDate IS NULL OR a.[EventDateTime] >= @StartDate)
  AND (@EndDate IS NULL OR a.[EventDateTime] <= @EndDate)
  AND (
      @SearchText IS NULL
      OR a.[Narration] LIKE '%' + @SearchText + '%'
      OR a.[RecordId] LIKE '%' + @SearchText + '%'
      OR a.[TableName] LIKE '%' + @SearchText + '%'
      OR a.[CorrelationID] LIKE '%' + @SearchText + '%'
      OR a.[PerformedByLoginID] LIKE '%' + @SearchText + '%'
      OR actor.[UserName] LIKE '%' + @SearchText + '%'
      OR a.[AffectedUserID] LIKE '%' + @SearchText + '%'
  );";

        using var summaryCmd = new SqlCommand(sql, con);
        summaryCmd.Parameters.AddWithValue("@EventCategory", (object?)query.Category ?? DBNull.Value);
        summaryCmd.Parameters.AddWithValue("@Module", (object?)query.Module ?? DBNull.Value);
        summaryCmd.Parameters.AddWithValue("@ActionType", (object?)query.ActionType ?? DBNull.Value);
        summaryCmd.Parameters.AddWithValue("@Result", (object?)query.Result ?? DBNull.Value);
        summaryCmd.Parameters.AddWithValue("@Severity", (object?)query.Severity ?? DBNull.Value);
        summaryCmd.Parameters.AddWithValue("@UserId", (object?)query.UserId ?? DBNull.Value);
        summaryCmd.Parameters.AddWithValue("@SearchText", (object?)searchText ?? DBNull.Value);
        summaryCmd.Parameters.AddWithValue("@StartDate", (object?)query.StartDate ?? DBNull.Value);
        summaryCmd.Parameters.AddWithValue("@EndDate", (object?)query.EndDate ?? DBNull.Value);
        summaryCmd.Parameters.AddWithValue("@CorrelationId", (object?)query.CorrelationId ?? DBNull.Value);

        using var summaryReader = await summaryCmd.ExecuteReaderAsync();
        if (await summaryReader.ReadAsync())
        {
            return new AuditTrailSummaryDTO
            {
                TotalEntries = summaryReader.GetInt32(0),
                UniqueUsers = summaryReader.GetInt32(1),
                SuccessCount = summaryReader.GetInt32(2),
                FailedOrDeniedCount = summaryReader.GetInt32(3),
                WarningOrErrorCount = summaryReader.GetInt32(4),
            };
        }

        return new AuditTrailSummaryDTO();
    }

    // Returns the result produced by get audit detail by id.
    public async Task<AuditDetailDTO?> GetAuditDetailByIdAsync(long auditId, bool canViewSensitive)
    {
        using var con = new SqlConnection(_connectionString);
        await con.OpenAsync();

        using var cmd = new SqlCommand("[dbo].[usp_GetAuditTrailById]", con)
        {
            CommandType = CommandType.StoredProcedure
        };
        cmd.Parameters.AddWithValue("@AuditId", auditId);

        using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
            return null;

        var detail = new AuditDetailDTO
        {
            AuditId = reader.GetInt64(reader.GetOrdinal("AuditId")),
            EventDateTime = NormalizeUtcIsoTimestamp(reader.GetString(reader.GetOrdinal("EventDateTime"))),
            CorrelationId = reader.IsDBNull(reader.GetOrdinal("CorrelationID")) ? null : reader.GetString(reader.GetOrdinal("CorrelationID")),
            Module = reader.IsDBNull(reader.GetOrdinal("Module")) ? null : reader.GetString(reader.GetOrdinal("Module")),
            EventCategory = reader.GetString(reader.GetOrdinal("EventCategory")),
            ActionType = reader.GetString(reader.GetOrdinal("ActionType")),
            TableName = reader.GetString(reader.GetOrdinal("TableName")),
            RecordId = reader.GetString(reader.GetOrdinal("RecordId")),
            PerformedByLoginID = reader.IsDBNull(reader.GetOrdinal("PerformedByLoginID")) ? null : reader.GetString(reader.GetOrdinal("PerformedByLoginID")),
            PerformedByEmployeeID = reader.IsDBNull(reader.GetOrdinal("PerformedByEmployeeID")) ? null : reader.GetInt32(reader.GetOrdinal("PerformedByEmployeeID")),
            AffectedUserID = reader.IsDBNull(reader.GetOrdinal("AffectedUserID")) ? null : reader.GetString(reader.GetOrdinal("AffectedUserID")),
            UserId = reader.IsDBNull(reader.GetOrdinal("UserId")) ? null : reader.GetString(reader.GetOrdinal("UserId")),
            UserRole = reader.IsDBNull(reader.GetOrdinal("UserRole")) ? null : reader.GetString(reader.GetOrdinal("UserRole")),
            IPAddress = reader.IsDBNull(reader.GetOrdinal("IPAddress")) ? null : reader.GetString(reader.GetOrdinal("IPAddress")),
            UserAgent = reader.IsDBNull(reader.GetOrdinal("UserAgent")) ? null : reader.GetString(reader.GetOrdinal("UserAgent")),
            HttpMethod = reader.IsDBNull(reader.GetOrdinal("HttpMethod")) ? null : reader.GetString(reader.GetOrdinal("HttpMethod")),
            RequestPath = reader.IsDBNull(reader.GetOrdinal("RequestPath")) ? null : reader.GetString(reader.GetOrdinal("RequestPath")),
            OldValues = reader.IsDBNull(reader.GetOrdinal("OldValues")) ? null : reader.GetString(reader.GetOrdinal("OldValues")),
            NewValues = reader.IsDBNull(reader.GetOrdinal("NewValues")) ? null : reader.GetString(reader.GetOrdinal("NewValues")),
            AffectedColumns = reader.IsDBNull(reader.GetOrdinal("AffectedColumns")) ? null : reader.GetString(reader.GetOrdinal("AffectedColumns")),
            Result = reader.GetString(reader.GetOrdinal("Result")),
            FailureReason = reader.IsDBNull(reader.GetOrdinal("FailureReason")) ? null : reader.GetString(reader.GetOrdinal("FailureReason")),
            Narration = reader.IsDBNull(reader.GetOrdinal("Narration")) ? null : reader.GetString(reader.GetOrdinal("Narration")),
            Severity = reader.GetString(reader.GetOrdinal("Severity")),
            Source = reader.GetString(reader.GetOrdinal("Source")),
            HasValueDiff = (!reader.IsDBNull(reader.GetOrdinal("OldValues")) && !string.IsNullOrWhiteSpace(reader.GetString(reader.GetOrdinal("OldValues")))) ||
                           (!reader.IsDBNull(reader.GetOrdinal("NewValues")) && !string.IsNullOrWhiteSpace(reader.GetString(reader.GetOrdinal("NewValues"))))
        };

        var rawActor = !string.IsNullOrWhiteSpace(detail.PerformedByLoginID) ? detail.PerformedByLoginID : detail.UserId;
        detail.ActorDisplayName = string.IsNullOrWhiteSpace(rawActor)
            ? "System"
            : (APIHelper.ResolveActorDisplayName(rawActor) ?? rawActor);

        // Enforce sensitive redaction if user lacks AccessID 2007
        if (!canViewSensitive)
        {
            detail.OldValues = AuditRedactor.RedactJson(detail.OldValues);
            detail.NewValues = AuditRedactor.RedactJson(detail.NewValues);
        }

        return detail;
    }

    // Returns the result produced by get lookups.
    public async Task<AuditLookupsDTO> GetLookupsAsync()
    {
        var lookups = new AuditLookupsDTO();

        using var con = new SqlConnection(_connectionString);
        await con.OpenAsync();

        using var cmd = new SqlCommand("[dbo].[usp_GetAuditTrailLookups]", con)
        {
            CommandType = CommandType.StoredProcedure
        };

        using var reader = await cmd.ExecuteReaderAsync();

        // 1. Modules
        while (await reader.ReadAsync())
        {
            lookups.Modules.Add(reader.GetString(0));
        }

        // 2. Categories
        if (await reader.NextResultAsync())
        {
            while (await reader.ReadAsync())
            {
                lookups.Categories.Add(reader.GetString(0));
            }
        }

        // 3. ActionTypes
        if (await reader.NextResultAsync())
        {
            while (await reader.ReadAsync())
            {
                lookups.ActionTypes.Add(reader.GetString(0));
            }
        }

        // 4. Results
        if (await reader.NextResultAsync())
        {
            while (await reader.ReadAsync())
            {
                lookups.Results.Add(reader.GetString(0));
            }
        }

        // 5. Severities
        if (await reader.NextResultAsync())
        {
            while (await reader.ReadAsync())
            {
                lookups.Severities.Add(reader.GetString(0));
            }
        }

        return lookups;
    }

    // Returns the result produced by get paged error logs.
    public async Task<ErrorLogPagedResult> GetPagedErrorLogsAsync(
        int pageNumber,
        int pageSize,
        string? module,
        string? searchText,
        DateTime? startDate,
        DateTime? endDate,
        string? correlationId)
    {
        var result = new ErrorLogPagedResult
        {
            PageNumber = pageNumber,
            PageSize = pageSize
        };

        using var con = new SqlConnection(_connectionString);
        await con.OpenAsync();

        using var cmd = new SqlCommand("[dbo].[usp_GetErrorLogPaged]", con)
        {
            CommandType = CommandType.StoredProcedure
        };

        cmd.Parameters.AddWithValue("@PageNumber", pageNumber);
        cmd.Parameters.AddWithValue("@PageSize", pageSize);
        cmd.Parameters.AddWithValue("@Module", (object?)module ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@SearchText", (object?)searchText ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@StartDate", (object?)startDate ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@EndDate", (object?)endDate ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@CorrelationId", (object?)correlationId ?? DBNull.Value);

        using var reader = await cmd.ExecuteReaderAsync();
        var totalCount = 0;

        while (await reader.ReadAsync())
        {
            if (totalCount == 0 && !reader.IsDBNull(reader.GetOrdinal("TotalCount")))
            {
                totalCount = reader.GetInt32(reader.GetOrdinal("TotalCount"));
            }

            var item = new ErrorLogItemDTO
            {
                ErrorId = reader.GetInt64(reader.GetOrdinal("ErrorID")),
                CorrelationId = reader.IsDBNull(reader.GetOrdinal("CorrelationId")) ? null : reader.GetString(reader.GetOrdinal("CorrelationId")),
                Module = reader.IsDBNull(reader.GetOrdinal("Module")) ? null : reader.GetString(reader.GetOrdinal("Module")),
                ProcName = reader.IsDBNull(reader.GetOrdinal("ProcName")) ? null : reader.GetString(reader.GetOrdinal("ProcName")),
                ErrorNumber = reader.IsDBNull(reader.GetOrdinal("ErrorNumber")) ? null : reader.GetInt32(reader.GetOrdinal("ErrorNumber")),
                ErrorSeverity = reader.IsDBNull(reader.GetOrdinal("ErrorSeverity")) ? null : reader.GetInt32(reader.GetOrdinal("ErrorSeverity")),
                ErrorState = reader.IsDBNull(reader.GetOrdinal("ErrorState")) ? null : reader.GetInt32(reader.GetOrdinal("ErrorState")),
                ErrorProcedure = reader.IsDBNull(reader.GetOrdinal("ErrorProcedure")) ? null : reader.GetString(reader.GetOrdinal("ErrorProcedure")),
                ErrorLine = reader.IsDBNull(reader.GetOrdinal("ErrorLine")) ? null : reader.GetInt32(reader.GetOrdinal("ErrorLine")),
                ErrorMessage = reader.GetString(reader.GetOrdinal("ErrorMessage")),
                StackTrace = reader.IsDBNull(reader.GetOrdinal("StackTrace")) ? null : reader.GetString(reader.GetOrdinal("StackTrace")),
                RequestPath = reader.IsDBNull(reader.GetOrdinal("RequestPath")) ? null : reader.GetString(reader.GetOrdinal("RequestPath")),
                HttpMethod = reader.IsDBNull(reader.GetOrdinal("HttpMethod")) ? null : reader.GetString(reader.GetOrdinal("HttpMethod")),
                ErrorDate = reader.GetString(reader.GetOrdinal("ErrorDate")),
                UserId = reader.IsDBNull(reader.GetOrdinal("UserID")) ? null : reader.GetString(reader.GetOrdinal("UserID")),
                IPAddress = reader.IsDBNull(reader.GetOrdinal("IPAddress")) ? null : reader.GetString(reader.GetOrdinal("IPAddress")),
                UserAgent = reader.IsDBNull(reader.GetOrdinal("UserAgent")) ? null : reader.GetString(reader.GetOrdinal("UserAgent"))
            };

            result.Items.Add(item);
        }

        await reader.CloseAsync();

        if (result.Items.Count > 0)
        {
            var actorMap = APIHelper.ResolveActorDisplayNames(result.Items.Select(i => i.UserId));
            foreach (var item in result.Items)
            {
                item.ActorDisplayName = string.IsNullOrWhiteSpace(item.UserId)
                    ? "System"
                    : (APIHelper.ResolveActorDisplayName(item.UserId, actorMap) ?? item.UserId);
            }
        }

        result.TotalCount = totalCount;
        return result;
    }

    // Exports the audit trail in the selected file format.
    public async Task<byte[]> ExportAuditTrailAsync(
        AuditTrailQueryParameters query,
        string format,
        bool canViewSensitive,
        string actingUserId)
    {
        // For export, fetch up to 5000 matching rows
        var exportQuery = new AuditTrailQueryParameters
        {
            PageNumber = 1,
            PageSize = 5000,
            Category = query.Category,
            Module = query.Module,
            ActionType = query.ActionType,
            Result = query.Result,
            Severity = query.Severity,
            UserId = query.UserId,
            SearchText = query.SearchText,
            StartDate = query.StartDate,
            EndDate = query.EndDate,
            CorrelationId = query.CorrelationId
        };

        var paged = await GetPagedAuditTrailAsync(exportQuery);
        var rows = paged.Items;

        byte[] exportBytes;
        var isPdf = string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase);
        var isExcel = string.Equals(format, "excel", StringComparison.OrdinalIgnoreCase) || string.Equals(format, "xlsx", StringComparison.OrdinalIgnoreCase);

        if (isPdf)
        {
            exportBytes = GenerateAuditPdf(rows, exportQuery, actingUserId);
        }
        else if (isExcel)
        {
            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("Audit Trail");

            // Headers
            string[] headers =
            {
                "Audit ID", "Date / Time (IST)", "Category", "Module", "Action",
                "Table Name", "Record ID", "Performed By", "Affected User",
                "Result", "Severity", "Description", "Correlation ID", "IP Address"
            };

            for (int col = 0; col < headers.Length; col++)
            {
                var cell = ws.Cell(1, col + 1);
                cell.Value = headers[col];
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1E293B");
                cell.Style.Font.FontColor = XLColor.White;
            }

            int r = 2;
            foreach (var item in rows)
            {
                ws.Cell(r, 1).Value = item.AuditId;
                ws.Cell(r, 2).Value = FormatAuditTimestampIst(item.EventDateTime);
                ws.Cell(r, 3).Value = EscapeFormula(item.EventCategory);
                ws.Cell(r, 4).Value = EscapeFormula(item.Module ?? string.Empty);
                ws.Cell(r, 5).Value = EscapeFormula(item.ActionType);
                ws.Cell(r, 6).Value = EscapeFormula(item.TableName);
                ws.Cell(r, 7).Value = EscapeFormula(item.RecordId);
                ws.Cell(r, 8).Value = EscapeFormula(item.ActorDisplayName ?? item.PerformedByLoginID ?? "System");
                ws.Cell(r, 9).Value = EscapeFormula(item.AffectedUserID ?? string.Empty);
                ws.Cell(r, 10).Value = EscapeFormula(item.Result);
                ws.Cell(r, 11).Value = EscapeFormula(item.Severity);
                ws.Cell(r, 12).Value = EscapeFormula(item.Narration ?? string.Empty);
                ws.Cell(r, 13).Value = EscapeFormula(item.CorrelationId ?? string.Empty);
                ws.Cell(r, 14).Value = EscapeFormula(item.IPAddress ?? string.Empty);
                r++;
            }

            ws.Columns().AdjustToContents();

            using var ms = new MemoryStream();
            workbook.SaveAs(ms);
            exportBytes = ms.ToArray();
        }
        else
        {
            // CSV Export
            var sb = new StringBuilder();
            sb.AppendLine("AuditID,\"Date / Time (IST)\",Category,Module,ActionType,TableName,RecordID,PerformedBy,AffectedUser,Result,Severity,Description,CorrelationID,IPAddress");

            foreach (var item in rows)
            {
                sb.AppendLine(string.Join(",",
                    item.AuditId,
                    EscapeCsv(FormatAuditTimestampIst(item.EventDateTime)),
                    EscapeCsv(item.EventCategory),
                    EscapeCsv(item.Module ?? string.Empty),
                    EscapeCsv(item.ActionType),
                    EscapeCsv(item.TableName),
                    EscapeCsv(item.RecordId),
                    EscapeCsv(item.ActorDisplayName ?? item.PerformedByLoginID ?? "System"),
                    EscapeCsv(item.AffectedUserID ?? string.Empty),
                    EscapeCsv(item.Result),
                    EscapeCsv(item.Severity),
                    EscapeCsv(item.Narration ?? string.Empty),
                    EscapeCsv(item.CorrelationId ?? string.Empty),
                    EscapeCsv(item.IPAddress ?? string.Empty)
                ));
            }

            exportBytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        }

        // Audit the export action itself (FINNECT Security Rule: Audit the auditor)
        var formatLabel = isPdf ? "PDF" : (isExcel ? "EXCEL" : "CSV");
        await RecordSecurityEventAsync(
            actionType: "AUDIT_EXPORT",
            narration: $"Exported {rows.Count} audit records in {formatLabel} format.",
            recordId: $"EXPORT-{DateTime.UtcNow:yyyyMMddHHmmss}",
            affectedUserId: null,
            result: "SUCCESS",
            failureReason: null,
            severity: "INFORMATION");

        return exportBytes;
    }

    private static byte[] GenerateAuditPdf(
        List<AuditTrailItemDTO> rows,
        AuditTrailQueryParameters query,
        string actingUserId)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.ThrowOnMissingFontFamilies = false;

        var categoryTitle = string.Equals(query.Category, "SECURITY", StringComparison.OrdinalIgnoreCase)
            ? "Security Events"
            : string.Equals(query.Category, "BUSINESS", StringComparison.OrdinalIgnoreCase)
                ? "Business Changes"
                : "All Audit Events";

        var appliedFilters = new List<string>();
        if (!string.IsNullOrWhiteSpace(query.Category)) appliedFilters.Add($"Category: {query.Category}");
        if (query.StartDate.HasValue) appliedFilters.Add($"From: {query.StartDate.Value:d MMM yyyy}");
        if (query.EndDate.HasValue) appliedFilters.Add($"To: {query.EndDate.Value:d MMM yyyy}");
        if (!string.IsNullOrWhiteSpace(query.Module)) appliedFilters.Add($"Module: {query.Module}");
        if (!string.IsNullOrWhiteSpace(query.ActionType)) appliedFilters.Add($"Action: {query.ActionType}");
        if (!string.IsNullOrWhiteSpace(query.Result)) appliedFilters.Add($"Result: {query.Result}");
        if (!string.IsNullOrWhiteSpace(query.Severity)) appliedFilters.Add($"Severity: {query.Severity}");
        if (!string.IsNullOrWhiteSpace(query.SearchText)) appliedFilters.Add($"Search: \"{query.SearchText}\"");
        var filterSummary = appliedFilters.Count > 0 ? string.Join("  |  ", appliedFilters) : "None (All matching records)";

        var generatedAt = FormatGeneratedTimeIst();
        var requestedBy = string.IsNullOrWhiteSpace(actingUserId)
            ? "System"
            : (APIHelper.ResolveActorDisplayName(actingUserId) ?? actingUserId);

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(1, Unit.Centimetre);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(7.5f).FontColor(Colors.Grey.Darken4));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem(7).Column(c =>
                        {
                            c.Item().Text("AUDIT TRAIL REPORT").FontSize(13).Bold().FontColor(Colors.Blue.Darken4);
                            c.Item().Text($"Category: {categoryTitle}").FontSize(8.5f).SemiBold().FontColor(Colors.Grey.Darken2);
                        });
                        row.RelativeItem(5).AlignRight().Column(c =>
                        {
                            c.Item().Text($"Generated: {generatedAt}").FontSize(7.5f).FontColor(Colors.Grey.Darken2);
                            c.Item().Text($"Requested by: {requestedBy}  |  Records: {rows.Count}").FontSize(7.5f).FontColor(Colors.Grey.Darken2);
                        });
                    });

                    col.Item().PaddingTop(4).Background(Colors.Grey.Lighten4).Padding(4)
                        .Text($"Applied Filters: {filterSummary}").FontSize(7f).FontColor(Colors.Grey.Darken3);

                    col.Item().PaddingTop(4).LineHorizontal(1).LineColor(Colors.Blue.Darken3);
                });

                page.Content().PaddingTop(6).Table(table =>
                {
                    table.ColumnsDefinition(cols =>
                    {
                        cols.RelativeColumn(1.6f); // Date / Time (IST)
                        cols.RelativeColumn(1.2f); // User
                        cols.RelativeColumn(1.3f); // Activity
                        cols.RelativeColumn(1.2f); // Record
                        cols.RelativeColumn(3.3f); // Description (wraps cleanly)
                        cols.RelativeColumn(0.8f); // Result
                        cols.RelativeColumn(1.0f); // IP Address
                    });

                    table.Header(header =>
                    {
                        string[] colHeaders = { "Date / Time (IST)", "User", "Activity", "Record", "Description", "Result", "IP Address" };
                        foreach (var h in colHeaders)
                        {
                            header.Cell().Background("#1E293B").PaddingVertical(4).PaddingHorizontal(4)
                                .Text(h).FontSize(7f).Bold().FontColor(Colors.White);
                        }
                    });

                    if (rows.Count == 0)
                    {
                        table.Cell().ColumnSpan(7).Padding(12).AlignCenter()
                            .Text("No audit trail records matched the applied filters.").FontSize(8f).Italic().FontColor(Colors.Grey.Darken1);
                    }
                    else
                    {
                        for (int idx = 0; idx < rows.Count; idx++)
                        {
                            var item = rows[idx];
                            var bg = idx % 2 == 0 ? Colors.White : Colors.Grey.Lighten5;
                            var actor = item.ActorDisplayName ?? item.PerformedByLoginID ?? "System";
                            var activity = string.IsNullOrWhiteSpace(item.Module) ? item.ActionType : $"{item.ActionType}\n({item.Module})";
                            var record = string.IsNullOrWhiteSpace(item.RecordId) ? item.TableName : $"{item.TableName}\n{item.RecordId}";

                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).Padding(3.5f)
                                .Text(FormatAuditTimestampIst(item.EventDateTime)).FontSize(6.8f);
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).Padding(3.5f)
                                .Text(actor).FontSize(7f).SemiBold();
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).Padding(3.5f)
                                .Text(activity).FontSize(6.8f);
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).Padding(3.5f)
                                .Text(record).FontSize(6.8f);
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).Padding(3.5f)
                                .Text(string.IsNullOrWhiteSpace(item.Narration) ? "—" : item.Narration).FontSize(7f);
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).Padding(3.5f)
                                .Text(item.Result).FontSize(6.8f).SemiBold();
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten3).Padding(3.5f)
                                .Text(string.IsNullOrWhiteSpace(item.IPAddress) ? "—" : item.IPAddress).FontSize(6.8f);
                        }
                    }
                });

                page.Footer().Row(row =>
                {
                    row.RelativeItem().Text("HR & Payroll System — Audit Trail Export").FontSize(7f).FontColor(Colors.Grey.Darken1);
                    row.RelativeItem().AlignRight().Text(text =>
                    {
                        text.Span("Page ").FontSize(7f).FontColor(Colors.Grey.Darken1);
                        text.CurrentPageNumber().FontSize(7f).Bold().FontColor(Colors.Grey.Darken2);
                        text.Span(" of ").FontSize(7f).FontColor(Colors.Grey.Darken1);
                        text.TotalPages().FontSize(7f).Bold().FontColor(Colors.Grey.Darken2);
                    });
                });
            });
        });

        return document.GeneratePdf();
    }

    // Performs escape formula for this feature.
    private static string EscapeFormula(string? val)
    {
        if (string.IsNullOrEmpty(val)) return string.Empty;
        if (val.StartsWith('=') || val.StartsWith('+') || val.StartsWith('-') || val.StartsWith('@'))
            return "'" + val;
        return val;
    }

    // Performs escape csv for this feature.
    private static string EscapeCsv(string val)
    {
        if (string.IsNullOrEmpty(val)) return "\"\"";
        var escaped = EscapeFormula(val).Replace("\"", "\"\"");
        return $"\"{escaped}\"";
    }
}

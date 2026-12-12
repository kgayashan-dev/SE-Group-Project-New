namespace backend.Model;

// Carries audit entry request data between application layers.
public class AuditEntryRequest
{
    public string TableName { get; set; } = "General";
    public string RecordId { get; set; } = "N/A";
    public string ActionType { get; set; } = "EXECUTE";
    public string? Module { get; set; } = "General";
    public string? EventCategory { get; set; }
    public string? Narration { get; set; }
    public string? OldValues { get; set; }
    public string? NewValues { get; set; }
    public string? AffectedColumns { get; set; }
    public string Result { get; set; } = "SUCCESS";
    public string? FailureReason { get; set; }
    public string Severity { get; set; } = "INFORMATION";
    public string Source { get; set; } = "WEB_API";
    public string? PerformedByLoginID { get; set; }
    public int? PerformedByEmployeeId { get; set; }
    public string? AffectedUserId { get; set; }
    public string? HttpMethod { get; set; }
    public string? RequestPath { get; set; }
    public string? IPAddress { get; set; }
    public string? UserAgent { get; set; }
    public string? CorrelationId { get; set; }
}

// Defines the audit trail query parameters behavior and data used by this feature.
public class AuditTrailQueryParameters
{
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public string? Category { get; set; }
    public string? Module { get; set; }
    public string? ActionType { get; set; }
    public string? Result { get; set; }
    public string? Severity { get; set; }
    public string? UserId { get; set; }
    public string? SearchText { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public string? CorrelationId { get; set; }
}

// Carries audit trail item data between application layers.
public class AuditTrailItemDTO
{
    public long AuditId { get; set; }
    public string EventDateTime { get; set; } = string.Empty;
    public string? CorrelationId { get; set; }
    public string? Module { get; set; }
    public string EventCategory { get; set; } = string.Empty;
    public string ActionType { get; set; } = string.Empty;
    public string TableName { get; set; } = string.Empty;
    public string RecordId { get; set; } = string.Empty;
    public string? PerformedByLoginID { get; set; }
    public string? ActorDisplayName { get; set; }
    public int? PerformedByEmployeeID { get; set; }
    public string? AffectedUserID { get; set; }
    public string? UserId { get; set; }
    public string? UserRole { get; set; }
    public string? IPAddress { get; set; }
    public string? UserAgent { get; set; }
    public string? HttpMethod { get; set; }
    public string? RequestPath { get; set; }
    public string Result { get; set; } = "SUCCESS";
    public string? FailureReason { get; set; }
    public string? Narration { get; set; }
    public string Severity { get; set; } = "INFORMATION";
    public string Source { get; set; } = "WEB_API";
    public bool HasValueDiff { get; set; }
}

// Carries audit detail data between application layers.
public class AuditDetailDTO : AuditTrailItemDTO
{
    public string? OldValues { get; set; }
    public string? NewValues { get; set; }
    public string? AffectedColumns { get; set; }
}

// Summary counts for the filtered audit trail result set.
public class AuditTrailSummaryDTO
{
    public int TotalEntries { get; set; }
    public int UniqueUsers { get; set; }
    public int SuccessCount { get; set; }
    public int FailedOrDeniedCount { get; set; }
    public int WarningOrErrorCount { get; set; }
}

// Defines the audit trail paged result behavior and data used by this feature.
public class AuditTrailPagedResult
{
    public List<AuditTrailItemDTO> Items { get; set; } = new();
    public int TotalCount { get; set; }
    public int PageNumber { get; set; }
    public int PageSize { get; set; }
    public int TotalPages => PageSize > 0 ? (int)Math.Ceiling((double)TotalCount / PageSize) : 0;
    public AuditTrailSummaryDTO? Summary { get; set; }
}

// Carries audit lookups data between application layers.
public class AuditLookupsDTO
{
    public List<string> Modules { get; set; } = new();
    public List<string> Categories { get; set; } = new();
    public List<string> ActionTypes { get; set; } = new();
    public List<string> Results { get; set; } = new();
    public List<string> Severities { get; set; } = new();
}

// Carries error log item data between application layers.
public class ErrorLogItemDTO
{
    public long ErrorId { get; set; }
    public string? CorrelationId { get; set; }
    public string? Module { get; set; }
    public string? ProcName { get; set; }
    public int? ErrorNumber { get; set; }
    public int? ErrorSeverity { get; set; }
    public int? ErrorState { get; set; }
    public string? ErrorProcedure { get; set; }
    public int? ErrorLine { get; set; }
    public string ErrorMessage { get; set; } = string.Empty;
    public string? StackTrace { get; set; }
    public string? RequestPath { get; set; }
    public string? HttpMethod { get; set; }
    public string ErrorDate { get; set; } = string.Empty;
    public string? UserId { get; set; }
    public string? ActorDisplayName { get; set; }
    public string? IPAddress { get; set; }
    public string? UserAgent { get; set; }
}

// Defines the error log paged result behavior and data used by this feature.
public class ErrorLogPagedResult
{
    public List<ErrorLogItemDTO> Items { get; set; } = new();
    public int TotalCount { get; set; }
    public int PageNumber { get; set; }
    public int PageSize { get; set; }
    public int TotalPages => PageSize > 0 ? (int)Math.Ceiling((double)TotalCount / PageSize) : 0;
}

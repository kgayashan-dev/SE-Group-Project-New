using backend.Model;

namespace backend.Services.Audit;

// Provides the audit trail business operations used by the application.
public interface IAuditTrailService
{
    /// <summary>
    /// Records a structured audit entry into dbo.AuditTrail.
    /// Never throws an exception back to the caller; failures are safely suppressed.
    /// </summary>
    Task<long> RecordAsync(AuditEntryRequest request);

    /// <summary>
    /// Records a Security event (logins, lockouts, password resets, authorization failures, permission modifications).
    /// </summary>
    Task<long> RecordSecurityEventAsync(
        string actionType,
        string narration,
        string? recordId = null,
        string? affectedUserId = null,
        string result = "SUCCESS",
        string? failureReason = null,
        string severity = "INFORMATION");

    /// <summary>
    /// Records a Business event (CRUD, approvals, status transitions, payroll calculations/approvals, settings).
    /// Automatically applies AuditRedactor to OldValues and NewValues.
    /// </summary>
    Task<long> RecordBusinessEventAsync(
        string module,
        string tableName,
        string recordId,
        string actionType,
        string narration,
        object? oldValues = null,
        object? newValues = null,
        string result = "SUCCESS");

    /// <summary>
    /// Records a technical error or unhandled exception into dbo.ErrorLog with correlation context.
    /// </summary>
    Task<long> RecordErrorAsync(Exception ex, string? module = null, string? procName = null);

    /// <summary>
    /// Queries paged audit trail records with multi-criteria filters.
    /// </summary>
    Task<AuditTrailPagedResult> GetPagedAuditTrailAsync(AuditTrailQueryParameters query);

    /// <summary>
    /// Retrieves a single audit event by ID with full OldValues/NewValues.
    /// If canViewSensitive is false, sensitive fields are redacted.
    /// </summary>
    Task<AuditDetailDTO?> GetAuditDetailByIdAsync(long auditId, bool canViewSensitive);

    /// <summary>
    /// Retrieves distinct lookup filter options (modules, categories, actions, results, severities).
    /// </summary>
    Task<AuditLookupsDTO> GetLookupsAsync();

    /// <summary>
    /// Queries paged technical error logs.
    /// </summary>
    Task<ErrorLogPagedResult> GetPagedErrorLogsAsync(
        int pageNumber,
        int pageSize,
        string? module,
        string? searchText,
        DateTime? startDate,
        DateTime? endDate,
        string? correlationId);

    /// <summary>
    /// Generates CSV or Excel export bytes for audit trail and logs the export event.
    /// </summary>
    Task<byte[]> ExportAuditTrailAsync(
        AuditTrailQueryParameters query,
        string format,
        bool canViewSensitive,
        string actingUserId);
}

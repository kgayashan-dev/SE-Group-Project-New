using System.Data;
using System.Data.SqlClient;
using backend.HelperClasses;
using backend.Model;
using backend.Services.Audit;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles audit API requests, validation, and responses.
public class AuditController : ControllerBase
{
    private readonly DBAccess _dba;
    private readonly APIHelper _apiHelper;
    private readonly IAuditTrailService _auditService;

    public AuditController(DBAccess dba, APIHelper apiHelper, IAuditTrailService auditService)
    {
        _dba = dba;
        _apiHelper = apiHelper;
        _auditService = auditService;
    }

    /// <summary>
    /// GET api/Audit/security
    /// Queries Security Audit Trail events (logins, lockouts, password resets, authorization failures, permission modifications).
    /// Requires AccessID 2001 (View Security Audit Trail).
    /// </summary>
    [HttpGet("security")]
    public async Task<IActionResult> GetSecurityAuditTrail([FromQuery] AuditTrailQueryParameters query)
    {
        if (!_apiHelper.AccessValidate(2001, HttpContext))
        {
            await _auditService.RecordSecurityEventAsync(
                actionType: "UNAUTHORIZED_ACCESS",
                narration: "Unauthorized attempt to view Security Audit Trail.",
                result: "DENIED",
                failureReason: "Missing AccessID 2001",
                severity: "WARNING");

            return StatusCode(403, new { message = "Access denied. Requires permission 2001 (View Security Audit Trail)." });
        }

        query.Category = "SECURITY";
        var result = await _auditService.GetPagedAuditTrailAsync(query);
        return Ok(result);
    }

    /// <summary>
    /// GET api/Audit/business
    /// Queries Business Audit Trail events (CRUD, status transitions, leave/attendance/payroll/settings).
    /// Requires AccessID 2004 (View Business Audit Trail).
    /// </summary>
    [HttpGet("business")]
    public async Task<IActionResult> GetBusinessAuditTrail([FromQuery] AuditTrailQueryParameters query)
    {
        if (!_apiHelper.AccessValidate(2004, HttpContext))
        {
            await _auditService.RecordSecurityEventAsync(
                actionType: "UNAUTHORIZED_ACCESS",
                narration: "Unauthorized attempt to view Business Audit Trail.",
                result: "DENIED",
                failureReason: "Missing AccessID 2004",
                severity: "WARNING");

            return StatusCode(403, new { message = "Access denied. Requires permission 2004 (View Business Audit Trail)." });
        }

        query.Category = "BUSINESS";
        var result = await _auditService.GetPagedAuditTrailAsync(query);
        return Ok(result);
    }

    /// <summary>
    /// GET api/Audit/all
    /// Queries all audit trail events across categories.
    /// Requires AccessID 2001 or 2004.
    /// </summary>
    [HttpGet("all")]
    public async Task<IActionResult> GetAllAuditTrail([FromQuery] AuditTrailQueryParameters query)
    {
        if (!_apiHelper.AccessValidate(new[] { 2001, 2004 }, HttpContext))
        {
            await _auditService.RecordSecurityEventAsync(
                actionType: "UNAUTHORIZED_ACCESS",
                narration: "Unauthorized attempt to view Audit Trail.",
                result: "DENIED",
                failureReason: "Missing AccessID 2001 or 2004",
                severity: "WARNING");

            return StatusCode(403, new { message = "Access denied. Insufficient permissions to view audit trail." });
        }

        var result = await _auditService.GetPagedAuditTrailAsync(query);
        return Ok(result);
    }

    /// <summary>
    /// GET api/Audit/{id}
    /// Retrieves a single audit trail event with OldValues and NewValues.
    /// AccessID 2007 (View Sensitive Audit Details) determines whether sensitive properties are masked.
    /// </summary>
    [HttpGet("{id:long}")]
    public async Task<IActionResult> GetAuditDetail(long id)
    {
        if (!_apiHelper.AccessValidate(new[] { 2001, 2004 }, HttpContext))
        {
            await _auditService.RecordSecurityEventAsync(
                actionType: "UNAUTHORIZED_ACCESS",
                narration: $"Unauthorized attempt to view Audit Record {id}.",
                recordId: id.ToString(),
                result: "DENIED",
                failureReason: "Missing AccessID 2001 or 2004",
                severity: "WARNING");

            return StatusCode(403, new { message = "Access denied. Insufficient permissions to view audit details." });
        }

        var canViewSensitive = _apiHelper.AccessValidate(2007, HttpContext);
        var detail = await _auditService.GetAuditDetailByIdAsync(id, canViewSensitive);

        if (detail == null)
            return NotFound(new { message = $"Audit record {id} not found." });

        if (canViewSensitive && detail.EventCategory == "SECURITY")
        {
            await _auditService.RecordSecurityEventAsync(
                actionType: "VIEW_SENSITIVE",
                narration: $"User viewed sensitive security audit details for record {id}.",
                recordId: id.ToString(),
                result: "SUCCESS",
                severity: "INFORMATION");
        }

        return Ok(detail);
    }

    /// <summary>
    /// GET api/Audit/errors
    /// Queries technical error logs from dbo.ErrorLog.
    /// Requires AccessID 2005 (View Technical Error Log).
    /// </summary>
    [HttpGet("errors")]
    public async Task<IActionResult> GetErrorLogs(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 25,
        [FromQuery] string? module = null,
        [FromQuery] string? searchText = null,
        [FromQuery] DateTime? startDate = null,
        [FromQuery] DateTime? endDate = null,
        [FromQuery] string? correlationId = null)
    {
        if (!_apiHelper.AccessValidate(2005, HttpContext))
        {
            await _auditService.RecordSecurityEventAsync(
                actionType: "UNAUTHORIZED_ACCESS",
                narration: "Unauthorized attempt to view Technical Error Log.",
                result: "DENIED",
                failureReason: "Missing AccessID 2005",
                severity: "WARNING");

            return StatusCode(403, new { message = "Access denied. Requires permission 2005 (View Technical Error Log)." });
        }

        var result = await _auditService.GetPagedErrorLogsAsync(pageNumber, pageSize, module, searchText, startDate, endDate, correlationId);
        return Ok(result);
    }

    /// <summary>
    /// GET api/Audit/lookups
    /// Returns distinct filter options for modules, categories, action types, results, and severities.
    /// </summary>
    [HttpGet("lookups")]
    public async Task<IActionResult> GetLookups()
    {
        if (!_apiHelper.AccessValidate(new[] { 2001, 2004 }, HttpContext))
        {
            return StatusCode(403, new { message = "Access denied. Insufficient permissions to view audit lookups." });
        }

        var lookups = await _auditService.GetLookupsAsync();
        return Ok(lookups);
    }

    /// <summary>
    /// GET api/Audit/export
    /// Exports audit trail records to CSV, Excel (.xlsx), or PDF.
    /// Requires AccessID 2006 (Export Audit Trail) plus category view permission (2001/2004).
    /// Automatically records an audit trail event for the export.
    /// </summary>
    [HttpGet("export")]
    public async Task<IActionResult> ExportAuditTrail(
        [FromQuery] AuditTrailQueryParameters query,
        [FromQuery] string format = "csv")
    {
        if (!_apiHelper.AccessValidate(2006, HttpContext))
        {
            await _auditService.RecordSecurityEventAsync(
                actionType: "UNAUTHORIZED_ACCESS",
                narration: "Unauthorized attempt to export Audit Trail.",
                result: "DENIED",
                failureReason: "Missing AccessID 2006",
                severity: "WARNING");

            return StatusCode(403, new { message = "Access denied. Requires permission 2006 (Export Audit Trail)." });
        }

        var canViewSecurity = _apiHelper.AccessValidate(2001, HttpContext);
        var canViewBusiness = _apiHelper.AccessValidate(2004, HttpContext);

        if (string.Equals(query.Category, "SECURITY", StringComparison.OrdinalIgnoreCase))
        {
            if (!canViewSecurity)
            {
                await _auditService.RecordSecurityEventAsync(
                    actionType: "UNAUTHORIZED_ACCESS",
                    narration: "Unauthorized attempt to export Security Audit Trail.",
                    result: "DENIED",
                    failureReason: "Missing AccessID 2001",
                    severity: "WARNING");
                return StatusCode(403, new { message = "Access denied. Requires permission 2001 (View Security Audit Trail)." });
            }
        }
        else if (string.Equals(query.Category, "BUSINESS", StringComparison.OrdinalIgnoreCase))
        {
            if (!canViewBusiness)
            {
                await _auditService.RecordSecurityEventAsync(
                    actionType: "UNAUTHORIZED_ACCESS",
                    narration: "Unauthorized attempt to export Business Audit Trail.",
                    result: "DENIED",
                    failureReason: "Missing AccessID 2004",
                    severity: "WARNING");
                return StatusCode(403, new { message = "Access denied. Requires permission 2004 (View Business Audit Trail)." });
            }
        }
        else
        {
            if (!canViewSecurity && !canViewBusiness)
            {
                await _auditService.RecordSecurityEventAsync(
                    actionType: "UNAUTHORIZED_ACCESS",
                    narration: "Unauthorized attempt to export Audit Trail.",
                    result: "DENIED",
                    failureReason: "Missing AccessID 2001 or 2004",
                    severity: "WARNING");
                return StatusCode(403, new { message = "Access denied. Requires permission 2001 or 2004 to export audit records." });
            }

            // Scope uncategorized export to the only category the user is permitted to view
            if (canViewSecurity && !canViewBusiness)
                query.Category = "SECURITY";
            else if (canViewBusiness && !canViewSecurity)
                query.Category = "BUSINESS";
        }

        var canViewSensitive = _apiHelper.AccessValidate(2007, HttpContext);
        var actingUser = APIHelper.GetActingUserId(HttpContext);

        var isPdf = string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase);
        var isExcel = string.Equals(format, "excel", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(format, "xlsx", StringComparison.OrdinalIgnoreCase);

        var bytes = await _auditService.ExportAuditTrailAsync(query, format, canViewSensitive, actingUser);

        var timestamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
        if (isPdf)
        {
            var fileName = $"AuditTrail_{timestamp}.pdf";
            return File(bytes, "application/pdf", fileName);
        }
        else if (isExcel)
        {
            var fileName = $"AuditTrail_{timestamp}.xlsx";
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        }
        else
        {
            var fileName = $"AuditTrail_{timestamp}.csv";
            return File(bytes, "text/csv; charset=utf-8", fileName);
        }
    }

    /// <summary>
    /// GET api/audit
    /// Legacy query for recent audit trail records with top count.
    /// Preserved for backward compatibility.
    /// </summary>
    [HttpGet]
    public IActionResult GetAuditTrail(
        [FromQuery] int topCount = 50,
        [FromQuery] string? module = null,
        [FromQuery] string? actionType = null,
        [FromQuery] string? userId = null)
    {
        var accessList = new[] { 2001, 2004, 3109 };
        if (!_apiHelper.AccessValidate(accessList, HttpContext))
            return StatusCode(403, new { message = "Access denied. Insufficient permissions to view audit trail." });

        try
        {
            var sp = "[dbo].[usp_GetAuditTrail]";
            var parameters = new List<SqlParameter>
            {
                new("@TopCount", SqlDbType.Int) { Value = topCount },
                new("@Module", SqlDbType.NVarChar) { Value = (object?)module ?? DBNull.Value },
                new("@ActionType", SqlDbType.VarChar) { Value = (object?)actionType ?? DBNull.Value },
                new("@UserId", SqlDbType.NVarChar) { Value = (object?)userId ?? DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters.ToArray());
            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "GetAuditTrail");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// Strict Immutability Protection: Audit records cannot be created directly via API.
    /// </summary>
    [HttpPost]
    [HttpPost("{id}")]
    public IActionResult PreventPost()
    {
        return StatusCode(405, new { message = "Audit records are immutable and append-only. Direct creation via API is prohibited." });
    }

    /// <summary>
    /// Strict Immutability Protection: Audit records cannot be modified.
    /// </summary>
    [HttpPut]
    [HttpPut("{id}")]
    [HttpPatch]
    [HttpPatch("{id}")]
    // Performs prevent modification for this feature.
    public IActionResult PreventModification()
    {
        return StatusCode(405, new { message = "Audit records are immutable. Update operations are strictly prohibited." });
    }

    /// <summary>
    /// Strict Immutability Protection: Audit records cannot be deleted.
    /// </summary>
    [HttpDelete]
    [HttpDelete("{id}")]
    public IActionResult PreventDeletion()
    {
        return StatusCode(405, new { message = "Audit records are immutable. Deletion operations are strictly prohibited." });
    }
}

using System.Data;
using System.Data.SqlClient;
using System.Diagnostics;
using backend.HelperClasses;
using backend.Model;
using backend.Services.Reporting;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles enterprise reports API requests, validation, and responses.
public class EnterpriseReportsController : ControllerBase
{
    public const int ACCESS_ID_REPORTS_PORTAL = 3002;
    public const int ACCESS_ID_REPORTS_MY = 3101;
    public const int ACCESS_ID_REPORTS_TEAM = 3102;
    public const int ACCESS_ID_REPORTS_HR = 3103;
    public const int ACCESS_ID_REPORTS_LEAVE = 3104;
    public const int ACCESS_ID_REPORTS_ATTENDANCE = 3105;
    public const int ACCESS_ID_REPORTS_SHIFT = 3106;
    public const int ACCESS_ID_REPORTS_PAYROLL = 3107;
    public const int ACCESS_ID_REPORTS_EXECUTIVE = 3108;
    public const int ACCESS_ID_REPORTS_AUDIT = 3109;
    public const int ACCESS_ID_REPORTS_EXPORT_PDF = 3110;
    public const int ACCESS_ID_REPORTS_EXPORT_EXCEL = 3111;
    public const int ACCESS_ID_REPORTS_EXPORT_CSV = 3112;
    public const int ACCESS_ID_REPORTS_SENSITIVE_PAYROLL = 3113;
    public const int ACCESS_ID_REPORTS_BANK_INFO = 3114;

    private readonly string _connectionString;
    private readonly IReportCatalogService _catalogService;
    private readonly IReportScopeService _scopeService;
    private readonly IReportExecutionService _executionService;
    private readonly IReportExportService _exportService;
    private readonly APIHelper _apiHelper;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<EnterpriseReportsController> _logger;
    private readonly backend.Services.Notification.INotificationService? _notificationService;

    public EnterpriseReportsController(
        IConfiguration configuration,
        IReportCatalogService catalogService,
        IReportScopeService scopeService,
        IReportExecutionService executionService,
        IReportExportService exportService,
        APIHelper apiHelper,
        IHttpContextAccessor httpContextAccessor,
        ILogger<EnterpriseReportsController> logger,
        backend.Services.Notification.INotificationService? notificationService = null)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection string is not configured.");
        _catalogService = catalogService;
        _scopeService = scopeService;
        _executionService = executionService;
        _exportService = exportService;
        _apiHelper = apiHelper;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
        _notificationService = notificationService;
    }

    // Attempts try authenticate and reports whether it succeeds.
    private bool TryAuthenticate(out string userId, out IActionResult? failureResult)
    {
        userId = string.Empty;
        failureResult = null;
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;

        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out userId))
        {
            failureResult = StatusCode(401, new { success = false, message = "Authentication required. Please log in." });
            return false;
        }

        // Reporting access requires at least Enterprise Reports Portal (3002) OR My Reports self-service (3101)
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_REPORTS_PORTAL, ACCESS_ID_REPORTS_MY }, httpCtx))
        {
            failureResult = StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to access reports." });
            return false;
        }

        return true;
    }

    // Returns the result produced by get client ip.
    private string? GetClientIp()
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        return httpCtx.Connection.RemoteIpAddress?.ToString()
            ?? httpCtx.Request.Headers["X-Forwarded-For"].FirstOrDefault();
    }

    // Returns the result produced by get user agent.
    private string? GetUserAgent()
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        return httpCtx.Request.Headers["User-Agent"].FirstOrDefault();
    }

    [HttpGet("catalog")]
    // Returns the result produced by get catalog.
    public async Task<IActionResult> GetCatalog()
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        try
        {
            var catalog = await _catalogService.GetCatalogAsync(userId);
            return Ok(new { success = true, data = catalog });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching report catalog for user {UserId}", userId);
            return StatusCode(500, new { success = false, message = "Failed to retrieve report catalog." });
        }
    }

    [HttpGet("lookups")]
    // Returns the result produced by get lookups.
    public async Task<IActionResult> GetLookups()
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        try
        {
            var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
            var hasOrgScope = _apiHelper.AccessValidate(
                new[] { ACCESS_ID_REPORTS_TEAM, ACCESS_ID_REPORTS_HR, ACCESS_ID_REPORTS_LEAVE,
                        ACCESS_ID_REPORTS_ATTENDANCE, ACCESS_ID_REPORTS_SHIFT, ACCESS_ID_REPORTS_PAYROLL,
                        ACCESS_ID_REPORTS_EXECUTIVE, ACCESS_ID_REPORTS_AUDIT, 1001, 4001, 4002 },
                httpCtx);

            using var con = new SqlConnection(_connectionString);
            await con.OpenAsync();

            var depts = new List<object>();
            var desigs = new List<object>();
            var periods = new List<object>();

            if (hasOrgScope)
            {
                // Full organizational lookups for authorized managerial/HR roles
                using (var cmd = new SqlCommand("SELECT [DepartmentID], [DepartmentCode], [DepartmentName] FROM [dbo].[GP_Departments] WHERE [IsActive] = 1 ORDER BY [DepartmentName];", con))
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    while (await reader.ReadAsync())
                    {
                        depts.Add(new { departmentID = reader.GetInt32(0), departmentCode = reader.GetString(1), departmentName = reader.GetString(2) });
                    }
                }

                using (var cmd = new SqlCommand("SELECT [DesignationID], [DesignationCode], [DesignationName] FROM [dbo].[GP_Designations] WHERE [IsActive] = 1 ORDER BY [DesignationName];", con))
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    while (await reader.ReadAsync())
                    {
                        desigs.Add(new { designationID = reader.GetInt32(0), designationCode = reader.GetString(1), designationName = reader.GetString(2) });
                    }
                }

                using (var cmd = new SqlCommand("SELECT TOP 36 [PayrollPeriodID], [PeriodCode], [PeriodName], [PayrollYear], [PayrollMonth] FROM [dbo].[GP_PayrollPeriods] ORDER BY [PayrollYear] DESC, [PayrollMonth] DESC;", con))
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    while (await reader.ReadAsync())
                    {
                        periods.Add(new { payrollPeriodID = reader.GetInt32(0), periodCode = reader.GetString(1), periodName = reader.GetString(2), payrollYear = reader.GetInt32(3), payrollMonth = reader.GetInt32(4) });
                    }
                }
            }
            else
            {
                // Scoped personal lookups for basic self-service users: only linked department and active/recent periods
                const string personalSql = @"
                    SELECT TOP 1 d.[DepartmentID], d.[DepartmentCode], d.[DepartmentName]
                    FROM [dbo].[GP_Employees] e
                    JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
                    JOIN [dbo].[GP_Users] u ON (e.[LoginID] = u.[LoginID] OR e.[Email] = u.[Email] OR e.[EmployeeNumber] = u.[UserName] OR e.[EmployeeNumber] = u.[LoginID])
                    WHERE (LOWER(u.[UserName]) = LOWER(@UID) OR LOWER(u.[LoginID]) = LOWER(@UID) OR LOWER(u.[Email]) = LOWER(@UID))
                      AND e.[IsActive] = 1 AND d.[IsActive] = 1;";

                using (var cmd = new SqlCommand(personalSql, con))
                {
                    cmd.Parameters.Add(new SqlParameter("@UID", SqlDbType.NVarChar, 100) { Value = userId });
                    using var reader = await cmd.ExecuteReaderAsync();
                    if (await reader.ReadAsync())
                    {
                        depts.Add(new { departmentID = reader.GetInt32(0), departmentCode = reader.GetString(1), departmentName = reader.GetString(2) });
                    }
                }

                // Recent active periods for self-service payslips (last 12 months)
                using (var cmd = new SqlCommand("SELECT TOP 12 [PayrollPeriodID], [PeriodCode], [PeriodName], [PayrollYear], [PayrollMonth] FROM [dbo].[GP_PayrollPeriods] WHERE [IsFinalized] = 1 ORDER BY [PayrollYear] DESC, [PayrollMonth] DESC;", con))
                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    while (await reader.ReadAsync())
                    {
                        periods.Add(new { payrollPeriodID = reader.GetInt32(0), periodCode = reader.GetString(1), periodName = reader.GetString(2), payrollYear = reader.GetInt32(3), payrollMonth = reader.GetInt32(4) });
                    }
                }
            }

            var leaveTypes = new List<object>();
            using (var cmd = new SqlCommand("SELECT [LeaveTypeID], [LeaveTypeCode], [LeaveTypeName] FROM [dbo].[GP_LeaveTypes] WHERE [IsActive] = 1 ORDER BY [LeaveTypeName];", con))
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    leaveTypes.Add(new { leaveTypeID = reader.GetInt32(0), leaveTypeCode = reader.GetString(1), leaveTypeName = reader.GetString(2) });
                }
            }

            return Ok(new { success = true, data = new { departments = depts, designations = desigs, payrollPeriods = periods, leaveTypes } });
        }
        catch (Exception ex)
        {
            var correlationId = Activity.Current?.Id ?? _httpContextAccessor.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
            _logger.LogError(ex, "Error fetching reporting lookups for user {UserId}. CorrelationId: {CorrelationId}", userId, correlationId);
            return StatusCode(500, new { success = false, message = "Failed to retrieve reporting lookups.", correlationId });
        }
    }

    [HttpGet("{reportCode}/definition")]
    // Returns the result produced by get definition.
    public async Task<IActionResult> GetDefinition(string reportCode)
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        try
        {
            var def = await _catalogService.GetDefinitionAsync(reportCode, userId);
            if (def == null || !def.IsActive)
            {
                return NotFound(new { success = false, message = $"Report '{reportCode}' not found or you do not have permission to access it." });
            }

            var scope = await _scopeService.ResolveScopeAsync(reportCode, null, userId);

            return Ok(new
            {
                success = true,
                data = new
                {
                    definition = def,
                    resolvedScope = scope
                }
            });
        }
        catch (Exception ex)
        {
            var correlationId = Activity.Current?.Id ?? _httpContextAccessor.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
            _logger.LogError(ex, "Error fetching report definition for {ReportCode} by user {UserId}. CorrelationId: {CorrelationId}", reportCode, userId, correlationId);
            return StatusCode(500, new { success = false, message = "Failed to retrieve report definition.", correlationId });
        }
    }

    [HttpPost("{reportCode}/preview")]
    // Performs preview report for this feature.
    public async Task<IActionResult> PreviewReport(string reportCode, [FromBody] ReportRequestDTO request)
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        // Enforce route authoritativeness and reject payload conflicts
        if (!string.IsNullOrWhiteSpace(request.ReportCode) &&
            !string.Equals(request.ReportCode.Trim(), reportCode.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { success = false, message = $"Route report code '{reportCode}' conflicts with request payload report code '{request.ReportCode}'." });
        }
        request.ReportCode = reportCode;

        try
        {
            var def = await _catalogService.GetDefinitionAsync(reportCode, userId);
            if (def == null || !def.IsActive)
            {
                return NotFound(new { success = false, message = $"Report '{reportCode}' not found or is inactive." });
            }

            if (def.RequiredAccessID == ACCESS_ID_REPORTS_MY)
            {
                request.RequestedScope = "SELF";
            }

            if (!def.SupportsScreen)
            {
                return BadRequest(new { success = false, message = $"Report '{reportCode}' does not support screen display." });
            }

            var result = await _executionService.ExecuteReportPreviewAsync(
                request, userId, GetClientIp(), GetUserAgent());

            return Ok(new { success = true, data = result });
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(403, new { success = false, message = ex.Message });
        }
        catch (SqlException ex) when (ex.Number >= 50000)
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
        catch (Exception ex)
        {
            var correlationId = Activity.Current?.Id ?? _httpContextAccessor.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
            _logger.LogError(ex, "Error executing preview for report {ReportCode} by user {UserId}. CorrelationId: {CorrelationId}", reportCode, userId, correlationId);
            return StatusCode(500, new { success = false, message = "An internal server error occurred while processing the report preview.", correlationId });
        }
    }

    [HttpPost("{reportCode}/export/pdf")]
    // Exports the pdf in the selected file format.
    public async Task<IActionResult> ExportPdf(string reportCode, [FromBody] ReportExportRequestDTO request)
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_REPORTS_EXPORT_PDF }, httpCtx))
        {
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to export reports to PDF." });
        }

        // Enforce route authoritativeness and reject payload conflicts
        if (!string.IsNullOrWhiteSpace(request.ReportCode) &&
            !string.Equals(request.ReportCode.Trim(), reportCode.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { success = false, message = $"Route report code '{reportCode}' conflicts with request payload report code '{request.ReportCode}'." });
        }
        request.ReportCode = reportCode;
        request.ExportFormat = "PDF";

        try
        {
            var def = await _catalogService.GetDefinitionAsync(reportCode, userId);
            if (def == null || !def.IsActive)
            {
                return NotFound(new { success = false, message = $"Report '{reportCode}' not found or is inactive." });
            }

            if (def.RequiredAccessID == ACCESS_ID_REPORTS_MY)
            {
                request.RequestedScope = "SELF";
            }

            if (!def.SupportsPDF)
            {
                return BadRequest(new { success = false, message = $"Report '{reportCode}' does not support PDF export." });
            }

            var correlationId = Activity.Current?.Id ?? _httpContextAccessor.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
            var exportResult = await _exportService.ExportAsync(
                request, userId, GetClientIp(), GetUserAgent());

            await QueueReportExportNotificationAsync(
                userId,
                reportCode,
                def.ReportName,
                "PDF",
                exportResult.ExportHistoryId,
                success: true,
                correlationId: correlationId);

            return File(exportResult.FileBytes, exportResult.ContentType, exportResult.FileName);
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(403, new { success = false, message = ex.Message });
        }
        catch (SqlException ex) when (ex.Number >= 50000)
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
        catch (Exception ex)
        {
            var correlationId = Activity.Current?.Id ?? _httpContextAccessor.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
            _logger.LogError(ex, "Error generating PDF export for report {ReportCode} by user {UserId}. CorrelationId: {CorrelationId}", reportCode, userId, correlationId);
            return StatusCode(500, new { success = false, message = "An internal server error occurred while exporting the PDF document.", correlationId });
        }
    }

    [HttpPost("{reportCode}/export/excel")]
    // Exports the excel in the selected file format.
    public async Task<IActionResult> ExportExcel(string reportCode, [FromBody] ReportExportRequestDTO request)
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_REPORTS_EXPORT_EXCEL }, httpCtx))
        {
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to export reports to Excel." });
        }

        // Enforce route authoritativeness and reject payload conflicts
        if (!string.IsNullOrWhiteSpace(request.ReportCode) &&
            !string.Equals(request.ReportCode.Trim(), reportCode.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { success = false, message = $"Route report code '{reportCode}' conflicts with request payload report code '{request.ReportCode}'." });
        }
        request.ReportCode = reportCode;
        request.ExportFormat = "EXCEL";

        try
        {
            var def = await _catalogService.GetDefinitionAsync(reportCode, userId);
            if (def == null || !def.IsActive)
            {
                return NotFound(new { success = false, message = $"Report '{reportCode}' not found or is inactive." });
            }

            if (def.RequiredAccessID == ACCESS_ID_REPORTS_MY)
            {
                request.RequestedScope = "SELF";
            }

            if (!def.SupportsExcel)
            {
                return BadRequest(new { success = false, message = $"Report '{reportCode}' does not support Excel export." });
            }

            var correlationId = Activity.Current?.Id ?? _httpContextAccessor.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
            var exportResult = await _exportService.ExportAsync(
                request, userId, GetClientIp(), GetUserAgent());

            await QueueReportExportNotificationAsync(
                userId,
                reportCode,
                def.ReportName,
                "EXCEL",
                exportResult.ExportHistoryId,
                success: true,
                correlationId: correlationId);

            return File(exportResult.FileBytes, exportResult.ContentType, exportResult.FileName);
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(403, new { success = false, message = ex.Message });
        }
        catch (SqlException ex) when (ex.Number >= 50000)
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
        catch (Exception ex)
        {
            var correlationId = Activity.Current?.Id ?? _httpContextAccessor.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
            _logger.LogError(ex, "Error generating Excel export for report {ReportCode} by user {UserId}. CorrelationId: {CorrelationId}", reportCode, userId, correlationId);
            return StatusCode(500, new { success = false, message = "An internal server error occurred while exporting the Excel workbook.", correlationId });
        }
    }

    [HttpPost("{reportCode}/export/csv")]
    // Exports the csv in the selected file format.
    public async Task<IActionResult> ExportCsv(string reportCode, [FromBody] ReportExportRequestDTO request)
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_REPORTS_EXPORT_CSV }, httpCtx))
        {
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to export reports to CSV." });
        }

        // Enforce route authoritativeness and reject payload conflicts
        if (!string.IsNullOrWhiteSpace(request.ReportCode) &&
            !string.Equals(request.ReportCode.Trim(), reportCode.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { success = false, message = $"Route report code '{reportCode}' conflicts with request payload report code '{request.ReportCode}'." });
        }
        request.ReportCode = reportCode;
        request.ExportFormat = "CSV";

        try
        {
            var def = await _catalogService.GetDefinitionAsync(reportCode, userId);
            if (def == null || !def.IsActive)
            {
                return NotFound(new { success = false, message = $"Report '{reportCode}' not found or is inactive." });
            }

            if (def.RequiredAccessID == ACCESS_ID_REPORTS_MY)
            {
                request.RequestedScope = "SELF";
            }

            if (!def.SupportsCSV)
            {
                return BadRequest(new { success = false, message = $"Report '{reportCode}' does not support CSV export." });
            }

            var correlationId = Activity.Current?.Id ?? _httpContextAccessor.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
            var exportResult = await _exportService.ExportAsync(
                request, userId, GetClientIp(), GetUserAgent());

            await QueueReportExportNotificationAsync(
                userId,
                reportCode,
                def.ReportName,
                "CSV",
                exportResult.ExportHistoryId,
                success: true,
                correlationId: correlationId);

            return File(exportResult.FileBytes, exportResult.ContentType, exportResult.FileName);
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(403, new { success = false, message = ex.Message });
        }
        catch (SqlException ex) when (ex.Number >= 50000)
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
        catch (Exception ex)
        {
            var correlationId = Activity.Current?.Id ?? _httpContextAccessor.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
            _logger.LogError(ex, "Error generating CSV export for report {ReportCode} by user {UserId}. CorrelationId: {CorrelationId}", reportCode, userId, correlationId);
            return StatusCode(500, new { success = false, message = "An internal server error occurred while exporting the CSV document.", correlationId });
        }
    }

    [HttpGet("exports/history")]
    // Returns the result produced by get export history.
    public async Task<IActionResult> GetExportHistory([FromQuery] int limit = 50)
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        try
        {
            var history = await _exportService.GetExportHistoryAsync(userId, limit);
            return Ok(new { success = true, data = history });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching export history for user {UserId}", userId);
            return StatusCode(500, new { success = false, message = "Failed to retrieve export history." });
        }
    }

    [HttpGet("employees")]
    // Returns the result produced by get scoped employees.
    public async Task<IActionResult> GetScopedEmployees(
        [FromQuery] string? search = null,
        [FromQuery] string? reportCode = null,
        [FromQuery] string? requestedScope = null,
        [FromQuery] int? departmentId = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] bool activeOnly = false)
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        try
        {
            var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
            string effectiveReport = !string.IsNullOrWhiteSpace(reportCode)
                ? reportCode.Trim()
                : (_apiHelper.AccessValidate(new[] { ACCESS_ID_REPORTS_LEAVE }, httpCtx) ? "EMPLOYEE_LEAVE_HISTORY" : "TEAM_LEAVE");

            var scope = await _scopeService.ResolveScopeAsync(effectiveReport, requestedScope, userId);
            if (!scope.IsAuthorized)
            {
                return StatusCode(403, new { success = false, message = $"Access Denied: {scope.ScopeReason}" });
            }

            using var con = new SqlConnection(_connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand(@"
                CREATE TABLE #AllowedEmps ([EmployeeID] INT PRIMARY KEY);
                INSERT INTO #AllowedEmps
                EXEC [dbo].[GetScopedEmployeeIDs]
                    @LoginID = @LoginID,
                    @ResolvedScope = @ResolvedScope,
                    @ResolvedEmployeeID = @UserEmpID,
                    @FilterDepartmentID = @DeptID,
                    @FilterEmployeeID = NULL;

                SELECT COUNT(1)
                FROM [dbo].[GP_Employees] e
                INNER JOIN #AllowedEmps a ON e.[EmployeeID] = a.[EmployeeID]
                WHERE (@ActiveOnly = 0 OR e.[IsActive] = 1)
                  AND (@Search IS NULL OR @Search = ''
                       OR e.[EmployeeNumber] LIKE '%' + @Search + '%'
                       OR e.[FirstName] LIKE '%' + @Search + '%'
                       OR e.[LastName] LIKE '%' + @Search + '%'
                       OR e.[DisplayName] LIKE '%' + @Search + '%'
                       OR e.[Email] LIKE '%' + @Search + '%');

                SELECT
                    e.[EmployeeID],
                    e.[EmployeeNumber],
                    ISNULL(e.[DisplayName], CONCAT(e.[FirstName], ' ', e.[LastName])) AS [EmployeeName],
                    e.[FirstName],
                    e.[LastName],
                    e.[Email],
                    e.[DepartmentID],
                    ISNULL(d.[DepartmentName], 'Unassigned') AS [DepartmentName],
                    e.[DesignationID],
                    ISNULL(des.[DesignationName], 'Unassigned') AS [DesignationName],
                    ISNULL(e.[EmploymentStatus], CASE WHEN e.[IsActive] = 1 THEN 'Active' ELSE 'Inactive' END) AS [EmploymentStatus],
                    e.[IsActive]
                FROM [dbo].[GP_Employees] e
                INNER JOIN #AllowedEmps a ON e.[EmployeeID] = a.[EmployeeID]
                LEFT JOIN [dbo].[GP_Departments] d ON e.[DepartmentID] = d.[DepartmentID]
                LEFT JOIN [dbo].[GP_Designations] des ON e.[DesignationID] = des.[DesignationID]
                WHERE (@ActiveOnly = 0 OR e.[IsActive] = 1)
                  AND (@Search IS NULL OR @Search = ''
                       OR e.[EmployeeNumber] LIKE '%' + @Search + '%'
                       OR e.[FirstName] LIKE '%' + @Search + '%'
                       OR e.[LastName] LIKE '%' + @Search + '%'
                       OR e.[DisplayName] LIKE '%' + @Search + '%'
                       OR e.[Email] LIKE '%' + @Search + '%')
                ORDER BY e.[EmployeeNumber]
                OFFSET (@PageNumber - 1) * @PageSize ROWS
                FETCH NEXT @PageSize ROWS ONLY;

                DROP TABLE #AllowedEmps;", con);

            cmd.Parameters.AddWithValue("@LoginID", userId);
            cmd.Parameters.AddWithValue("@ResolvedScope", scope.ResolvedScope);
            cmd.Parameters.AddWithValue("@UserEmpID", (object?)scope.ResolvedEmployeeID ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@DeptID", (object?)departmentId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@ActiveOnly", activeOnly ? 1 : 0);
            cmd.Parameters.AddWithValue("@Search", string.IsNullOrWhiteSpace(search) ? DBNull.Value : search.Trim());
            cmd.Parameters.AddWithValue("@PageNumber", Math.Max(1, pageNumber));
            cmd.Parameters.AddWithValue("@PageSize", Math.Clamp(pageSize, 1, 100));

            using var reader = await cmd.ExecuteReaderAsync();
            int totalRecords = 0;
            if (await reader.ReadAsync())
            {
                totalRecords = reader.GetInt32(0);
            }

            await reader.NextResultAsync();
            var items = new List<object>();
            while (await reader.ReadAsync())
            {
                items.Add(new
                {
                    employeeID = reader.GetInt32(0),
                    employeeNumber = reader.GetString(1),
                    employeeName = reader.GetString(2),
                    firstName = reader.IsDBNull(3) ? null : reader.GetString(3),
                    lastName = reader.IsDBNull(4) ? null : reader.GetString(4),
                    email = reader.IsDBNull(5) ? null : reader.GetString(5),
                    departmentID = reader.IsDBNull(6) ? (int?)null : reader.GetInt32(6),
                    departmentName = reader.GetString(7),
                    designationID = reader.IsDBNull(8) ? (int?)null : reader.GetInt32(8),
                    designationName = reader.GetString(9),
                    employmentStatus = reader.GetString(10),
                    isActive = reader.GetBoolean(11)
                });
            }

            int safePageSize = Math.Clamp(pageSize, 1, 100);
            int totalPages = totalRecords == 0 ? 0 : (int)Math.Ceiling((double)totalRecords / safePageSize);

            return Ok(new
            {
                success = true,
                data = new
                {
                    items,
                    pageNumber = Math.Max(1, pageNumber),
                    pageSize = safePageSize,
                    totalRecords,
                    totalPages
                }
            });
        }
        catch (Exception ex)
        {
            var correlationId = Activity.Current?.Id ?? _httpContextAccessor.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
            _logger.LogError(ex, "Error fetching scoped employees for user {UserId}. CorrelationId: {CorrelationId}", userId, correlationId);
            return StatusCode(500, new { success = false, message = "Failed to retrieve scoped employees.", correlationId });
        }
    }

    // Shared report export notification queueing helper ensuring explicit recipient binding and correct format metadata.
    private async Task QueueReportExportNotificationAsync(
        string authenticatedLoginId,
        string reportCode,
        string reportName,
        string exportFormat,
        long exportHistoryId,
        bool success,
        string correlationId)
    {
        if (_notificationService == null) return;

        try
        {
            var eventCode = success ? "REPORT_EXPORT_COMPLETED" : "REPORT_EXPORT_FAILED";
            var normalizedFormat = exportFormat.ToUpperInvariant();
            var idempotencyKey = exportHistoryId > 0
                ? $"REPORT_EXPORT:{reportCode}:{authenticatedLoginId}:{normalizedFormat}:{exportHistoryId}"
                : $"REPORT_EXPORT:{reportCode}:{authenticatedLoginId}:{normalizedFormat}:{Guid.NewGuid():N}";

            var payload = new Dictionary<string, object?>
            {
                ["ReportCode"] = reportCode,
                ["ReportName"] = reportName,
                ["ExportFormat"] = normalizedFormat,
                ["ExportHistoryID"] = exportHistoryId,
                ["RecipientLoginID"] = authenticatedLoginId,
                ["RequestedBy"] = authenticatedLoginId,
                ["LoginID"] = authenticatedLoginId,
                ["Success"] = success
            };

            await _notificationService.QueueOutboxEventAsync(
                eventCode,
                "Reports",
                reportCode,
                payload,
                idempotencyKey,
                correlationId);
        }
        catch (Exception notifEx)
        {
            _logger.LogWarning(notifEx, "Failed to queue {ExportFormat} export notification for report {ReportCode}", exportFormat, reportCode);
        }
    }
}

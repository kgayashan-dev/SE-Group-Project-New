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
// Handles enterprise leave reports API requests, validation, and responses.
public class EnterpriseLeaveReportsController : ControllerBase
{
    public const int ACCESS_ID_REPORTS_PORTAL = 3002;
    public const int ACCESS_ID_REPORTS_LEAVE = 3104;
    public const int ACCESS_ID_REPORTS_EXPORT_PDF = 3110;
    public const int ACCESS_ID_REPORTS_EXPORT_EXCEL = 3111;
    public const int ACCESS_ID_REPORTS_EXPORT_CSV = 3112;

    private readonly string _connectionString;
    private readonly IReportCatalogService _catalogService;
    private readonly IReportScopeService _scopeService;
    private readonly IReportExecutionService _executionService;
    private readonly IReportExportService _exportService;
    private readonly APIHelper _apiHelper;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<EnterpriseLeaveReportsController> _logger;

    public EnterpriseLeaveReportsController(
        IConfiguration configuration,
        IReportCatalogService catalogService,
        IReportScopeService scopeService,
        IReportExecutionService executionService,
        IReportExportService exportService,
        APIHelper apiHelper,
        IHttpContextAccessor httpContextAccessor,
        ILogger<EnterpriseLeaveReportsController> logger)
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

        // Enterprise Leave Reports requires Enterprise Reports Portal (3002) AND Enterprise Leave Reports (3104)
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_REPORTS_PORTAL }, httpCtx) ||
            !_apiHelper.AccessValidate(new[] { ACCESS_ID_REPORTS_LEAVE }, httpCtx))
        {
            failureResult = StatusCode(403, new { success = false, message = "Access Denied: Enterprise Leave Reports module requires access permissions 3002 and 3104." });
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
    // Returns the result produced by get leave catalog.
    public async Task<IActionResult> GetLeaveCatalog()
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        try
        {
            var fullCatalog = await _catalogService.GetCatalogAsync(userId);
            var leaveCatalog = fullCatalog
                .Where(r => r.ReportCategory == "LEAVE" || r.ReportCategory == "LEAVE_REPORTS")
                .ToList();

            return Ok(new { success = true, data = leaveCatalog });
        }
        catch (Exception ex)
        {
            var correlationId = Activity.Current?.Id ?? _httpContextAccessor.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
            _logger.LogError(ex, "Error fetching leave report catalog for user {UserId}. CorrelationId: {CorrelationId}", userId, correlationId);
            return StatusCode(500, new { success = false, message = "Failed to retrieve leave reports catalog.", correlationId });
        }
    }

    [HttpGet("lookups")]
    // Returns the result produced by get leave lookups.
    public async Task<IActionResult> GetLeaveLookups()
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        try
        {
            using var con = new SqlConnection(_connectionString);
            await con.OpenAsync();

            var depts = new List<object>();
            using (var cmd = new SqlCommand("SELECT [DepartmentID], [DepartmentCode], [DepartmentName] FROM [dbo].[GP_Departments] WHERE [IsActive] = 1 ORDER BY [DepartmentName];", con))
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    depts.Add(new { departmentID = reader.GetInt32(0), departmentCode = reader.GetString(1), departmentName = reader.GetString(2) });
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

            var statuses = new[]
            {
                new { value = "ALL", label = "All Statuses" },
                new { value = "Pending Manager", label = "Pending Manager" },
                new { value = "Pending HR", label = "Pending HR" },
                new { value = "Approved", label = "Approved" },
                new { value = "Rejected", label = "Rejected" },
                new { value = "Cancelled", label = "Cancelled" },
                new { value = "Returned", label = "Returned" }
            };

            return Ok(new { success = true, data = new { departments = depts, leaveTypes, statuses } });
        }
        catch (Exception ex)
        {
            var correlationId = Activity.Current?.Id ?? _httpContextAccessor.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
            _logger.LogError(ex, "Error fetching leave report lookups for user {UserId}. CorrelationId: {CorrelationId}", userId, correlationId);
            return StatusCode(500, new { success = false, message = "Failed to retrieve leave report lookups.", correlationId });
        }
    }

    [HttpGet("employees")]
    // Returns the result produced by get scoped employees.
    public async Task<IActionResult> GetScopedEmployees(
        [FromQuery] string? search = null,
        [FromQuery] string? requestedScope = null,
        [FromQuery] int? departmentId = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] bool activeOnly = false)
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        try
        {
            var scope = await _scopeService.ResolveScopeAsync("EMPLOYEE_LEAVE_HISTORY", requestedScope, userId);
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

    [HttpPost("preview")]
    // Performs preview report for this feature.
    public async Task<IActionResult> PreviewReport([FromBody] ReportRequestDTO request)
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        if (string.IsNullOrWhiteSpace(request.ReportCode))
        {
            return BadRequest(new { success = false, message = "ReportCode is required." });
        }

        try
        {
            var def = await _catalogService.GetDefinitionAsync(request.ReportCode, userId);
            if (def == null || !def.IsActive)
            {
                return NotFound(new { success = false, message = $"Report '{request.ReportCode}' not found or is inactive." });
            }

            if (def.ReportCategory != "LEAVE" && def.ReportCategory != "LEAVE_REPORTS")
            {
                return BadRequest(new { success = false, message = $"Report '{request.ReportCode}' is not a leave report." });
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
            _logger.LogError(ex, "Error generating leave report preview for {ReportCode}. CorrelationId: {CorrelationId}", request.ReportCode, correlationId);
            return StatusCode(500, new { success = false, message = "An error occurred while generating report preview.", correlationId });
        }
    }

    [HttpPost("export/pdf")]
    // Exports the pdf in the selected file format.
    public async Task<IActionResult> ExportPdf([FromBody] ReportExportRequestDTO request)
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_REPORTS_EXPORT_PDF }, httpCtx))
        {
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to export reports to PDF (Access 3110 required)." });
        }

        request.ExportFormat = "PDF";
        return await ExecuteExportAsync(request, userId, "application/pdf");
    }

    [HttpPost("export/excel")]
    // Exports the excel in the selected file format.
    public async Task<IActionResult> ExportExcel([FromBody] ReportExportRequestDTO request)
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_REPORTS_EXPORT_EXCEL }, httpCtx))
        {
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to export reports to Excel (Access 3111 required)." });
        }

        request.ExportFormat = "EXCEL";
        return await ExecuteExportAsync(request, userId, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
    }

    [HttpPost("export/csv")]
    // Exports the csv in the selected file format.
    public async Task<IActionResult> ExportCsv([FromBody] ReportExportRequestDTO request)
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_REPORTS_EXPORT_CSV }, httpCtx))
        {
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to export reports to CSV (Access 3112 required)." });
        }

        request.ExportFormat = "CSV";
        return await ExecuteExportAsync(request, userId, "text/csv");
    }

    // Handles the export workflow.
    private async Task<IActionResult> ExecuteExportAsync(ReportExportRequestDTO request, string userId, string defaultContentType)
    {
        if (string.IsNullOrWhiteSpace(request.ReportCode))
        {
            return BadRequest(new { success = false, message = "ReportCode is required." });
        }

        try
        {
            var def = await _catalogService.GetDefinitionAsync(request.ReportCode, userId);
            if (def == null || !def.IsActive)
            {
                return NotFound(new { success = false, message = $"Report '{request.ReportCode}' not found or is inactive." });
            }

            if (def.ReportCategory != "LEAVE" && def.ReportCategory != "LEAVE_REPORTS")
            {
                return BadRequest(new { success = false, message = $"Report '{request.ReportCode}' is not a leave report." });
            }

            var exportResult = await _exportService.ExportAsync(
                request, userId, GetClientIp(), GetUserAgent());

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
            _logger.LogError(ex, "Error exporting leave report {ReportCode} ({Format}). CorrelationId: {CorrelationId}", request.ReportCode, request.ExportFormat, correlationId);
            return StatusCode(500, new { success = false, message = "An error occurred while generating export.", correlationId });
        }
    }
}

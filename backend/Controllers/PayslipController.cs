using System.Data;
using System.Data.SqlClient;
using backend.HelperClasses;
using backend.Model;
using backend.Reports.Models;
using backend.Services.Notification;
using backend.Services.Reporting;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles payslip API requests, validation, and responses.
public class PayslipController : ControllerBase
{
    private const int ACCESS_ID_SALARY_SLIPS = 7002;
    private const int MAX_BULK_ZIP_LIMIT = 500;

    private readonly IPayslipService _payslipService;
    private readonly IPdfReportService _pdfReportService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;
    private readonly DBAccess _dba;
    private readonly ILogger<PayslipController> _logger;
    private readonly INotificationService? _notificationService;

    public PayslipController(
        IPayslipService payslipService,
        IPdfReportService pdfReportService,
        IHttpContextAccessor httpContextAccessor,
        APIHelper apiHelper,
        DBAccess dba,
        ILogger<PayslipController> logger,
        INotificationService? notificationService = null)
    {
        _payslipService = payslipService;
        _pdfReportService = pdfReportService;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
        _dba = dba;
        _logger = logger;
        _notificationService = notificationService;
    }

    // Attempts try get authenticated user and reports whether it succeeds.
    private bool TryGetAuthenticatedUser(out string userId)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        return APIHelper.TryGetAuthenticatedUserId(httpCtx, out userId);
    }

    // Checks whether the management access meets the required conditions.
    private bool HasManagementAccess()
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        return _apiHelper.AccessValidate(ACCESS_ID_SALARY_SLIPS, httpCtx);
    }

    // Performs log audit for this feature.
    private void LogAudit(string actionType, string tableName, string recordId, string narration, string userId)
    {
        try
        {
            var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
            var ipAddress = httpCtx?.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
            var userRole = APIHelper.GetAuthenticatedUserRole(httpCtx);

            var sp = "[dbo].[usp_InsertAuditTrail]";
            var parameters = new[]
            {
                new SqlParameter("@TableName", SqlDbType.NVarChar, 100) { Value = tableName },
                new SqlParameter("@RecordId", SqlDbType.NVarChar, 100) { Value = recordId },
                new SqlParameter("@ActionType", SqlDbType.VarChar, 20) { Value = actionType.Length > 20 ? actionType.Substring(0, 20) : actionType },
                new SqlParameter("@OldValues", SqlDbType.NVarChar) { Value = DBNull.Value },
                new SqlParameter("@NewValues", SqlDbType.NVarChar) { Value = DBNull.Value },
                new SqlParameter("@AffectedColumns", SqlDbType.NVarChar) { Value = DBNull.Value },
                new SqlParameter("@Module", SqlDbType.NVarChar, 100) { Value = "Payroll" },
                new SqlParameter("@Narration", SqlDbType.NVarChar) { Value = narration },
                new SqlParameter("@UserId", SqlDbType.NVarChar, 100) { Value = userId },
                new SqlParameter("@UserRole", SqlDbType.NVarChar, 50) { Value = string.IsNullOrWhiteSpace(userRole) ? (object)DBNull.Value : userRole },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50) { Value = ipAddress },
                new SqlParameter("@UserAgent", SqlDbType.NVarChar, 255) { Value = (object?)httpCtx?.Request.Headers["User-Agent"].ToString() ?? DBNull.Value }
            };

            _dba.ExecuteCommand(sp, parameters);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to write audit trail entry for action {ActionType}", actionType);
        }
    }

    // Handles the sql exception workflow.
    private IActionResult HandleSqlException(SqlException ex, string operationName)
    {
        if (ex.Number >= 59100 && ex.Number <= 59199)
        {
            _logger.LogWarning("Business rule validation in PayslipController.{Operation}: Code {Number}, Message: {Message}",
                operationName, ex.Number, ex.Message);
            return BadRequest(new { success = false, message = ex.Message, code = ex.Number });
        }

        _logger.LogError(ex, "SQL error in PayslipController.{Operation}: Code {Number}, Message: {Message}",
            operationName, ex.Number, ex.Message);
        return StatusCode(500, new { success = false, message = "An error occurred while processing the payslip request." });
    }

    // =========================================================================
    // 1. SELF-SERVICE ENDPOINTS (Authenticated Employee)
    // =========================================================================

    // Returns paginated finalized payslip history for the signed-in employee (filtered optionally by year).
    [HttpGet("my")]
    public async Task<IActionResult> GetMyPayslipHistory([FromQuery] int? year, [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20)
    {
        if (!TryGetAuthenticatedUser(out var userId))
        {
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        }

        var empId = _payslipService.ResolveEmployeeId(userId);
        if (!empId.HasValue)
        {
            return StatusCode(403, new { success = false, message = "No active employee profile is linked to this user account." });
        }

        try
        {
            var pagedResult = await _payslipService.GetEmployeePayslipHistoryAsync(empId.Value, year, pageNumber, pageSize);
            LogAudit("VIEW", "GP_Employees", empId.Value.ToString(),
                $"Viewed self-service payslip history (Page {pageNumber}).", userId);
            return Ok(new { success = true, data = pagedResult });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetMyPayslipHistory));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error retrieving self-service payslip history");
            return StatusCode(500, new { success = false, message = "Failed to retrieve payslip history." });
        }
    }

    [HttpGet("my/{payrollRecordId}/pdf")]
    // Downloads the my payslip pdf for the user.
    public async Task<IActionResult> DownloadMyPayslipPdf(long payrollRecordId)
    {
        if (!TryGetAuthenticatedUser(out var userId))
        {
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        }

        var empId = _payslipService.ResolveEmployeeId(userId);
        if (!empId.HasValue)
        {
            return StatusCode(403, new { success = false, message = "No active employee profile is linked to this user account." });
        }

        var recordEmpId = await _payslipService.GetRecordEmployeeIdAsync(payrollRecordId);
        if (!recordEmpId.HasValue || recordEmpId.Value != empId.Value)
        {
            _logger.LogWarning("Unauthorized payslip PDF access attempt: User '{UserId}' (Emp {EmpId}) tried to access Record {RecordId}",
                userId, empId.Value, payrollRecordId);
            LogAudit("REJECTED_ACCESS", "GP_PayrollRecords", payrollRecordId.ToString(),
                $"Unauthorized cross-employee access attempt: User '{userId}' (EmployeeID {empId.Value}) attempted to access payroll record {payrollRecordId}.", userId);
            return StatusCode(403, new { success = false, message = "You are only permitted to access your own payslips." });
        }

        try
        {
            var model = await _payslipService.GetPayslipDataAsync(payrollRecordId, userId);
            if (model == null)
            {
                return NotFound(new { success = false, message = "Payslip data not found." });
            }

            var pdfBytes = _pdfReportService.GeneratePayslipPdf(model);
            var fileName = FileNameSanitizer.Sanitize($"Payslip_{model.PeriodCode}_{model.EmployeeNumber}.pdf", "payslip.pdf");

            LogAudit("DOWNLOAD", "GP_PayrollRecords", payrollRecordId.ToString(),
                $"Downloaded self-service payslip PDF for period {model.PeriodCode}.", userId);

            return File(pdfBytes, "application/pdf", fileName);
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(DownloadMyPayslipPdf));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error generating self-service payslip PDF for Record {RecordId}", payrollRecordId);
            return StatusCode(500, new { success = false, message = "Failed to generate payslip PDF." });
        }
    }

    // =========================================================================
    // 2. MANAGEMENT ENDPOINTS (AccessID 7002 or Self)
    // =========================================================================

    // Lists payroll periods available for HR/Payroll payslip management (requires Salary Slips AccessID 7002).
    [HttpGet("periods")]
    public IActionResult GetPayslipPeriods([FromQuery] string? status = null)
    {
        if (!TryGetAuthenticatedUser(out _))
        {
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        }

        if (!HasManagementAccess())
        {
            return StatusCode(403, new { success = false, message = "Access denied. Insufficient permissions for Salary Slips (AccessID 7002)." });
        }

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@Status", (object?)status ?? DBNull.Value)
            };

            var dt = _dba.GetData("dbo.GetPayrollProcessingPeriods", pList);
            var list = dt != null ? APIHelper.ConvertAnonymousType(dt) : new List<System.Dynamic.ExpandoObject>();

            return Ok(new
            {
                success = true,
                message = "Payroll periods retrieved successfully.",
                data = list
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetPayslipPeriods));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error retrieving payslip periods");
            return StatusCode(500, new { success = false, message = "Failed to retrieve payroll periods." });
        }
    }

    [HttpGet("period/{payrollPeriodId}")]
    // Returns the result produced by get period payslip employees.
    public async Task<IActionResult> GetPeriodPayslipEmployees(
        int payrollPeriodId,
        [FromQuery] int? departmentId,
        [FromQuery] int? employeeId,
        [FromQuery] string? searchTerm,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 50)
    {
        if (!TryGetAuthenticatedUser(out var userId))
        {
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        }

        if (!HasManagementAccess())
        {
            return StatusCode(403, new { success = false, message = "Access denied. Insufficient permissions for Salary Slips (AccessID 7002)." });
        }

        try
        {
            var pagedResult = await _payslipService.GetPayrollPeriodPayslipEmployeesAsync(
                payrollPeriodId, departmentId, employeeId, searchTerm, pageNumber, pageSize);
            LogAudit("VIEW", "GP_PayrollPeriods", payrollPeriodId.ToString(),
                $"Viewed period payslip employees for period {payrollPeriodId}.", userId);
            return Ok(new { success = true, data = pagedResult });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetPeriodPayslipEmployees));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error retrieving period payslip employees for Period {PeriodId}", payrollPeriodId);
            return StatusCode(500, new { success = false, message = "Failed to retrieve period payslip records." });
        }
    }

    [HttpGet("{payrollRecordId}")]
    // Returns the result produced by get payslip details.
    public async Task<IActionResult> GetPayslipDetails(long payrollRecordId)
    {
        if (!TryGetAuthenticatedUser(out var userId))
        {
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        }

        var hasMgmt = HasManagementAccess();
        var empId = _payslipService.ResolveEmployeeId(userId);
        var recordEmpId = await _payslipService.GetRecordEmployeeIdAsync(payrollRecordId);

        if (!hasMgmt)
        {
            if (!empId.HasValue || !recordEmpId.HasValue || recordEmpId.Value != empId.Value)
            {
                LogAudit("REJECTED_ACCESS", "GP_PayrollRecords", payrollRecordId.ToString(),
                    $"Unauthorized cross-employee access attempt: User '{userId}' attempted to view payslip details for record {payrollRecordId}.", userId);
                return StatusCode(403, new { success = false, message = "Access denied. You do not have permission to view this payslip." });
            }
        }
        else
        {
            if (!recordEmpId.HasValue)
            {
                return NotFound(new { success = false, message = "Payroll record not found." });
            }
        }

        try
        {
            var model = await _payslipService.GetPayslipDataAsync(payrollRecordId, userId);
            if (model == null)
            {
                return NotFound(new { success = false, message = "Payslip data not found." });
            }

            LogAudit("VIEW", "GP_PayrollRecords", payrollRecordId.ToString(),
                $"Viewed payslip details for employee {model.EmployeeNumber} in period {model.PeriodCode}.", userId);

            return Ok(new { success = true, data = model });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetPayslipDetails));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error retrieving payslip details for Record {RecordId}", payrollRecordId);
            return StatusCode(500, new { success = false, message = "Failed to retrieve payslip details." });
        }
    }

    [HttpGet("{payrollRecordId}/pdf")]
    // Downloads the payslip pdf for the user.
    public async Task<IActionResult> DownloadPayslipPdf(long payrollRecordId)
    {
        if (!TryGetAuthenticatedUser(out var userId))
        {
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        }

        var hasMgmt = HasManagementAccess();
        var empId = _payslipService.ResolveEmployeeId(userId);
        var recordEmpId = await _payslipService.GetRecordEmployeeIdAsync(payrollRecordId);

        if (!hasMgmt)
        {
            if (!empId.HasValue || !recordEmpId.HasValue || recordEmpId.Value != empId.Value)
            {
                LogAudit("REJECTED_ACCESS", "GP_PayrollRecords", payrollRecordId.ToString(),
                    $"Unauthorized cross-employee access attempt: User '{userId}' attempted to download payslip PDF for record {payrollRecordId}.", userId);
                return StatusCode(403, new { success = false, message = "Access denied. You do not have permission to download this payslip." });
            }
        }
        else
        {
            if (!recordEmpId.HasValue)
            {
                return NotFound(new { success = false, message = "Payroll record not found." });
            }
        }

        try
        {
            var model = await _payslipService.GetPayslipDataAsync(payrollRecordId, userId);
            if (model == null)
            {
                return NotFound(new { success = false, message = "Payslip data not found." });
            }

            var pdfBytes = _pdfReportService.GeneratePayslipPdf(model);
            var fileName = FileNameSanitizer.Sanitize($"Payslip_{model.PeriodCode}_{model.EmployeeNumber}.pdf", "payslip.pdf");

            LogAudit("DOWNLOAD", "GP_PayrollRecords", payrollRecordId.ToString(),
                $"Downloaded payslip PDF for employee {model.EmployeeNumber} in period {model.PeriodCode}.", userId);

            return File(pdfBytes, "application/pdf", fileName);
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(DownloadPayslipPdf));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error generating payslip PDF for Record {RecordId}", payrollRecordId);
            return StatusCode(500, new { success = false, message = "Failed to generate payslip PDF." });
        }
    }

    [HttpGet("period/{payrollPeriodId}/zip")]
    // Downloads the period payslips zip for the user.
    public async Task<IActionResult> DownloadPeriodPayslipsZip(
        int payrollPeriodId,
        [FromQuery] int? departmentId)
    {
        if (!TryGetAuthenticatedUser(out var userId))
        {
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        }

        if (!HasManagementAccess())
        {
            return StatusCode(403, new { success = false, message = "Access denied. Insufficient permissions for Salary Slips (AccessID 7002)." });
        }

        try
        {
            // Fetch first page to inspect total count and enforce safety limit
            var firstPage = await _payslipService.GetPayrollPeriodPayslipEmployeesAsync(
                payrollPeriodId, departmentId, null, null, 1, 100);

            if (firstPage.TotalCount == 0)
            {
                return NotFound(new { success = false, message = "No finalized payroll records found for this period to generate payslips." });
            }

            if (firstPage.TotalCount > MAX_BULK_ZIP_LIMIT)
            {
                return BadRequest(new { success = false, message = $"Bulk download exceeds maximum limit of {MAX_BULK_ZIP_LIMIT} payslips (Total: {firstPage.TotalCount}). Please filter by department to download in smaller batches." });
            }

            // Retrieve all records across pages guaranteeing complete archive
            var allEmployeeItems = new List<PayslipEmployeeListItemDTO>(firstPage.Items);
            int currentPage = 2;
            int pageSize = 100;
            while (allEmployeeItems.Count < firstPage.TotalCount)
            {
                var nextPage = await _payslipService.GetPayrollPeriodPayslipEmployeesAsync(
                    payrollPeriodId, departmentId, null, null, currentPage, pageSize);
                if (nextPage.Items.Count == 0) break;
                allEmployeeItems.AddRange(nextPage.Items);
                currentPage++;
            }

            if (allEmployeeItems.Count != firstPage.TotalCount)
            {
                return StatusCode(500, new { success = false, message = $"Bulk retrieval incomplete. Expected {firstPage.TotalCount} records but retrieved {allEmployeeItems.Count}." });
            }

            var periodCode = allEmployeeItems[0].PeriodCode;
            var models = new List<PayslipReportModel>();

            foreach (var emp in allEmployeeItems)
            {
                var model = await _payslipService.GetPayslipDataAsync(emp.PayrollRecordId, userId);
                if (model == null)
                {
                    return StatusCode(500, new { success = false, message = $"Failed to load payslip data for record {emp.PayrollRecordId} ({emp.EmployeeNumber})." });
                }

                if (!model.ValidateReconciliation(out var recError))
                {
                    _logger.LogError("Bulk payslips export aborted. Reconciliation failed for employee {EmployeeNumber}: {Error}", emp.EmployeeNumber, recError);
                    return BadRequest(new { success = false, message = $"Bulk payslips export aborted. Financial reconciliation failed for employee {model.EmployeeNumber} ({model.EmployeeName}): {recError}" });
                }

                models.Add(model);
            }

            var zipBytes = _pdfReportService.GenerateBulkPayslipsZip(models, periodCode);
            var zipFileName = FileNameSanitizer.Sanitize($"Payslips_{periodCode}.zip", "payslips.zip");

            LogAudit("DOWNLOAD", "GP_PayrollPeriods", payrollPeriodId.ToString(),
                $"Downloaded bulk payslips ZIP for period {periodCode} ({models.Count} payslips).", userId);

            return File(zipBytes, "application/zip", zipFileName);
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(DownloadPeriodPayslipsZip));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error generating bulk payslips ZIP for Period {PeriodId}", payrollPeriodId);
            return StatusCode(500, new { success = false, message = "Failed to generate bulk payslips ZIP file." });
        }
    }

    [HttpPost("period/{payrollPeriodId}/publish-notifications")]
    // Performs publish payslip notifications for this feature.
    public async Task<IActionResult> PublishPayslipNotifications(int payrollPeriodId)
    {
        if (!TryGetAuthenticatedUser(out var userId))
        {
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        }

        if (!HasManagementAccess())
        {
            return StatusCode(403, new { success = false, message = "Access denied. Insufficient permissions for Salary Slips (AccessID 7002)." });
        }

        try
        {
            var firstPage = await _payslipService.GetPayrollPeriodPayslipEmployeesAsync(payrollPeriodId, null, null, null, 1, 500);
            if (firstPage.TotalCount == 0)
            {
                return NotFound(new { success = false, message = "No employees found for this payroll period." });
            }

            int publishedCount = 0;
            if (_notificationService != null)
            {
                foreach (var emp in firstPage.Items)
                {
                    _ = _notificationService.QueueOutboxEventAsync(
                        "PAYSLIP_PUBLISHED",
                        "Payroll",
                        emp.PayrollRecordId.ToString(),
                        new Dictionary<string, object?>
                        {
                            ["EmployeeID"] = emp.EmployeeId,
                            ["EmployeeNumber"] = emp.EmployeeNumber,
                            ["EmployeeName"] = emp.EmployeeName,
                            ["PeriodName"] = emp.PeriodCode,
                            ["PayrollRecordID"] = emp.PayrollRecordId
                        },
                        $"PAYSLIP_PUBLISHED:{emp.PayrollRecordId}:{emp.EmployeeId}");
                    publishedCount++;
                }
            }

            LogAudit("PUBLISH_NOTIFICATIONS", "GP_PayrollPeriods", payrollPeriodId.ToString(),
                $"Published payslip notifications to {publishedCount} employees for period {payrollPeriodId}.", userId);

            return Ok(new { success = true, message = $"Successfully published payslip notifications for {publishedCount} employees.", count = publishedCount });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error publishing payslip notifications for Period {PeriodId}", payrollPeriodId);
            return StatusCode(500, new { success = false, message = "Failed to publish payslip notifications." });
        }
    }
}

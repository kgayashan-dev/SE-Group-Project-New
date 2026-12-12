using System.Data;
using System.Data.SqlClient;
using backend.HelperClasses;
using backend.Services.Reporting;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles reports API requests, validation, and responses.
public class ReportsController : ControllerBase
{
    private const int ACCESS_ID_REPORTS = 7002;

    private readonly IPayslipService _payslipService;
    private readonly IExcelReportService _excelReportService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;
    private readonly DBAccess _dba;
    private readonly ILogger<ReportsController> _logger;

    public ReportsController(
        IPayslipService payslipService,
        IExcelReportService excelReportService,
        IHttpContextAccessor httpContextAccessor,
        APIHelper apiHelper,
        DBAccess dba,
        ILogger<ReportsController> logger)
    {
        _payslipService = payslipService;
        _excelReportService = excelReportService;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
        _dba = dba;
        _logger = logger;
    }

    // Attempts try get authenticated user and reports whether it succeeds.
    private bool TryGetAuthenticatedUser(out string userId)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        return APIHelper.TryGetAuthenticatedUserId(httpCtx, out userId);
    }

    // Checks whether the report access meets the required conditions.
    private bool HasReportAccess()
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        return _apiHelper.AccessValidate(ACCESS_ID_REPORTS, httpCtx);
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

    [HttpGet("payroll-register")]
    // Exports the payroll register in the selected file format.
    public async Task<IActionResult> ExportPayrollRegister(
        [FromQuery] int payrollPeriodId,
        [FromQuery] int? departmentId,
        [FromQuery] int? employeeId)
    {
        if (!TryGetAuthenticatedUser(out var userId))
        {
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        }

        if (!HasReportAccess())
        {
            return StatusCode(403, new { success = false, message = "Access denied. Insufficient permissions for Payroll Reports (AccessID 7002)." });
        }

        if (payrollPeriodId <= 0)
        {
            return BadRequest(new { success = false, message = "Valid positive PayrollPeriodID is required." });
        }

        try
        {
            var model = await _payslipService.GetPayrollRegisterReportAsync(payrollPeriodId, departmentId, employeeId, userId);
            if (model == null)
            {
                return NotFound(new { success = false, message = "Payroll period not found." });
            }

            var excelBytes = _excelReportService.GeneratePayrollRegisterExcel(model);
            var fileName = FileNameSanitizer.Sanitize($"Payroll_Register_{model.Metadata.PeriodCode}.xlsx", "payroll_register.xlsx");

            LogAudit("EXPORT", "GP_PayrollPeriods", payrollPeriodId.ToString(),
                $"Exported payroll register Excel for period {model.Metadata.PeriodCode} ({model.Rows.Count} employees).", userId);

            return File(excelBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        }
        catch (SqlException ex)
        {
            if (ex.Number >= 59100 && ex.Number <= 59199)
            {
                return BadRequest(new { success = false, message = ex.Message, code = ex.Number });
            }

            _logger.LogError(ex, "SQL error in ExportPayrollRegister for Period {PeriodId}", payrollPeriodId);
            return StatusCode(500, new { success = false, message = "An error occurred while generating the payroll register report." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error generating payroll register Excel report for Period {PeriodId}", payrollPeriodId);
            return StatusCode(500, new { success = false, message = "Failed to export payroll register report." });
        }
    }
}

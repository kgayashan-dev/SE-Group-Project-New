using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using backend.HelperClasses;
using backend.Model;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles payroll processing API requests, validation, and responses.
public class PayrollProcessingController : ControllerBase
{
    private const int ACCESS_ID_PAYROLL_PROCESSING = 7001;

    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;
    private readonly ILogger<PayrollProcessingController> _logger;
    private readonly backend.Services.Notification.INotificationService? _notificationService;

    public PayrollProcessingController(
        DBAccess dba,
        IHttpContextAccessor httpContextAccessor,
        APIHelper apiHelper,
        ILogger<PayrollProcessingController> logger,
        backend.Services.Notification.INotificationService? notificationService = null)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
        _logger = logger;
        _notificationService = notificationService;
    }

    // Checks whether the access meets the required conditions.
    private IActionResult? ValidateAccess(out string userId)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out userId))
        {
            return StatusCode(401, new { success = false, message = "Authentication required. Please log in." });
        }

        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_PAYROLL_PROCESSING }, httpCtx))
        {
            return StatusCode(403, new { success = false, message = "Access Denied: You do not have permission to access Payroll Processing." });
        }

        return null;
    }

    private string ResolvePeriodName(int payrollPeriodId)
    {
        if (payrollPeriodId <= 0) return "Payroll Period";
        try
        {
            var dt = _dba.GetData(
                "SELECT TOP 1 [PeriodName] FROM [dbo].[GP_PayrollPeriods] WHERE [PayrollPeriodID] = @PayrollPeriodID;",
                new[] { new SqlParameter("@PayrollPeriodID", payrollPeriodId) });
            if (dt != null && dt.Rows.Count > 0)
            {
                var name = dt.Rows[0]["PeriodName"]?.ToString()?.Trim();
                if (!string.IsNullOrEmpty(name)) return name;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not resolve PeriodName for PayrollPeriodID {PeriodId}", payrollPeriodId);
        }
        return $"Period #{payrollPeriodId}";
    }

    private async Task QueuePayrollNotificationAsync(
        string eventCode,
        string relatedRecordId,
        Dictionary<string, object?> payload,
        string idempotencyKey)
    {
        if (_notificationService == null) return;
        try
        {
            await _notificationService.QueueOutboxEventAsync(
                eventCode,
                "Payroll",
                relatedRecordId,
                payload,
                idempotencyKey);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to queue payroll notification {EventCode} for record {RelatedRecordID}", eventCode, relatedRecordId);
        }
    }

    // Handles the sql exception workflow.
    private IActionResult HandleSqlException(SqlException ex, string operationName)
    {
        if (ex.Number >= 59000 && ex.Number <= 59099)
        {
            _logger.LogWarning("Business validation rejection in PayrollProcessingController.{Operation}: Code {Number}, Message: {Message}", operationName, ex.Number, ex.Message);
        }
        else
        {
            _logger.LogError(ex, "SQL error in PayrollProcessingController.{Operation}: Code {Number}, Message: {Message}", operationName, ex.Number, ex.Message);
        }

        switch (ex.Number)
        {
            case 59001:
                return BadRequest(new { success = false, message = "Valid positive PayrollPeriodID is required." });
            case 59002:
                return StatusCode(401, new { success = false, message = "User context is required." });
            case 59003:
                return NotFound(new { success = false, message = "Payroll period or record not found." });
            case 59004:
                return Conflict(new { success = false, message = "Payroll period is finalized and immutable. Processing is prohibited." });
            case 59005:
                return BadRequest(new { success = false, message = "Payroll period must be in OPEN, PROCESSING, or REVIEWED status to calculate payroll." });
            case 59006:
                return BadRequest(new { success = false, message = "Valid positive EmployeeID is required." });
            case 59007:
                return NotFound(new { success = false, message = "Payroll record not found." });
            case 59008:
                return BadRequest(new { success = false, message = "Employee does not have an active salary configuration with positive basic salary." });
            case 59009:
                return Conflict(new { success = false, message = "Payroll record is already finalized and cannot be recalculated." });
            case 59010:
                return BadRequest(new { success = false, message = ex.Message });
            case 59011:
                return BadRequest(new { success = false, message = ex.Message });
            case 59012:
                return BadRequest(new { success = false, message = ex.Message });
            case 59013:
                return BadRequest(new { success = false, message = "Scheduled working days could not be determined or calculated to zero." });
            case 59014:
                return BadRequest(new { success = false, message = "Employee has no active work-shift assignment covering this payroll period." });
            case 59015:
                return BadRequest(new { success = false, message = "No active organizational payroll settings or policy configured." });
            case 59016:
                return BadRequest(new { success = false, message = "Multiple active organizational payroll settings found. Exactly one active policy is required." });
            case 59017:
                return BadRequest(new { success = false, message = "Overtime salary component is missing, inactive, or not an earning component." });
            case 59018:
                return BadRequest(new { success = false, message = "Unpaid leave salary component is missing, inactive, or not a deduction component." });
            case 59019:
                return BadRequest(new { success = false, message = "Employee has overlapping or conflicting work-shift assignments in this period." });
            case 59020:
                return BadRequest(new { success = false, message = "Attendance approval is required, but unfinalized attendance records exist." });
            case 59021:
                return BadRequest(new { success = false, message = ex.Message });
            default:
                return StatusCode(500, new { success = false, message = "An internal database error occurred while processing payroll." });
        }
    }

    [HttpGet("GetProcessingPeriods")]
    // Returns the result produced by get processing periods.
    public IActionResult GetProcessingPeriods([FromQuery] string? status = null)
    {
        var authError = ValidateAccess(out _);
        if (authError != null) return authError;

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@Status", SqlDbType.NVarChar, 50)
                {
                    Value = string.IsNullOrWhiteSpace(status)
                        ? DBNull.Value
                        : (object)status.Trim()
                }
            };

            var dt = _dba.GetData("dbo.GetPayrollProcessingPeriods", pList);
            var list = dt != null ? APIHelper.ConvertAnonymousType(dt) : new List<System.Dynamic.ExpandoObject>();

            return Ok(new
            {
                success = true,
                message = "Payroll processing periods retrieved successfully.",
                data = list
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetProcessingPeriods));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in PayrollProcessingController.GetProcessingPeriods");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while retrieving processing periods." });
        }
    }

    [HttpGet("GetEligibleEmployees")]
    // Returns the result produced by get eligible employees.
    public IActionResult GetEligibleEmployees(
        [FromQuery] int payrollPeriodId,
        [FromQuery] int? departmentId = null,
        [FromQuery] int? employeeId = null,
        [FromQuery] string? searchTerm = null)
    {
        var authError = ValidateAccess(out _);
        if (authError != null) return authError;

        if (payrollPeriodId <= 0)
            return BadRequest(new { success = false, message = "Valid positive payrollPeriodId is required." });

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@PayrollPeriodID", payrollPeriodId),
                new SqlParameter("@DepartmentID", (object?)departmentId ?? DBNull.Value),
                new SqlParameter("@EmployeeID", (object?)employeeId ?? DBNull.Value),
                new SqlParameter("@SearchTerm", (object?)searchTerm ?? DBNull.Value)
            };

            var dt = _dba.GetData("dbo.GetPayrollEligibleEmployees", pList);
            var list = dt != null ? APIHelper.ConvertAnonymousType(dt) : new List<System.Dynamic.ExpandoObject>();

            return Ok(new
            {
                success = true,
                message = "Eligible employees retrieved successfully.",
                data = list
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetEligibleEmployees));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in PayrollProcessingController.GetEligibleEmployees");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while retrieving eligible employees." });
        }
    }

    [HttpPost("ValidateEmployee")]
    // Checks whether the employee meets the required conditions.
    public IActionResult ValidateEmployee([FromBody] ValidateEmployeePayrollRequest request)
    {
        var authError = ValidateAccess(out var bspUserId);
        if (authError != null) return authError;

        if (!ModelState.IsValid)
            return BadRequest(new { success = false, message = "Invalid request payload.", errors = ModelState });

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@PayrollPeriodID", request.PayrollPeriodID),
                new SqlParameter("@EmployeeID", request.EmployeeID),
                new SqlParameter("@BSPUserID", bspUserId)
            };

            var dt = _dba.GetData("dbo.ValidateEmployeePayroll", pList);
            var result = dt != null ? APIHelper.ConvertAnonymousType(dt) : null;
            var summary = result is IEnumerable<object> sList ? sList.FirstOrDefault() : result;

            return Ok(new
            {
                success = true,
                message = "Employee payroll validation completed.",
                data = summary
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(ValidateEmployee));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in PayrollProcessingController.ValidateEmployee");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while validating employee payroll." });
        }
    }

    [HttpPost("ProcessEmployee")]
    // Handles the employee workflow.
    public async Task<IActionResult> ProcessEmployee([FromBody] ProcessEmployeePayrollRequest request)
    {
        var authError = ValidateAccess(out var bspUserId);
        if (authError != null) return authError;

        if (!ModelState.IsValid)
            return BadRequest(new { success = false, message = "Invalid request payload.", errors = ModelState });

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@PayrollPeriodID", request.PayrollPeriodID),
                new SqlParameter("@EmployeeID", request.EmployeeID),
                new SqlParameter("@ScheduledWorkingDaysOverride", (object?)request.ScheduledWorkingDaysOverride ?? DBNull.Value),
                new SqlParameter("@BSPUserID", bspUserId)
            };

            var dt = _dba.GetData("dbo.ProcessEmployeePayroll", pList);
            var result = dt != null ? APIHelper.ConvertAnonymousType(dt) : null;
            var record = result is IEnumerable<object> rList ? rList.FirstOrDefault() : result;

            if (dt != null && dt.Rows.Count > 0)
            {
                var row = dt.Rows[0];
                var validationStatus = dt.Columns.Contains("ValidationStatus") ? row["ValidationStatus"]?.ToString() : null;
                if (string.Equals(validationStatus, "ERROR", StringComparison.OrdinalIgnoreCase))
                {
                    var empName = dt.Columns.Contains("EmployeeName") ? row["EmployeeName"]?.ToString() : $"Employee #{request.EmployeeID}";
                    await QueuePayrollNotificationAsync(
                        "PAYROLL_CALCULATION_FAILED",
                        request.PayrollPeriodID.ToString(),
                        new Dictionary<string, object?>
                        {
                            ["PayrollPeriodID"] = request.PayrollPeriodID,
                            ["PeriodName"] = ResolvePeriodName(request.PayrollPeriodID),
                            ["EmployeeID"] = request.EmployeeID,
                            ["ErrorSummary"] = $"Validation errors blocked payroll calculation for {empName}."
                        },
                        $"PAYROLL_CALC_FAILED_EMP:{request.PayrollPeriodID}:{request.EmployeeID}:{DateTime.UtcNow:yyyyMMddHHmm}");
                }
            }

            return Ok(new
            {
                success = true,
                message = "Employee payroll processed successfully.",
                data = record
            });
        }
        catch (SqlException ex)
        {
            await QueuePayrollNotificationAsync(
                "PAYROLL_CALCULATION_FAILED",
                request.PayrollPeriodID.ToString(),
                new Dictionary<string, object?>
                {
                    ["PayrollPeriodID"] = request.PayrollPeriodID,
                    ["PeriodName"] = ResolvePeriodName(request.PayrollPeriodID),
                    ["EmployeeID"] = request.EmployeeID,
                    ["ErrorSummary"] = ex.Number >= 59000 && ex.Number <= 59099 ? ex.Message : "A database validation error prevented employee calculation."
                },
                $"PAYROLL_CALC_FAILED_EMP_ERR:{request.PayrollPeriodID}:{request.EmployeeID}:{DateTime.UtcNow:yyyyMMddHHmm}");
            return HandleSqlException(ex, nameof(ProcessEmployee));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in PayrollProcessingController.ProcessEmployee");
            await QueuePayrollNotificationAsync(
                "PAYROLL_CALCULATION_FAILED",
                request.PayrollPeriodID.ToString(),
                new Dictionary<string, object?>
                {
                    ["PayrollPeriodID"] = request.PayrollPeriodID,
                    ["PeriodName"] = ResolvePeriodName(request.PayrollPeriodID),
                    ["EmployeeID"] = request.EmployeeID,
                    ["ErrorSummary"] = "An unexpected server error occurred while calculating employee payroll."
                },
                $"PAYROLL_CALC_FAILED_EMP_EX:{request.PayrollPeriodID}:{request.EmployeeID}:{DateTime.UtcNow:yyyyMMddHHmm}");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while processing employee payroll." });
        }
    }

    [HttpGet("GetPreview")]
    // Returns the result produced by get payroll preview.
    public IActionResult GetPayrollPreview([FromQuery] int payrollPeriodId, [FromQuery] int? departmentId = null, [FromQuery] string? searchTerm = null, [FromQuery] string? readinessStatus = null, [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 10)
    {
        var authError = ValidateAccess(out _);
        if (authError != null) return authError;

        if (payrollPeriodId <= 0)
            return BadRequest(new { success = false, message = "Valid positive payrollPeriodId is required." });

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@PayrollPeriodID", payrollPeriodId),
                new SqlParameter("@DepartmentID", (object?)departmentId ?? DBNull.Value),
                new SqlParameter("@SearchTerm", (object?)searchTerm ?? DBNull.Value),
                new SqlParameter("@ReadinessStatus", (object?)readinessStatus ?? "ALL"),
                new SqlParameter("@PageNumber", pageNumber),
                new SqlParameter("@PageSize", pageSize)
            };

            var ds = _dba.GetDataSet("dbo.GetPayrollPreview", pList);
            if (ds == null || ds.Tables.Count < 2)
            {
                return StatusCode(500, new { success = false, message = "Failed to retrieve payroll preview data." });
            }

            var summaryTable = ds.Tables[0];
            var employeesTable = ds.Tables[1];

            var summaryRow = summaryTable.Rows.Count > 0 ? summaryTable.Rows[0] : null;

            var response = new PayrollPreviewResponse
            {
                PayrollPeriodID = payrollPeriodId,
                PeriodCode = summaryRow != null && summaryRow.Table.Columns.Contains("PeriodCode") ? summaryRow["PeriodCode"]?.ToString() ?? "" : "",
                PeriodName = summaryRow != null && summaryRow.Table.Columns.Contains("PeriodName") ? summaryRow["PeriodName"]?.ToString() ?? "" : "",
                StartDate = summaryRow != null && summaryRow.Table.Columns.Contains("StartDate") && summaryRow["StartDate"] != DBNull.Value ? Convert.ToDateTime(summaryRow["StartDate"]).ToString("yyyy-MM-dd") : "",
                EndDate = summaryRow != null && summaryRow.Table.Columns.Contains("EndDate") && summaryRow["EndDate"] != DBNull.Value ? Convert.ToDateTime(summaryRow["EndDate"]).ToString("yyyy-MM-dd") : "",
                KPIs = new PayrollPreviewKPIs
                {
                    TotalEligibleEmployees = summaryRow != null && summaryRow.Table.Columns.Contains("TotalEligibleEmployees") && summaryRow["TotalEligibleEmployees"] != DBNull.Value ? Convert.ToInt32(summaryRow["TotalEligibleEmployees"]) : 0,
                    ReadyCount = summaryRow != null && summaryRow.Table.Columns.Contains("ReadyCount") && summaryRow["ReadyCount"] != DBNull.Value ? Convert.ToInt32(summaryRow["ReadyCount"]) : 0,
                    BlockedCount = summaryRow != null && summaryRow.Table.Columns.Contains("BlockedCount") && summaryRow["BlockedCount"] != DBNull.Value ? Convert.ToInt32(summaryRow["BlockedCount"]) : 0,
                    TotalEstimatedGross = summaryRow != null && summaryRow.Table.Columns.Contains("EstimatedGrossSalary") && summaryRow["EstimatedGrossSalary"] != DBNull.Value ? Convert.ToDecimal(summaryRow["EstimatedGrossSalary"]) : 0m,
                    TotalEstimatedDeductions = summaryRow != null && summaryRow.Table.Columns.Contains("EstimatedUnpaidLeaveDeduction") && summaryRow["EstimatedUnpaidLeaveDeduction"] != DBNull.Value ? Convert.ToDecimal(summaryRow["EstimatedUnpaidLeaveDeduction"]) : 0m,
                    TotalEstimatedNet = summaryRow != null && summaryRow.Table.Columns.Contains("EstimatedNetSalary") && summaryRow["EstimatedNetSalary"] != DBNull.Value ? Convert.ToDecimal(summaryRow["EstimatedNetSalary"]) : 0m,
                    TotalEstimatedEmployerCost = summaryRow != null && summaryRow.Table.Columns.Contains("EstimatedEmployerCost") && summaryRow["EstimatedEmployerCost"] != DBNull.Value ? Convert.ToDecimal(summaryRow["EstimatedEmployerCost"]) : 0m,
                    TotalEstimatedOvertimeMinutes = 0,
                    TotalEstimatedOvertimeAmount = summaryRow != null && summaryRow.Table.Columns.Contains("EstimatedOvertimeAmount") && summaryRow["EstimatedOvertimeAmount"] != DBNull.Value ? Convert.ToDecimal(summaryRow["EstimatedOvertimeAmount"]) : 0m,
                    TotalEstimatedUnpaidLeaveDeduction = summaryRow != null && summaryRow.Table.Columns.Contains("EstimatedUnpaidLeaveDeduction") && summaryRow["EstimatedUnpaidLeaveDeduction"] != DBNull.Value ? Convert.ToDecimal(summaryRow["EstimatedUnpaidLeaveDeduction"]) : 0m
                },
                TotalCount = 0,
                PageNumber = pageNumber,
                PageSize = pageSize,
                Employees = new List<PayrollPreviewEmployeeItem>()
            };

            foreach (DataRow row in employeesTable.Rows)
            {
                if (response.TotalCount == 0 && row.Table.Columns.Contains("TotalCount") && row["TotalCount"] != DBNull.Value)
                {
                    response.TotalCount = Convert.ToInt32(row["TotalCount"]);
                }

                response.Employees.Add(new PayrollPreviewEmployeeItem
                {
                    EmployeeID = Convert.ToInt32(row["EmployeeID"]),
                    EmployeeNumber = row["EmployeeNumber"]?.ToString() ?? "",
                    FullName = row["FullName"]?.ToString() ?? "",
                    DepartmentName = row["DepartmentName"] != DBNull.Value ? row["DepartmentName"]?.ToString() : null,
                    DesignationName = row["DesignationName"] != DBNull.Value ? row["DesignationName"]?.ToString() : null,
                    BasicSalary = row["BasicSalary"] != DBNull.Value ? Convert.ToDecimal(row["BasicSalary"]) : 0m,
                    ScheduledWorkingDays = row["ScheduledWorkingDays"] != DBNull.Value ? Convert.ToDecimal(row["ScheduledWorkingDays"]) : 0m,
                    WorkedDays = row["WorkedDays"] != DBNull.Value ? Convert.ToDecimal(row["WorkedDays"]) : 0m,
                    OvertimeMinutes = row["OvertimeMinutes"] != DBNull.Value ? Convert.ToInt32(row["OvertimeMinutes"]) : 0,
                    EstimatedOvertimeAmount = row["EstimatedOvertimeAmount"] != DBNull.Value ? Convert.ToDecimal(row["EstimatedOvertimeAmount"]) : 0m,
                    EstimatedGrossSalary = row["EstimatedGrossSalary"] != DBNull.Value ? Convert.ToDecimal(row["EstimatedGrossSalary"]) : 0m,
                    EstimatedDeductions = row["EstimatedDeductions"] != DBNull.Value ? Convert.ToDecimal(row["EstimatedDeductions"]) : 0m,
                    EstimatedNetSalary = row["EstimatedNetSalary"] != DBNull.Value ? Convert.ToDecimal(row["EstimatedNetSalary"]) : 0m,
                    EstimatedEmployerCost = row["EstimatedEmployerCost"] != DBNull.Value ? Convert.ToDecimal(row["EstimatedEmployerCost"]) : 0m,
                    EstimatedUnpaidLeaveDeduction = row["EstimatedUnpaidLeaveDeduction"] != DBNull.Value ? Convert.ToDecimal(row["EstimatedUnpaidLeaveDeduction"]) : 0m,
                    ReadinessStatus = row["ReadinessStatus"]?.ToString() ?? "READY",
                    BlockingReason = row["BlockingReason"] != DBNull.Value ? row["BlockingReason"]?.ToString() : null
                });
            }

            return Ok(new
            {
                success = true,
                message = "Payroll preview retrieved successfully.",
                data = response
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetPayrollPreview));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in PayrollProcessingController.GetPayrollPreview");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while retrieving payroll preview." });
        }
    }

    [HttpPost("ProcessBatch")]
    // Handles the batch workflow.
    public async Task<IActionResult> ProcessBatch([FromBody] ProcessPayrollBatchRequest request)
    {
        var authError = ValidateAccess(out var bspUserId);
        if (authError != null) return authError;

        if (!ModelState.IsValid)
            return BadRequest(new { success = false, message = "Invalid request payload.", errors = ModelState });

        string? employeeIds = request.EmployeeIDs;
        if (request.EmployeeIdList != null && request.EmployeeIdList.Count > 0)
        {
            employeeIds = string.Join(",", request.EmployeeIdList);
        }

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@PayrollPeriodID", request.PayrollPeriodID),
                new SqlParameter("@EmployeeIDs", (object?)employeeIds ?? DBNull.Value),
                new SqlParameter("@DepartmentID", (object?)request.DepartmentID ?? DBNull.Value),
                new SqlParameter("@BSPUserID", bspUserId),
                new SqlParameter("@ProcessReadyOnly", SqlDbType.Bit) { Value = request.ProcessReadyOnly }
            };

            var dt = _dba.GetData("dbo.ProcessPayrollBatch", pList);
            var result = dt != null ? APIHelper.ConvertAnonymousType(dt) : null;
            var summary = result is IEnumerable<object> sList ? sList.FirstOrDefault() : result;

            int successCount = 0;
            int failureCount = 0;
            if (dt != null && dt.Rows.Count > 0)
            {
                var row = dt.Rows[0];
                if (dt.Columns.Contains("SuccessCount") && row["SuccessCount"] != DBNull.Value)
                    successCount = Convert.ToInt32(row["SuccessCount"]);
                if (dt.Columns.Contains("FailureCount") && row["FailureCount"] != DBNull.Value)
                    failureCount = Convert.ToInt32(row["FailureCount"]);
            }

            var periodName = ResolvePeriodName(request.PayrollPeriodID);

            if (successCount > 0)
            {
                await QueuePayrollNotificationAsync(
                    "PAYROLL_CALCULATED",
                    request.PayrollPeriodID.ToString(),
                    new Dictionary<string, object?>
                    {
                        ["PayrollPeriodID"] = request.PayrollPeriodID,
                        ["PeriodName"] = periodName,
                        ["EmployeeCount"] = successCount
                    },
                    $"PAYROLL_CALCULATED:{request.PayrollPeriodID}:{bspUserId}:{DateTime.UtcNow:yyyyMMddHHmm}");
            }

            if (failureCount > 0)
            {
                await QueuePayrollNotificationAsync(
                    "PAYROLL_CALCULATION_FAILED",
                    request.PayrollPeriodID.ToString(),
                    new Dictionary<string, object?>
                    {
                        ["PayrollPeriodID"] = request.PayrollPeriodID,
                        ["PeriodName"] = periodName,
                        ["FailureCount"] = failureCount,
                        ["ErrorSummary"] = $"{failureCount} employee(s) failed or were blocked during batch calculation."
                    },
                    $"PAYROLL_CALC_FAILED_BATCH:{request.PayrollPeriodID}:{bspUserId}:{DateTime.UtcNow:yyyyMMddHHmm}");
            }

            return Ok(new
            {
                success = true,
                message = "Payroll batch calculation executed successfully.",
                data = summary
            });
        }
        catch (SqlException ex)
        {
            await QueuePayrollNotificationAsync(
                "PAYROLL_CALCULATION_FAILED",
                request.PayrollPeriodID.ToString(),
                new Dictionary<string, object?>
                {
                    ["PayrollPeriodID"] = request.PayrollPeriodID,
                    ["PeriodName"] = ResolvePeriodName(request.PayrollPeriodID),
                    ["ErrorSummary"] = ex.Number >= 59000 && ex.Number <= 59099 ? ex.Message : "A database error prevented batch calculation."
                },
                $"PAYROLL_CALC_FAILED_BATCH_ERR:{request.PayrollPeriodID}:{bspUserId}:{DateTime.UtcNow:yyyyMMddHHmm}");
            return HandleSqlException(ex, nameof(ProcessBatch));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in PayrollProcessingController.ProcessBatch");
            await QueuePayrollNotificationAsync(
                "PAYROLL_CALCULATION_FAILED",
                request.PayrollPeriodID.ToString(),
                new Dictionary<string, object?>
                {
                    ["PayrollPeriodID"] = request.PayrollPeriodID,
                    ["PeriodName"] = ResolvePeriodName(request.PayrollPeriodID),
                    ["ErrorSummary"] = "An unexpected server error occurred while executing payroll batch."
                },
                $"PAYROLL_CALC_FAILED_BATCH_EX:{request.PayrollPeriodID}:{bspUserId}:{DateTime.UtcNow:yyyyMMddHHmm}");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while executing payroll batch." });
        }
    }

    [HttpGet("GetSummary")]
    // Returns the result produced by get summary.
    public IActionResult GetSummary([FromQuery] int payrollPeriodId)
    {
        var authError = ValidateAccess(out _);
        if (authError != null) return authError;

        if (payrollPeriodId <= 0)
            return BadRequest(new { success = false, message = "Valid positive payrollPeriodId is required." });

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@PayrollPeriodID", payrollPeriodId)
            };

            var dt = _dba.GetData("dbo.GetPayrollProcessingSummary", pList);
            var result = dt != null ? APIHelper.ConvertAnonymousType(dt) : null;
            var summary = result is IEnumerable<object> sList ? sList.FirstOrDefault() : result;

            return Ok(new
            {
                success = true,
                message = "Payroll processing summary retrieved successfully.",
                data = summary
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetSummary));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in PayrollProcessingController.GetSummary");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while retrieving processing summary." });
        }
    }

    [HttpGet("GetResults")]
    // Returns the result produced by get results.
    public IActionResult GetResults(
        [FromQuery] int payrollPeriodId,
        [FromQuery] int? departmentId = null,
        [FromQuery] string? status = null,
        [FromQuery] string? validationFilter = null,
        [FromQuery] string? searchTerm = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 50)
    {
        var authError = ValidateAccess(out _);
        if (authError != null) return authError;

        if (payrollPeriodId <= 0)
            return BadRequest(new { success = false, message = "Valid positive payrollPeriodId is required." });

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@PayrollPeriodID", payrollPeriodId),
                new SqlParameter("@DepartmentID", (object?)departmentId ?? DBNull.Value),
                new SqlParameter("@Status", (object?)status ?? DBNull.Value),
                new SqlParameter("@ValidationFilter", (object?)validationFilter ?? DBNull.Value),
                new SqlParameter("@SearchTerm", (object?)searchTerm ?? DBNull.Value),
                new SqlParameter("@PageNumber", pageNumber),
                new SqlParameter("@PageSize", pageSize)
            };

            var dt = _dba.GetData("dbo.GetPayrollProcessingResults", pList);
            var list = dt != null ? APIHelper.ConvertAnonymousType(dt) : new List<System.Dynamic.ExpandoObject>();

            int totalRecords = 0;
            if (dt != null && dt.Rows.Count > 0 && dt.Columns.Contains("TotalRecords"))
            {
                totalRecords = Convert.ToInt32(dt.Rows[0]["TotalRecords"]);
            }

            return Ok(new
            {
                success = true,
                message = "Payroll processing results retrieved successfully.",
                data = list,
                totalRecords,
                pageNumber,
                pageSize
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetResults));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in PayrollProcessingController.GetResults");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while retrieving results." });
        }
    }

    [HttpGet("GetRecordDetails")]
    // Returns the result produced by get record details.
    public IActionResult GetRecordDetails(
        [FromQuery] long? payrollRecordId = null,
        [FromQuery] int? payrollPeriodId = null,
        [FromQuery] int? employeeId = null)
    {
        var authError = ValidateAccess(out _);
        if (authError != null) return authError;

        if (payrollRecordId == null && (payrollPeriodId == null || employeeId == null))
            return BadRequest(new { success = false, message = "Either payrollRecordId or both payrollPeriodId and employeeId must be specified." });

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@PayrollRecordID", (object?)payrollRecordId ?? DBNull.Value),
                new SqlParameter("@PayrollPeriodID", (object?)payrollPeriodId ?? DBNull.Value),
                new SqlParameter("@EmployeeID", (object?)employeeId ?? DBNull.Value)
            };

            var ds = _dba.GetDataSet("dbo.GetPayrollRecordDetails", pList);
            var headerTable = ds?.Tables.Count > 0 ? ds.Tables[0] : null;
            var itemsTable = ds?.Tables.Count > 1 ? ds.Tables[1] : null;
            var validationTable = ds?.Tables.Count > 2 ? ds.Tables[2] : null;

            var headerList = headerTable != null ? APIHelper.ConvertAnonymousType(headerTable) : null;
            var header = headerList is IEnumerable<object> hList ? hList.FirstOrDefault() : headerList;
            var items = itemsTable != null ? APIHelper.ConvertAnonymousType(itemsTable) : new List<System.Dynamic.ExpandoObject>();
            var validations = validationTable != null ? APIHelper.ConvertAnonymousType(validationTable) : new List<System.Dynamic.ExpandoObject>();

            return Ok(new
            {
                success = true,
                message = "Payroll record details retrieved successfully.",
                data = new
                {
                    header,
                    items,
                    validations
                }
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetRecordDetails));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in PayrollProcessingController.GetRecordDetails");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while retrieving record details." });
        }
    }

    [HttpGet("GetEpfEtfReport")]
    // Returns period-level and employee-level Sri Lankan EPF/ETF contribution reconciliation data.
    public IActionResult GetEpfEtfReport([FromQuery] int payrollPeriodId, [FromQuery] int? departmentId = null)
    {
        var authError = ValidateAccess(out _);
        if (authError != null) return authError;

        if (payrollPeriodId <= 0)
            return BadRequest(new { success = false, message = "Valid positive payrollPeriodId is required." });

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@PayrollPeriodID", payrollPeriodId),
                new SqlParameter("@DepartmentID", (object?)departmentId ?? DBNull.Value)
            };

            var ds = _dba.GetDataSet("dbo.GetEpfEtfContributionReport", pList);
            var summaryTable = ds?.Tables.Count > 0 ? ds.Tables[0] : null;
            var rowsTable = ds?.Tables.Count > 1 ? ds.Tables[1] : null;

            var summaryList = summaryTable != null ? APIHelper.ConvertAnonymousType(summaryTable) : null;
            var summary = summaryList is IEnumerable<object> sList ? sList.FirstOrDefault() : summaryList;
            var rows = rowsTable != null ? APIHelper.ConvertAnonymousType(rowsTable) : new List<System.Dynamic.ExpandoObject>();

            return Ok(new
            {
                success = true,
                message = "EPF & ETF contribution reconciliation report retrieved successfully.",
                data = new
                {
                    summary,
                    rows
                }
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetEpfEtfReport));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in PayrollProcessingController.GetEpfEtfReport");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while retrieving the EPF/ETF contribution report." });
        }
    }

    [HttpGet("ExportEpfEtfExcel")]
    // Exports the Sri Lankan EPF & ETF contribution reconciliation report as an Excel (.xlsx) workbook.
    public IActionResult ExportEpfEtfExcel([FromQuery] int payrollPeriodId, [FromQuery] int? departmentId = null)
    {
        var authError = ValidateAccess(out _);
        if (authError != null) return authError;

        if (payrollPeriodId <= 0)
            return BadRequest(new { success = false, message = "Valid positive payrollPeriodId is required." });

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@PayrollPeriodID", payrollPeriodId),
                new SqlParameter("@DepartmentID", (object?)departmentId ?? DBNull.Value)
            };

            var ds = _dba.GetDataSet("dbo.GetEpfEtfContributionReport", pList);
            var summaryTable = ds?.Tables.Count > 0 ? ds.Tables[0] : null;
            var rowsTable = ds?.Tables.Count > 1 ? ds.Tables[1] : null;

            string periodCode = payrollPeriodId.ToString();
            string periodName = $"Period {payrollPeriodId}";
            if (summaryTable != null && summaryTable.Rows.Count > 0)
            {
                periodCode = summaryTable.Rows[0]["PeriodCode"]?.ToString() ?? periodCode;
                periodName = summaryTable.Rows[0]["PeriodName"]?.ToString() ?? periodName;
            }

            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("EPF_ETF_Reconciliation");

            ws.Cell(1, 1).Value = $"EPF & ETF Contribution Reconciliation Report — {periodName} ({periodCode})";
            ws.Cell(1, 1).Style.Font.Bold = true;
            ws.Cell(1, 1).Style.Font.FontSize = 13;
            ws.Range(1, 1, 1, 13).Merge();

            var headers = new[]
            {
                "Employee No", "Employee Name", "EPF No", "ETF No", "Department",
                "EPF Base (LKR)", "Employee EPF 8% (LKR)", "Employer EPF 12% (LKR)",
                "Total EPF 20% (LKR)", "ETF Base (LKR)", "Employer ETF 3% (LKR)",
                "Total Remittance (LKR)", "Status"
            };

            for (int c = 0; c < headers.Length; c++)
            {
                var cell = ws.Cell(3, c + 1);
                cell.Value = headers[c];
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F5F9");
                cell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
            }

            int rowIdx = 4;
            decimal sumEpfBase = 0m, sumEmpEpf = 0m, sumEmprEpf = 0m, sumTotEpf = 0m, sumEtfBase = 0m, sumEmprEtf = 0m, sumRemit = 0m;

            if (rowsTable != null)
            {
                foreach (DataRow dr in rowsTable.Rows)
                {
                    decimal epfBase = dr["EpfQualifyingEarnings"] == DBNull.Value ? 0m : Convert.ToDecimal(dr["EpfQualifyingEarnings"]);
                    decimal empEpf = dr["EmployeeEpfAmount"] == DBNull.Value ? 0m : Convert.ToDecimal(dr["EmployeeEpfAmount"]);
                    decimal emprEpf = dr["EmployerEpfAmount"] == DBNull.Value ? 0m : Convert.ToDecimal(dr["EmployerEpfAmount"]);
                    decimal totEpf = dr["TotalEpfAmount"] == DBNull.Value ? 0m : Convert.ToDecimal(dr["TotalEpfAmount"]);
                    decimal etfBase = dr["EtfQualifyingEarnings"] == DBNull.Value ? 0m : Convert.ToDecimal(dr["EtfQualifyingEarnings"]);
                    decimal emprEtf = dr["EmployerEtfAmount"] == DBNull.Value ? 0m : Convert.ToDecimal(dr["EmployerEtfAmount"]);
                    decimal remit = dr["TotalStatutoryRemittance"] == DBNull.Value ? 0m : Convert.ToDecimal(dr["TotalStatutoryRemittance"]);

                    sumEpfBase += epfBase;
                    sumEmpEpf += empEpf;
                    sumEmprEpf += emprEpf;
                    sumTotEpf += totEpf;
                    sumEtfBase += etfBase;
                    sumEmprEtf += emprEtf;
                    sumRemit += remit;

                    ws.Cell(rowIdx, 1).Value = dr["EmployeeNumber"]?.ToString() ?? "";
                    ws.Cell(rowIdx, 2).Value = dr["EmployeeName"]?.ToString() ?? "";
                    ws.Cell(rowIdx, 3).Value = dr["EPFNumber"]?.ToString() ?? "";
                    ws.Cell(rowIdx, 4).Value = dr["ETFNumber"]?.ToString() ?? "";
                    ws.Cell(rowIdx, 5).Value = dr["DepartmentName"]?.ToString() ?? "";
                    ws.Cell(rowIdx, 6).Value = epfBase;
                    ws.Cell(rowIdx, 7).Value = empEpf;
                    ws.Cell(rowIdx, 8).Value = emprEpf;
                    ws.Cell(rowIdx, 9).Value = totEpf;
                    ws.Cell(rowIdx, 10).Value = etfBase;
                    ws.Cell(rowIdx, 11).Value = emprEtf;
                    ws.Cell(rowIdx, 12).Value = remit;
                    ws.Cell(rowIdx, 13).Value = dr["PayrollStatus"]?.ToString() ?? "";

                    ws.Range(rowIdx, 6, rowIdx, 12).Style.NumberFormat.Format = "#,##0.00";
                    rowIdx++;
                }
            }

            // Totals Row
            ws.Cell(rowIdx, 1).Value = "TOTAL";
            ws.Cell(rowIdx, 6).Value = sumEpfBase;
            ws.Cell(rowIdx, 7).Value = sumEmpEpf;
            ws.Cell(rowIdx, 8).Value = sumEmprEpf;
            ws.Cell(rowIdx, 9).Value = sumTotEpf;
            ws.Cell(rowIdx, 10).Value = sumEtfBase;
            ws.Cell(rowIdx, 11).Value = sumEmprEtf;
            ws.Cell(rowIdx, 12).Value = sumRemit;
            ws.Range(rowIdx, 1, rowIdx, 13).Style.Font.Bold = true;
            ws.Range(rowIdx, 1, rowIdx, 13).Style.Fill.BackgroundColor = XLColor.FromHtml("#EFF6FF");
            ws.Range(rowIdx, 6, rowIdx, 12).Style.NumberFormat.Format = "#,##0.00";

            ws.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            wb.SaveAs(stream);
            var safeCode = FileNameSanitizer.Sanitize($"EPF_ETF_Reconciliation_{periodCode}.xlsx");
            return File(
                stream.ToArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                safeCode
            );
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(ExportEpfEtfExcel));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in PayrollProcessingController.ExportEpfEtfExcel");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while exporting the EPF/ETF Excel report." });
        }
    }

    [HttpPost("RecalculateRecord")]
    // Performs recalculate record for this feature.
    public async Task<IActionResult> RecalculateRecord([FromBody] RecalculatePayrollRecordRequest request)
    {
        var authError = ValidateAccess(out var bspUserId);
        if (authError != null) return authError;

        if (!ModelState.IsValid)
            return BadRequest(new { success = false, message = "Invalid request payload.", errors = ModelState });

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@PayrollRecordID", (object?)request.PayrollRecordID ?? DBNull.Value),
                new SqlParameter("@PayrollPeriodID", (object?)request.PayrollPeriodID ?? DBNull.Value),
                new SqlParameter("@EmployeeID", (object?)request.EmployeeID ?? DBNull.Value),
                new SqlParameter("@ScheduledWorkingDaysOverride", (object?)request.ScheduledWorkingDaysOverride ?? DBNull.Value),
                new SqlParameter("@BSPUserID", bspUserId)
            };

            var dt = _dba.GetData("dbo.RecalculateEmployeePayroll", pList);
            var result = dt != null ? APIHelper.ConvertAnonymousType(dt) : null;
            var record = result is IEnumerable<object> rList ? rList.FirstOrDefault() : result;

            if (dt != null && dt.Rows.Count > 0)
            {
                var row = dt.Rows[0];
                var validationStatus = dt.Columns.Contains("ValidationStatus") ? row["ValidationStatus"]?.ToString() : null;
                if (string.Equals(validationStatus, "ERROR", StringComparison.OrdinalIgnoreCase))
                {
                    var periodId = dt.Columns.Contains("PayrollPeriodID") && row["PayrollPeriodID"] != DBNull.Value
                        ? Convert.ToInt32(row["PayrollPeriodID"])
                        : (request.PayrollPeriodID ?? 0);
                    var empName = dt.Columns.Contains("EmployeeName") ? row["EmployeeName"]?.ToString() : "Employee";
                    await QueuePayrollNotificationAsync(
                        "PAYROLL_CALCULATION_FAILED",
                        periodId.ToString(),
                        new Dictionary<string, object?>
                        {
                            ["PayrollPeriodID"] = periodId,
                            ["PeriodName"] = ResolvePeriodName(periodId),
                            ["ErrorSummary"] = $"Recalculation produced validation errors for {empName}."
                        },
                        $"PAYROLL_CALC_FAILED_RECALC:{periodId}:{request.PayrollRecordID ?? 0}:{DateTime.UtcNow:yyyyMMddHHmm}");
                }
            }

            return Ok(new
            {
                success = true,
                message = "Payroll record recalculated successfully.",
                data = record
            });
        }
        catch (SqlException ex)
        {
            var periodId = request.PayrollPeriodID ?? 0;
            await QueuePayrollNotificationAsync(
                "PAYROLL_CALCULATION_FAILED",
                periodId.ToString(),
                new Dictionary<string, object?>
                {
                    ["PayrollPeriodID"] = periodId,
                    ["PeriodName"] = ResolvePeriodName(periodId),
                    ["ErrorSummary"] = ex.Number >= 59000 && ex.Number <= 59099 ? ex.Message : "A database validation error prevented recalculation."
                },
                $"PAYROLL_CALC_FAILED_RECALC_ERR:{periodId}:{request.PayrollRecordID ?? 0}:{DateTime.UtcNow:yyyyMMddHHmm}");
            return HandleSqlException(ex, nameof(RecalculateRecord));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in PayrollProcessingController.RecalculateRecord");
            var periodId = request.PayrollPeriodID ?? 0;
            await QueuePayrollNotificationAsync(
                "PAYROLL_CALCULATION_FAILED",
                periodId.ToString(),
                new Dictionary<string, object?>
                {
                    ["PayrollPeriodID"] = periodId,
                    ["PeriodName"] = ResolvePeriodName(periodId),
                    ["ErrorSummary"] = "An unexpected server error occurred while recalculating payroll record."
                },
                $"PAYROLL_CALC_FAILED_RECALC_EX:{periodId}:{request.PayrollRecordID ?? 0}:{DateTime.UtcNow:yyyyMMddHHmm}");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while recalculating record." });
        }
    }

    [HttpPost("FinalizeRecord")]
    // Performs finalize record for this feature.
    public async Task<IActionResult> FinalizeRecord([FromBody] FinalizePayrollRecordRequest request)
    {
        var authError = ValidateAccess(out var bspUserId);
        if (authError != null) return authError;

        if (!ModelState.IsValid)
            return BadRequest(new { success = false, message = "Invalid request payload.", errors = ModelState });

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@PayrollRecordID", (object?)request.PayrollRecordID ?? DBNull.Value),
                new SqlParameter("@PayrollPeriodID", (object?)request.PayrollPeriodID ?? DBNull.Value),
                new SqlParameter("@EmployeeID", (object?)request.EmployeeID ?? DBNull.Value),
                new SqlParameter("@BSPUserID", bspUserId)
            };

            var dt = _dba.GetData("dbo.FinalizeEmployeePayroll", pList);
            var result = dt != null ? APIHelper.ConvertAnonymousType(dt) : null;
            var record = result is IEnumerable<object> rList ? rList.FirstOrDefault() : result;

            if (dt != null && dt.Rows.Count > 0)
            {
                var row = dt.Rows[0];
                var recordId = dt.Columns.Contains("PayrollRecordID") && row["PayrollRecordID"] != DBNull.Value
                    ? Convert.ToInt64(row["PayrollRecordID"])
                    : (request.PayrollRecordID ?? 0);
                var periodId = dt.Columns.Contains("PayrollPeriodID") && row["PayrollPeriodID"] != DBNull.Value
                    ? Convert.ToInt32(row["PayrollPeriodID"])
                    : (request.PayrollPeriodID ?? 0);
                var empName = dt.Columns.Contains("EmployeeName") ? row["EmployeeName"]?.ToString() ?? "Employee" : "Employee";
                var empNumber = dt.Columns.Contains("EmployeeNumber") ? row["EmployeeNumber"]?.ToString() ?? "" : "";

                await QueuePayrollNotificationAsync(
                    "PAYROLL_RECORD_FINALIZED",
                    recordId.ToString(),
                    new Dictionary<string, object?>
                    {
                        ["PayrollPeriodID"] = periodId,
                        ["PayrollRecordID"] = recordId,
                        ["PeriodName"] = ResolvePeriodName(periodId),
                        ["EmployeeName"] = empName,
                        ["EmployeeNumber"] = empNumber
                    },
                    $"PAYROLL_RECORD_FINALIZED:{recordId}:{bspUserId}");
            }

            return Ok(new
            {
                success = true,
                message = "Payroll record finalized and locked successfully.",
                data = record
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(FinalizeRecord));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in PayrollProcessingController.FinalizeRecord");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while finalizing payroll record." });
        }
    }

    [HttpPost("FinalizePeriod")]
    // Performs finalize period for this feature.
    public async Task<IActionResult> FinalizePeriod([FromBody] FinalizePayrollPeriodRequest request)
    {
        var authError = ValidateAccess(out var bspUserId);
        if (authError != null) return authError;

        if (!ModelState.IsValid)
            return BadRequest(new { success = false, message = "Invalid request payload.", errors = ModelState });

        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.ValidateRecentAuthentication(httpCtx, 15, out var reauthErr))
        {
            return StatusCode(401, new { success = false, code = "REAUTHENTICATION_REQUIRED", message = reauthErr, reauthRequired = true });
        }
        var ipAddress = httpCtx?.Connection?.RemoteIpAddress?.ToString();

        try
        {
            var pList = new SqlParameter[]
            {
                new SqlParameter("@PayrollPeriodID", request.PayrollPeriodID),
                new SqlParameter("@BSPUserID", bspUserId),
                new SqlParameter("@IPAddress", (object?)ipAddress ?? DBNull.Value)
            };

            var dt = _dba.GetData("dbo.FinalizePayrollPeriod", pList);
            var result = dt != null ? APIHelper.ConvertAnonymousType(dt) : null;
            var summary = result is IEnumerable<object> sList ? sList.FirstOrDefault() : result;

            await QueuePayrollNotificationAsync(
                "PAYROLL_FINALIZED",
                request.PayrollPeriodID.ToString(),
                new Dictionary<string, object?>
                {
                    ["PayrollPeriodID"] = request.PayrollPeriodID,
                    ["PeriodName"] = ResolvePeriodName(request.PayrollPeriodID)
                },
                $"PAYROLL_FINALIZED:{request.PayrollPeriodID}:{bspUserId}");

            return Ok(new
            {
                success = true,
                message = "Payroll period and all associated records finalized and locked successfully.",
                data = summary
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(FinalizePeriod));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in PayrollProcessingController.FinalizePeriod");
            return StatusCode(500, new { success = false, message = "An unexpected error occurred while finalizing payroll period." });
        }
    }
}

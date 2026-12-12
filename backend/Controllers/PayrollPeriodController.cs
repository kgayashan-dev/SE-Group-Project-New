using System;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using backend.HelperClasses;
using backend.Model;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles payroll period API requests, validation, and responses.
public class PayrollPeriodController : ControllerBase
{
    private const int ACCESS_ID_PAYROLL_PERIODS = 7003;

    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;
    private readonly ILogger<PayrollPeriodController> _logger;

    public PayrollPeriodController(
        DBAccess dba,
        IHttpContextAccessor httpContextAccessor,
        APIHelper apiHelper,
        ILogger<PayrollPeriodController> logger)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
        _logger = logger;
    }

    // Handles the sql exception workflow.
    private IActionResult HandleSqlException(SqlException ex, string operationName)
    {
        if (ex.Number >= 58000 && ex.Number <= 58099)
        {
            _logger.LogWarning("Business validation rejection in PayrollPeriodController.{Operation}: Code {Number}, Message: {Message}", operationName, ex.Number, ex.Message);
        }
        else
        {
            _logger.LogError(ex, "SQL error in PayrollPeriodController.{Operation}: Code {Number}, Message: {Message}", operationName, ex.Number, ex.Message);
        }

        switch (ex.Number)
        {
            case 58001:
                return BadRequest(new { message = "Invalid Action specified. Must be 'I' (Insert) or 'U' (Update)." });
            case 58002:
                return BadRequest(new { message = "User context is required." });
            case 58003:
                return BadRequest(new { message = "Period code is required." });
            case 58004:
                return BadRequest(new { message = "Period name is required." });
            case 58005:
                return BadRequest(new { message = "Valid Payroll Year between 2000 and 2100 is required." });
            case 58006:
                return BadRequest(new { message = "Valid Payroll Month between 1 and 12 is required." });
            case 58007:
                return BadRequest(new { message = "StartDate is required." });
            case 58008:
                return BadRequest(new { message = "EndDate is required." });
            case 58009:
                return BadRequest(new { message = "StartDate must be earlier than or equal to EndDate." });
            case 58010:
                return BadRequest(new { message = "PaymentDate must not be earlier than EndDate." });
            case 58011:
                return Conflict(new { message = "A payroll period with this Period Code already exists." });
            case 58012:
                return Conflict(new { message = "A payroll period already exists for the specified Year and Month." });
            case 58013:
                return Conflict(new { message = "The specified date range overlaps with an existing active payroll period." });
            case 58014:
                return NotFound(new { message = "Payroll period record not found." });
            case 58015:
                return BadRequest(new { message = "Cannot edit a finalized payroll period. Finalized periods are immutable." });
            case 58016:
                return BadRequest(new { message = "Cannot edit a payroll period that is currently in PROCESSING or REVIEWED status." });
            case 58017:
                return BadRequest(new { message = "Date boundaries (StartDate and EndDate) cannot be changed on an OPEN payroll period." });
            case 58018:
                return BadRequest(new { message = "Invalid target Status specified. Permitted states: DRAFT, OPEN, PROCESSING, REVIEWED, FINALIZED." });
            case 58019:
                return BadRequest(new { message = "Cannot open an inactive payroll period. Please activate the period first." });
            case 58020:
                return BadRequest(new { message = "Finalized payroll periods are immutable and cannot be transitioned or modified." });
            case 58021:
                return BadRequest(new { message = ex.Message });
            case 58022:
                return BadRequest(new { message = "Finalized payroll periods cannot be deactivated." });
            case 58023:
                return BadRequest(new { message = "Only DRAFT payroll periods can be activated or deactivated." });
            case 58024:
                return BadRequest(new { message = "Active status flag (IsActive) is required." });
            default:
                return StatusCode(500, new { message = "An unexpected error occurred while processing the payroll period request." });
        }
    }

    // Handles the generic exception workflow.
    private IActionResult HandleGenericException(Exception ex, string operationName)
    {
        _logger.LogError(ex, "Unexpected error in PayrollPeriodController.{Operation}: {Message}", operationName, ex.Message);
        return StatusCode(500, new { message = "An unexpected error occurred while processing the payroll period request." });
    }

    // Attempts try parse date and reports whether it succeeds.
    private static bool TryParseDate(string? dateString, out DateTime date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(dateString))
            return false;

        var formats = new[] { "yyyy-MM-dd", "yyyy/MM/dd", "dd/MM/yyyy", "MM/dd/yyyy" };
        return DateTime.TryParseExact(dateString.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date) ||
               DateTime.TryParse(dateString.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    /// <summary>
    /// GET/POST api/PayrollPeriod/GetPayrollPeriodList
    /// Retrieves filtered payroll periods.
    /// AccessID: 7003 (Payroll Period Management)
    /// </summary>
    [HttpGet("GetPayrollPeriodList")]
    [HttpPost("GetPayrollPeriodList")]
    public IActionResult GetPayrollPeriodList(
        [FromQuery] string? searchText = null,
        [FromQuery] int? payrollYear = null,
        [FromQuery] int? payrollMonth = null,
        [FromQuery] string? statusFilter = null,
        [FromQuery] string? activeFilter = null,
        [FromBody] PayrollPeriodListFilterRequest? filterBody = null)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_PAYROLL_PERIODS }, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Payroll Period Management." });try
        {
            var effectiveSearch = !string.IsNullOrWhiteSpace(searchText) ? searchText : filterBody?.SearchText;
            var effectiveYear = payrollYear ?? filterBody?.PayrollYear;
            var effectiveMonth = payrollMonth ?? filterBody?.PayrollMonth;
            var effectiveStatus = !string.IsNullOrWhiteSpace(statusFilter) ? statusFilter : filterBody?.StatusFilter ?? "ALL";
            var effectiveActive = !string.IsNullOrWhiteSpace(activeFilter) ? activeFilter : filterBody?.ActiveFilter ?? "ALL";

            var sp = "[dbo].[GetPayrollPeriodList]";
            var parameters = new[]
            {
                new SqlParameter("@SearchText", SqlDbType.NVarChar, 100)
                    { Value = string.IsNullOrWhiteSpace(effectiveSearch) ? DBNull.Value : (object)effectiveSearch.Trim() },
                new SqlParameter("@PayrollYear", SqlDbType.Int)
                    { Value = effectiveYear.HasValue ? (object)effectiveYear.Value : DBNull.Value },
                new SqlParameter("@PayrollMonth", SqlDbType.Int)
                    { Value = effectiveMonth.HasValue ? (object)effectiveMonth.Value : DBNull.Value },
                new SqlParameter("@StatusFilter", SqlDbType.VarChar, 30)
                    { Value = string.IsNullOrWhiteSpace(effectiveStatus) ? "ALL" : (object)effectiveStatus.Trim().ToUpperInvariant() },
                new SqlParameter("@ActiveFilter", SqlDbType.VarChar, 10)
                    { Value = string.IsNullOrWhiteSpace(effectiveActive) ? "ALL" : (object)effectiveActive.Trim().ToUpperInvariant() }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            return Ok(new { success = true, data = result });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "GetPayrollPeriodList");
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, "GetPayrollPeriodList");
        }
    }

    /// <summary>
    /// GET api/PayrollPeriod/GetPayrollPeriodById
    /// Retrieves single payroll period by ID.
    /// AccessID: 7003 (Payroll Period Management)
    /// </summary>
    [HttpGet("GetPayrollPeriodById")]
    public IActionResult GetPayrollPeriodById([FromQuery] int payrollPeriodId)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_PAYROLL_PERIODS }, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Payroll Period Management." });if (payrollPeriodId <= 0)
            return BadRequest(new { message = "Valid positive payrollPeriodId is required." });

        try
        {
            var sp = "[dbo].[GetPayrollPeriodById]";
            var parameters = new[]
            {
                new SqlParameter("@PayrollPeriodID", SqlDbType.Int) { Value = payrollPeriodId }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt == null || dt.Rows.Count == 0)
                return NotFound(new { message = "Payroll period not found." });

            var result = APIHelper.ConvertAnonymousType(dt);
            return Ok(new { success = true, data = result });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "GetPayrollPeriodById");
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, "GetPayrollPeriodById");
        }
    }

    /// <summary>
    /// POST api/PayrollPeriod/SavePayrollPeriod
    /// Inserts or updates payroll period.
    /// AccessID: 7003 (Payroll Period Management)
    /// </summary>
    [HttpPost("SavePayrollPeriod")]
    public IActionResult SavePayrollPeriod([FromBody] PayrollPeriodSaveRequest request)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_PAYROLL_PERIODS }, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Payroll Period Management." });if (!ModelState.IsValid)
            return BadRequest(ModelState);

        var sessionUserId = APIHelper.GetActingUserId(httpCtx);
        if (string.IsNullOrWhiteSpace(sessionUserId))
            return Unauthorized(new { message = "User session expired or invalid." });

        var ipAddress = httpCtx.Connection.RemoteIpAddress?.ToString();

        try
        {
            var action = request.Action.ToUpperInvariant();
            if (action == "U" && (!request.PayrollPeriodID.HasValue || request.PayrollPeriodID.Value <= 0))
            {
                return BadRequest(new { message = "Valid PayrollPeriodID is required when updating." });
            }

            if (!TryParseDate(request.StartDate, out var startDate))
                return BadRequest(new { message = "Invalid StartDate format. Please use YYYY-MM-DD." });

            if (!TryParseDate(request.EndDate, out var endDate))
                return BadRequest(new { message = "Invalid EndDate format. Please use YYYY-MM-DD." });

            if (startDate > endDate)
                return BadRequest(new { message = "StartDate must be earlier than or equal to EndDate." });

            DateTime? paymentDate = null;
            if (!string.IsNullOrWhiteSpace(request.PaymentDate))
            {
                if (!TryParseDate(request.PaymentDate, out var pDate))
                    return BadRequest(new { message = "Invalid PaymentDate format. Please use YYYY-MM-DD." });

                if (pDate < endDate)
                    return BadRequest(new { message = "PaymentDate must not be earlier than EndDate." });

                paymentDate = pDate.Date;
            }

            var sp = "[dbo].[InsertOrUpdatePayrollPeriod]";
            var parameters = new[]
            {
                new SqlParameter("@Action", SqlDbType.Char, 1) { Value = action },
                new SqlParameter("@PayrollPeriodID", SqlDbType.Int)
                    { Value = action == "U" ? (object)request.PayrollPeriodID!.Value : DBNull.Value },
                new SqlParameter("@PeriodCode", SqlDbType.NVarChar, 50) { Value = request.PeriodCode.Trim().ToUpperInvariant() },
                new SqlParameter("@PeriodName", SqlDbType.NVarChar, 100) { Value = request.PeriodName.Trim() },
                new SqlParameter("@PayrollYear", SqlDbType.Int) { Value = request.PayrollYear },
                new SqlParameter("@PayrollMonth", SqlDbType.Int) { Value = request.PayrollMonth },
                new SqlParameter("@StartDate", SqlDbType.Date) { Value = startDate.Date },
                new SqlParameter("@EndDate", SqlDbType.Date) { Value = endDate.Date },
                new SqlParameter("@PaymentDate", SqlDbType.Date)
                    { Value = paymentDate.HasValue ? (object)paymentDate.Value : DBNull.Value },
                new SqlParameter("@Notes", SqlDbType.NVarChar, 500)
                    { Value = string.IsNullOrWhiteSpace(request.Notes) ? DBNull.Value : (object)request.Notes.Trim() },
                new SqlParameter("@IsActive", SqlDbType.Bit)
                    { Value = request.IsActive ?? true },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            return Ok(new
            {
                success = true,
                message = action == "I" ? "Payroll period created successfully." : "Payroll period updated successfully.",
                data = result
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "SavePayrollPeriod");
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, "SavePayrollPeriod");
        }
    }

    /// <summary>
    /// POST api/PayrollPeriod/ChangePayrollPeriodStatus
    /// Advances payroll period along the lifecycle: DRAFT -> OPEN -> PROCESSING -> REVIEWED -> FINALIZED.
    /// AccessID: 7003 (Payroll Period Management)
    /// </summary>
    [HttpPost("ChangePayrollPeriodStatus")]
    public IActionResult ChangePayrollPeriodStatus([FromBody] PayrollPeriodStatusChangeRequest request)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_PAYROLL_PERIODS }, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Payroll Period Management." });if (!ModelState.IsValid)
            return BadRequest(ModelState);

        var sessionUserId = APIHelper.GetActingUserId(httpCtx);
        if (string.IsNullOrWhiteSpace(sessionUserId))
            return Unauthorized(new { message = "User session expired or invalid." });

        var ipAddress = httpCtx.Connection.RemoteIpAddress?.ToString();

        try
        {
            var targetStatus = request.NewStatus.Trim().ToUpperInvariant();

            var sp = "[dbo].[ChangePayrollPeriodStatus]";
            var parameters = new[]
            {
                new SqlParameter("@PayrollPeriodID", SqlDbType.Int) { Value = request.PayrollPeriodID },
                new SqlParameter("@NewStatus", SqlDbType.NVarChar, 30) { Value = targetStatus },
                new SqlParameter("@Notes", SqlDbType.NVarChar, 500)
                    { Value = string.IsNullOrWhiteSpace(request.Notes) ? DBNull.Value : (object)request.Notes.Trim() },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            return Ok(new
            {
                success = true,
                message = $"Payroll period transitioned to {targetStatus} successfully.",
                data = result
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "ChangePayrollPeriodStatus");
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, "ChangePayrollPeriodStatus");
        }
    }

    /// <summary>
    /// POST api/PayrollPeriod/SetPayrollPeriodActiveStatus
    /// Activates or deactivates a DRAFT payroll period.
    /// AccessID: 7003 (Payroll Period Management)
    /// </summary>
    [HttpPost("SetPayrollPeriodActiveStatus")]
    public IActionResult SetPayrollPeriodActiveStatus([FromBody] PayrollPeriodActiveToggleRequest request)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_PAYROLL_PERIODS }, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Payroll Period Management." });if (!ModelState.IsValid)
            return BadRequest(ModelState);

        var sessionUserId = APIHelper.GetActingUserId(httpCtx);
        if (string.IsNullOrWhiteSpace(sessionUserId))
            return Unauthorized(new { message = "User session expired or invalid." });

        var ipAddress = httpCtx.Connection.RemoteIpAddress?.ToString();

        try
        {
            var sp = "[dbo].[SetPayrollPeriodActiveStatus]";
            var parameters = new[]
            {
                new SqlParameter("@PayrollPeriodID", SqlDbType.Int) { Value = request.PayrollPeriodID },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = request.IsActive },
                new SqlParameter("@Notes", SqlDbType.NVarChar, 500)
                    { Value = string.IsNullOrWhiteSpace(request.Notes) ? DBNull.Value : (object)request.Notes.Trim() },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            return Ok(new
            {
                success = true,
                message = request.IsActive ? "Payroll period activated successfully." : "Payroll period deactivated successfully.",
                data = result
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "SetPayrollPeriodActiveStatus");
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, "SetPayrollPeriodActiveStatus");
        }
    }

    /// <summary>
    /// GET api/PayrollPeriod/GetPayrollPeriodStatusHistory
    /// Retrieves status transition history for a payroll period.
    /// AccessID: 7003 (Payroll Period Management)
    /// </summary>
    [HttpGet("GetPayrollPeriodStatusHistory")]
    public IActionResult GetPayrollPeriodStatusHistory([FromQuery] int payrollPeriodId)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_PAYROLL_PERIODS }, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Payroll Period Management." });if (payrollPeriodId <= 0)
            return BadRequest(new { message = "Valid positive payrollPeriodId is required." });

        try
        {
            var sp = "[dbo].[GetPayrollPeriodStatusHistory]";
            var parameters = new[]
            {
                new SqlParameter("@PayrollPeriodID", SqlDbType.Int) { Value = payrollPeriodId }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            return Ok(new { success = true, data = result });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "GetPayrollPeriodStatusHistory");
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, "GetPayrollPeriodStatusHistory");
        }
    }
}

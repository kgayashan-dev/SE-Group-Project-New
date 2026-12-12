using System.Data;
using System.Data.SqlClient;
using backend.HelperClasses;
using backend.Model;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles employee leave balance API requests, validation, and responses.
public class EmployeeLeaveBalanceController : ControllerBase
{
    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;

    public EmployeeLeaveBalanceController(DBAccess dba, IHttpContextAccessor httpContextAccessor, APIHelper apiHelper)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
    }

    /// <summary>
    /// POST Admin/InsertOrUpdateEmployeeLeaveBalance or Admin/InsertOrUpdateLeaveBalance
    /// Inserts (@Action = 'I') or updates (@Action = 'U') an employee leave balance record.
    /// AccessID: 5003 (Leave Balances)
    /// </summary>
    [HttpPost("InsertOrUpdateEmployeeLeaveBalance")]
    [HttpPost("InsertOrUpdateLeaveBalance")]
    public IActionResult InsertOrUpdateEmployeeLeaveBalance([FromBody] InsertOrUpdateLeaveBalanceRequest request)
    {
        var accessList = new[] { 5003 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Leave Balance Management." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            var action = request.Action?.Trim().ToUpper();
            if (string.IsNullOrWhiteSpace(action) || (action != "I" && action != "U"))
                return BadRequest(new { message = "Action must be either 'I' (Insert) or 'U' (Update)." });

            if (request.EmployeeId <= 0)
                return BadRequest(new { message = "Valid positive EmployeeID is required." });

            if (request.LeaveTypeId <= 0)
                return BadRequest(new { message = "Valid positive LeaveTypeID is required." });

            if (request.LeaveYear < 2000 || request.LeaveYear > 2100)
                return BadRequest(new { message = "Leave Year must be between 2000 and 2100." });

            if (request.AllocatedDays < 0.00m)
                return BadRequest(new { message = "Allocated days cannot be negative." });

            if (request.CarriedDays < 0.00m)
                return BadRequest(new { message = "Carried forward days cannot be negative." });

            if (action == "U")
            {
                if (!request.LeaveBalanceId.HasValue || request.LeaveBalanceId.Value <= 0)
                    return BadRequest(new { message = "Valid positive LeaveBalanceID is required for update." });
            }

            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
            var sessionUserId = APIHelper.GetActingUserId(_httpContextAccessor.HttpContext ?? HttpContext);

            var sp = "[dbo].[InsertOrUpdateEmployeeLeaveBalance]";
            var parameters = new[]
            {
                new SqlParameter("@Action", SqlDbType.Char, 1) { Value = action },
                new SqlParameter("@LeaveBalanceID", SqlDbType.BigInt)
                    { Value = (action == "U" && request.LeaveBalanceId.HasValue && request.LeaveBalanceId.Value > 0) ? (object)request.LeaveBalanceId.Value : DBNull.Value },
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = request.EmployeeId },
                new SqlParameter("@LeaveTypeID", SqlDbType.Int) { Value = request.LeaveTypeId },
                new SqlParameter("@LeaveYear", SqlDbType.Int) { Value = request.LeaveYear },
                new SqlParameter("@AllocatedDays", SqlDbType.Decimal) { Precision = 10, Scale = 2, Value = request.AllocatedDays },
                new SqlParameter("@CarriedDays", SqlDbType.Decimal) { Precision = 10, Scale = 2, Value = request.CarriedDays },
                new SqlParameter("@AdjustedDays", SqlDbType.Decimal) { Precision = 10, Scale = 2, Value = request.AdjustedDays },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = request.IsActive.GetValueOrDefault(true) },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            var returnId = request.LeaveBalanceId;
            if (dt.Rows.Count > 0 && dt.Columns.Contains("LeaveBalanceID") && dt.Rows[0]["LeaveBalanceID"] != DBNull.Value)
            {
                returnId = Convert.ToInt64(dt.Rows[0]["LeaveBalanceID"]);
            }

            return Ok(new
            {
                success = true,
                message = action == "I" ? "Employee leave balance created successfully." : "Employee leave balance updated successfully.",
                leaveBalanceId = returnId,
                data = result
            });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message, error = "Internal server error" });
        }
    }

    /// <summary>
    /// POST Admin/GetEmployeeLeaveBalanceList
    /// Retrieves filtered employee leave balances with join details and calculated remaining days.
    /// AccessID: 5003, 1001
    /// </summary>
    [HttpPost("GetEmployeeLeaveBalanceList")]
    public IActionResult GetEmployeeLeaveBalanceList([FromBody] GetEmployeeLeaveBalanceListRequest? request)
    {
        var accessList = new[] { 5003, 1001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for viewing leave balances." });try
        {
            var sp = "[dbo].[GetEmployeeLeaveBalanceList]";
            var parameters = new[]
            {
                new SqlParameter("@LeaveBalanceID", SqlDbType.BigInt)
                    { Value = (request?.LeaveBalanceId.HasValue == true && request.LeaveBalanceId.Value > 0) ? (object)request.LeaveBalanceId.Value : DBNull.Value },
                new SqlParameter("@EmployeeID", SqlDbType.Int)
                    { Value = (request?.EmployeeId.HasValue == true && request.EmployeeId.Value > 0) ? (object)request.EmployeeId.Value : DBNull.Value },
                new SqlParameter("@DepartmentID", SqlDbType.Int)
                    { Value = (request?.DepartmentId.HasValue == true && request.DepartmentId.Value > 0) ? (object)request.DepartmentId.Value : DBNull.Value },
                new SqlParameter("@LeaveTypeID", SqlDbType.Int)
                    { Value = (request?.LeaveTypeId.HasValue == true && request.LeaveTypeId.Value > 0) ? (object)request.LeaveTypeId.Value : DBNull.Value },
                new SqlParameter("@LeaveYear", SqlDbType.Int)
                    { Value = (request?.LeaveYear.HasValue == true && request.LeaveYear.Value > 0) ? (object)request.LeaveYear.Value : DBNull.Value },
                new SqlParameter("@IsActive", SqlDbType.Bit)
                    { Value = request?.IsActive.HasValue == true ? (object)request.IsActive.Value : DBNull.Value },
                new SqlParameter("@SearchText", SqlDbType.NVarChar, 200)
                    { Value = string.IsNullOrWhiteSpace(request?.SearchText) ? DBNull.Value : (object)request.SearchText.Trim() }
            };

            var dt = _dba.GetData(sp, parameters);
            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message, error = "Internal server error" });
        }
    }

    /// <summary>
    /// GET Admin/GetEmployeeLeaveBalanceById?leaveBalanceId=1
    /// Retrieves a single leave balance record.
    /// AccessID: 5003, 1001
    /// </summary>
    [HttpGet("GetEmployeeLeaveBalanceById")]
    public IActionResult GetEmployeeLeaveBalanceById([FromQuery] long leaveBalanceId)
    {
        var accessList = new[] { 5003, 1001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            if (leaveBalanceId <= 0)
                return BadRequest(new { message = "Valid positive leaveBalanceId is required." });

            var sp = "[dbo].[GetEmployeeLeaveBalanceById]";
            var parameters = new[]
            {
                new SqlParameter("@LeaveBalanceID", SqlDbType.BigInt) { Value = leaveBalanceId }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt.Rows.Count > 0)
            {
                var list = APIHelper.ConvertAnonymousType(dt);
                return Ok(list[0]);
            }

            return NotFound(new { message = "Leave balance record not found." });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message, error = "Internal server error" });
        }
    }

    /// <summary>
    /// GET Admin/GetEmployeeLeaveBalancesByEmployee or Admin/GetBalancesByEmployee
    /// Returns all leave balances for a specific employee in a specific year.
    /// AccessID: 5001, 5002, 5003, 5004, 1001
    /// </summary>
    [HttpGet("GetEmployeeLeaveBalancesByEmployee")]
    [HttpGet("GetBalancesByEmployee")]
    public IActionResult GetEmployeeLeaveBalancesByEmployee([FromQuery] int employeeId, [FromQuery] int? leaveYear)
    {
        var accessList = new[] { 5001, 5002, 5003, 5004, 1001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            if (employeeId <= 0)
                return BadRequest(new { message = "Valid positive employeeId is required." });

            var sp = "[dbo].[GetEmployeeLeaveBalancesByEmployee]";
            var parameters = new[]
            {
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = employeeId },
                new SqlParameter("@LeaveYear", SqlDbType.Int)
                    { Value = (leaveYear.HasValue && leaveYear.Value > 0) ? (object)leaveYear.Value : DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message, error = "Internal server error" });
        }
    }

    /// <summary>
    /// POST Admin/AdjustEmployeeLeaveBalance
    /// Safely applies manual balance adjustment delta with required explanation reason.
    /// AccessID: 5003 (Leave Balances write access)
    /// </summary>
    [HttpPost("AdjustEmployeeLeaveBalance")]
    public IActionResult AdjustEmployeeLeaveBalance([FromBody] AdjustLeaveBalanceRequest request)
    {
        var accessList = new[] { 5003 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for adjusting leave balances." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            if (request.LeaveBalanceId <= 0)
            {
                // Fallback check from query string in case client supplied it via URL parameter
                if (HttpContext.Request.Query.TryGetValue("leaveBalanceId", out var qId) && long.TryParse(qId, out var parsedQId) && parsedQId > 0)
                {
                    request.LeaveBalanceId = parsedQId;
                }
                else if (HttpContext.Request.Query.TryGetValue("LeaveBalanceID", out var qIdUpper) && long.TryParse(qIdUpper, out var parsedQUpper) && parsedQUpper > 0)
                {
                    request.LeaveBalanceId = parsedQUpper;
                }
            }

            if (request.LeaveBalanceId <= 0)
                return BadRequest(new { message = "Valid positive leaveBalanceId is required." });

            if (request.AdjustmentDays == 0.00m)
                return BadRequest(new { message = "Adjustment days must be non-zero." });

            if (string.IsNullOrWhiteSpace(request.AdjustmentReason))
                return BadRequest(new { message = "A valid adjustment reason is mandatory." });

            var trimmedReason = request.AdjustmentReason.Trim();
            if (trimmedReason.Length > 500)
                return BadRequest(new { message = "Adjustment reason cannot exceed 500 characters." });

            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
            var sessionUserId = APIHelper.GetActingUserId(_httpContextAccessor.HttpContext ?? HttpContext);

            var sp = "[dbo].[AdjustEmployeeLeaveBalance]";
            var parameters = new[]
            {
                new SqlParameter("@LeaveBalanceID", SqlDbType.BigInt) { Value = request.LeaveBalanceId },
                new SqlParameter("@AdjustmentDays", SqlDbType.Decimal) { Precision = 10, Scale = 2, Value = request.AdjustmentDays },
                new SqlParameter("@AdjustmentReason", SqlDbType.NVarChar, 500) { Value = trimmedReason },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress }
            };

            var dt = _dba.GetData(sp, parameters);
            var adjustedDays = (dt.Rows.Count > 0 && dt.Columns.Contains("AdjustedDays") && dt.Rows[0]["AdjustedDays"] != DBNull.Value)
                ? Convert.ToDecimal(dt.Rows[0]["AdjustedDays"])
                : 0.00m;
            var remainingDays = (dt.Rows.Count > 0 && dt.Columns.Contains("RemainingDays") && dt.Rows[0]["RemainingDays"] != DBNull.Value)
                ? Convert.ToDecimal(dt.Rows[0]["RemainingDays"])
                : 0.00m;

            return Ok(new
            {
                success = true,
                message = "Leave balance adjusted successfully.",
                leaveBalanceId = request.LeaveBalanceId,
                adjustedDays,
                remainingDays,
                data = APIHelper.ConvertAnonymousType(dt)
            });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message, error = "Internal server error" });
        }
    }

    /// <summary>
    /// POST Admin/InitializeEmployeeLeaveBalances or Admin/InitializeYearlyLeaveBalances
    /// Batch initializes leave balances for a target calendar year with automated carry-forward calculation.
    /// AccessID: 5003 (Leave Balances write access)
    /// </summary>
    [HttpPost("InitializeEmployeeLeaveBalances")]
    [HttpPost("InitializeYearlyLeaveBalances")]
    public IActionResult InitializeEmployeeLeaveBalances([FromBody] InitializeEmployeeLeaveBalancesRequest request)
    {
        var accessList = new[] { 5003 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for initializing yearly balances." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            if (request.LeaveYear < 2000 || request.LeaveYear > 2100)
                return BadRequest(new { message = "Leave Year must be between 2000 and 2100." });

            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
            var sessionUserId = APIHelper.GetActingUserId(_httpContextAccessor.HttpContext ?? HttpContext);

            var sp = "[dbo].[InitializeEmployeeLeaveBalances]";
            var parameters = new[]
            {
                new SqlParameter("@LeaveYear", SqlDbType.Int) { Value = request.LeaveYear },
                new SqlParameter("@DepartmentID", SqlDbType.Int)
                    { Value = (request.DepartmentId.HasValue && request.DepartmentId.Value > 0) ? (object)request.DepartmentId.Value : DBNull.Value },
                new SqlParameter("@EmployeeID", SqlDbType.Int)
                    { Value = (request.EmployeeId.HasValue && request.EmployeeId.Value > 0) ? (object)request.EmployeeId.Value : DBNull.Value },
                new SqlParameter("@ProcessCarryForward", SqlDbType.Bit)
                    { Value = request.ProcessCarryForward.GetValueOrDefault(true) },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress }
            };

            var dt = _dba.GetData(sp, parameters);
            var createdCount = (dt.Rows.Count > 0 && dt.Columns.Contains("CreatedCount") && dt.Rows[0]["CreatedCount"] != DBNull.Value)
                ? Convert.ToInt32(dt.Rows[0]["CreatedCount"]) : 0;
            var skippedCount = (dt.Rows.Count > 0 && dt.Columns.Contains("SkippedCount") && dt.Rows[0]["SkippedCount"] != DBNull.Value)
                ? Convert.ToInt32(dt.Rows[0]["SkippedCount"]) : 0;
            var totalProcessed = (dt.Rows.Count > 0 && dt.Columns.Contains("TotalProcessed") && dt.Rows[0]["TotalProcessed"] != DBNull.Value)
                ? Convert.ToInt32(dt.Rows[0]["TotalProcessed"]) : (createdCount + skippedCount);

            return Ok(new
            {
                success = true,
                message = "Yearly leave balance initialization completed successfully.",
                leaveYear = request.LeaveYear,
                createdCount,
                recordsCreated = createdCount,
                skippedCount,
                recordsSkipped = skippedCount,
                recordsFailed = 0,
                totalProcessed,
                data = APIHelper.ConvertAnonymousType(dt)
            });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message, error = "Internal server error" });
        }
    }

    /// <summary>
    /// POST Admin/ReconcileMissingEmployeeLeaveBalances
    /// Scans active employees and active leave types and provisions missing balance rows.
    /// Supports dry-run preview and specific employee/department/type scoping.
    /// AccessID: 5003 (Leave Balances write access)
    /// </summary>
    [HttpPost("ReconcileMissingEmployeeLeaveBalances")]
    public IActionResult ReconcileMissingEmployeeLeaveBalances([FromBody] ReconcileMissingEmployeeLeaveBalancesRequest request)
    {
        var accessList = new[] { 5003 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for reconciling leave balances." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            if (request.LeaveYear < 2000 || request.LeaveYear > 2100)
                return BadRequest(new { message = "Leave Year must be between 2000 and 2100." });

            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
            var sessionUserId = APIHelper.GetActingUserId(_httpContextAccessor.HttpContext ?? HttpContext);

            var sp = "[dbo].[ReconcileMissingEmployeeLeaveBalances]";
            var parameters = new[]
            {
                new SqlParameter("@LeaveYear", SqlDbType.Int) { Value = request.LeaveYear },
                new SqlParameter("@LeaveTypeID", SqlDbType.Int)
                    { Value = (request.LeaveTypeId.HasValue && request.LeaveTypeId.Value > 0) ? (object)request.LeaveTypeId.Value : DBNull.Value },
                new SqlParameter("@DepartmentID", SqlDbType.Int)
                    { Value = (request.DepartmentId.HasValue && request.DepartmentId.Value > 0) ? (object)request.DepartmentId.Value : DBNull.Value },
                new SqlParameter("@EmployeeID", SqlDbType.Int)
                    { Value = (request.EmployeeId.HasValue && request.EmployeeId.Value > 0) ? (object)request.EmployeeId.Value : DBNull.Value },
                new SqlParameter("@DryRun", SqlDbType.Bit) { Value = request.DryRun.GetValueOrDefault(false) },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            return Ok(new
            {
                success = true,
                message = request.DryRun.GetValueOrDefault(false)
                    ? "Dry-run preview completed successfully."
                    : "Leave balances reconciled successfully.",
                data = result.Count > 0 ? result[0] : null
            });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message, error = "Internal server error" });
        }
    }
}

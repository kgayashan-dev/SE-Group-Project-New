using System.Data;
using System.Data.SqlClient;
using backend.HelperClasses;
using backend.Model;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles leave type API requests, validation, and responses.
public class LeaveTypeController : ControllerBase
{
    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;

    public LeaveTypeController(DBAccess dba, IHttpContextAccessor httpContextAccessor, APIHelper apiHelper)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
    }

    /// <summary>
    /// POST Admin/InsertOrUpdateLeaveType
    /// Inserts (@Action = 'I') or updates (@Action = 'U') a leave type in dbo.GP_LeaveTypes.
    /// AccessID: 5004 (Leave Types)
    /// </summary>
    [HttpPost("InsertOrUpdateLeaveType")]
    public IActionResult InsertOrUpdateLeaveType([FromBody] InsertOrUpdateLeaveTypeRequest request)
    {
        var accessList = new[] { 5004 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Leave Type Management." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            var action = request.Action?.Trim().ToUpper();
            if (string.IsNullOrWhiteSpace(action) || (action != "I" && action != "U"))
                return BadRequest(new { message = "Action must be either 'I' (Insert) or 'U' (Update)." });

            if (action == "U")
            {
                if (!request.LeaveTypeId.HasValue || request.LeaveTypeId.Value <= 0)
                    return BadRequest(new { message = "Valid positive LeaveTypeID is required for update." });
            }

            if (string.IsNullOrWhiteSpace(request.LeaveTypeCode))
                return BadRequest(new { message = "Leave type code is required." });

            var trimmedCode = request.LeaveTypeCode.Trim().ToUpperInvariant();
            if (trimmedCode.Length > 100)
                return BadRequest(new { message = "Leave type code cannot exceed 100 characters." });

            if (string.IsNullOrWhiteSpace(request.LeaveTypeName))
                return BadRequest(new { message = "Leave type name is required." });

            var trimmedName = request.LeaveTypeName.Trim();
            if (trimmedName.Length > 300)
                return BadRequest(new { message = "Leave type name cannot exceed 300 characters." });

            if (request.DefaultDays < 0.00m)
                return BadRequest(new { message = "Default annual allocation cannot be negative." });

            if (request.CarryForwardDays < 0.00m)
                return BadRequest(new { message = "Carry-forward days cannot be negative." });

            if (request.AllowCarryForward && request.CarryForwardDays > request.DefaultDays && request.DefaultDays > 0.00m)
                return BadRequest(new { message = "Maximum carry-forward days cannot exceed the default annual allocation." });

            if (request.Description != null && request.Description.Length > 1000)
                return BadRequest(new { message = "Description cannot exceed 1000 characters." });

            if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out var sessionUserId))
                return Unauthorized(new { message = "Authentication required." });
            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();

            var sp = "[dbo].[InsertOrUpdateLeaveType]";
            var parameters = new[]
            {
                new SqlParameter("@Action", SqlDbType.Char, 1) { Value = action },
                new SqlParameter("@LeaveTypeID", SqlDbType.Int)
                    { Value = (action == "U" && request.LeaveTypeId.HasValue && request.LeaveTypeId.Value >= 0) ? (object)request.LeaveTypeId.Value : DBNull.Value },
                new SqlParameter("@LeaveTypeCode", SqlDbType.NVarChar, 100) { Value = trimmedCode },
                new SqlParameter("@LeaveTypeName", SqlDbType.NVarChar, 300) { Value = trimmedName },
                new SqlParameter("@DefaultDays", SqlDbType.Decimal) { Precision = 10, Scale = 2, Value = request.DefaultDays },
                new SqlParameter("@IsPaid", SqlDbType.Bit) { Value = request.IsPaid },
                new SqlParameter("@RequiresDocument", SqlDbType.Bit) { Value = request.RequiresDocument },
                new SqlParameter("@AllowHalfDay", SqlDbType.Bit) { Value = request.AllowHalfDay },
                new SqlParameter("@AllowCarryForward", SqlDbType.Bit) { Value = request.AllowCarryForward },
                new SqlParameter("@CarryForwardDays", SqlDbType.Decimal) { Precision = 10, Scale = 2, Value = request.CarryForwardDays },
                new SqlParameter("@Description", SqlDbType.NVarChar, 1000)
                    { Value = string.IsNullOrWhiteSpace(request.Description) ? DBNull.Value : (object)request.Description.Trim() },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = request.IsActive.GetValueOrDefault(true) },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            var returnId = request.LeaveTypeId;
            if (dt.Rows.Count > 0 && dt.Columns.Contains("LeaveTypeID") && dt.Rows[0]["LeaveTypeID"] != DBNull.Value)
            {
                returnId = Convert.ToInt32(dt.Rows[0]["LeaveTypeID"]);
            }

            // If a new active leave type was created, automatically reconcile/initialize leave balances for active employees
            if (action == "I" && (request.IsActive ?? true) && returnId.HasValue && returnId.Value > 0)
            {
                try
                {
                    var initSp = "[dbo].[ReconcileMissingEmployeeLeaveBalances]";
                    var initParams = new[]
                    {
                        new SqlParameter("@LeaveYear", SqlDbType.Int) { Value = DateTime.Now.Year },
                        new SqlParameter("@LeaveTypeID", SqlDbType.Int) { Value = returnId.Value },
                        new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = DBNull.Value },
                        new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = DBNull.Value },
                        new SqlParameter("@DryRun", SqlDbType.Bit) { Value = false },
                        new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                        new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                            { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress }
                    };
                    _dba.GetData(initSp, initParams);
                }
                catch
                {
                    // Non-blocking
                }
            }

            return Ok(new
            {
                success = true,
                message = action == "I" ? "Leave type created successfully." : "Leave type updated successfully.",
                leaveTypeId = returnId,
                data = result
            });
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "LeaveTypeController");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// POST Admin/GetLeaveTypeList
    /// Retrieves filtered leave types with balance assignment statistics.
    /// AccessID: 5004, 5003, 1001
    /// </summary>
    [HttpPost("GetLeaveTypeList")]
    public IActionResult GetLeaveTypeList([FromBody] GetLeaveTypeListRequest? request)
    {
        var accessList = new[] { 5004, 5003, 1001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for viewing leave types." });try
        {
            var sp = "[dbo].[GetLeaveTypeList]";
            var parameters = new[]
            {
                new SqlParameter("@LeaveTypeID", SqlDbType.Int)
                    { Value = (request?.LeaveTypeId.HasValue == true && request.LeaveTypeId.Value >= 0) ? (object)request.LeaveTypeId.Value : DBNull.Value },
                new SqlParameter("@LeaveTypeCode", SqlDbType.NVarChar, 100)
                    { Value = string.IsNullOrWhiteSpace(request?.LeaveTypeCode) ? DBNull.Value : (object)request.LeaveTypeCode.Trim() },
                new SqlParameter("@LeaveTypeName", SqlDbType.NVarChar, 300)
                    { Value = string.IsNullOrWhiteSpace(request?.LeaveTypeName) ? DBNull.Value : (object)request.LeaveTypeName.Trim() },
                new SqlParameter("@IsActive", SqlDbType.Bit)
                    { Value = request?.IsActive.HasValue == true ? (object)request.IsActive.Value : DBNull.Value },
                new SqlParameter("@SearchText", SqlDbType.NVarChar, 200)
                    { Value = string.IsNullOrWhiteSpace(request?.SearchText) ? DBNull.Value : (object)request.SearchText.Trim() }
            };

            var dt = _dba.GetData(sp, parameters);
            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "LeaveTypeController");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// GET Admin/GetLeaveTypeById?leaveTypeId=1
    /// Retrieves full details of a specific leave type.
    /// AccessID: 5004, 5003, 1001
    /// </summary>
    [HttpGet("GetLeaveTypeById")]
    public IActionResult GetLeaveTypeById([FromQuery] int leaveTypeId)
    {
        var accessList = new[] { 5004, 5003, 1001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            if (leaveTypeId < 0)
                return BadRequest(new { message = "Valid leaveTypeId is required." });

            var sp = "[dbo].[GetLeaveTypeById]";
            var parameters = new[]
            {
                new SqlParameter("@LeaveTypeID", SqlDbType.Int) { Value = leaveTypeId }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt.Rows.Count > 0)
            {
                var list = APIHelper.ConvertAnonymousType(dt);
                return Ok(list[0]);
            }

            return NotFound(new { message = "Leave type not found." });
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "LeaveTypeController");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// GET Admin/GetActiveLeaveTypeLookup
    /// Fast dropdown lookup returning active leave types.
    /// AccessID: 5001, 5002, 5003, 5004, 1001
    /// </summary>
    [HttpGet("GetActiveLeaveTypeLookup")]
    public IActionResult GetActiveLeaveTypeLookup()
    {
        var accessList = new[] { 5001, 5002, 5003, 5004, 1001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            var sp = "[dbo].[GetActiveLeaveTypeLookup]";
            var dt = _dba.GetData(sp, Array.Empty<SqlParameter>());
            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "GetActiveLeaveTypeLookup");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// POST Admin/UpdateLeaveTypeStatus
    /// Toggles active status of a leave type.
    /// AccessID: 5004, 1001
    /// </summary>
    [HttpPost("UpdateLeaveTypeStatus")]
    public IActionResult UpdateLeaveTypeStatus([FromBody] UpdateLeaveTypeStatusRequest request)
    {
        var accessList = new[] { 5004 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            if (request == null || !request.LeaveTypeId.HasValue || request.LeaveTypeId.Value <= 0)
                return BadRequest(new { message = "Valid positive leaveTypeId is required." });

            if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out var sessionUserId))
                return Unauthorized(new { message = "Authentication required." });
            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();

            var sp = "[dbo].[UpdateLeaveTypeStatus]";
            var parameters = new[]
            {
                new SqlParameter("@LeaveTypeID", SqlDbType.Int) { Value = request.LeaveTypeId.Value },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = request.IsActive },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress }
            };

            var dt = _dba.GetData(sp, parameters);

            // If leave type was activated, automatically reconcile/initialize leave balances for all active employees
            if (request.IsActive)
            {
                try
                {
                    var initSp = "[dbo].[ReconcileMissingEmployeeLeaveBalances]";
                    var initParams = new[]
                    {
                        new SqlParameter("@LeaveYear", SqlDbType.Int) { Value = DateTime.Now.Year },
                        new SqlParameter("@LeaveTypeID", SqlDbType.Int) { Value = request.LeaveTypeId.Value },
                        new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = DBNull.Value },
                        new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = DBNull.Value },
                        new SqlParameter("@DryRun", SqlDbType.Bit) { Value = false },
                        new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                        new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                            { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress }
                    };
                    _dba.GetData(initSp, initParams);
                }
                catch
                {
                    // Non-blocking
                }
            }

            return Ok(new
            {
                success = true,
                message = request.IsActive ? "Leave type activated successfully." : "Leave type deactivated successfully.",
                leaveTypeId = request.LeaveTypeId.Value,
                isActive = request.IsActive
            });
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "LeaveTypeController");
            return StatusCode(statusCode, result);
        }
    }

    /// <summary>
    /// POST Admin/InitializeLeaveTypeBalances
    /// Initializes missing balances for a specific leave type across all active employees.
    /// AccessID: 5004, 5003
    /// </summary>
    [HttpPost("InitializeLeaveTypeBalances")]
    public IActionResult InitializeLeaveTypeBalances([FromBody] InitializeLeaveTypeBalancesRequest request)
    {
        var accessList = new[] { 5004, 5003 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            if (request == null || !request.LeaveTypeId.HasValue || request.LeaveTypeId.Value <= 0)
                return BadRequest(new { message = "Valid positive LeaveTypeId is required." });

            var year = request.LeaveYear ?? DateTime.Now.Year;
            if (year < 2000 || year > 2100)
                return BadRequest(new { message = "Leave Year must be between 2000 and 2100." });

            if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out var sessionUserId))
                return Unauthorized(new { message = "Authentication required." });
            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();

            var sp = "[dbo].[ReconcileMissingEmployeeLeaveBalances]";
            var parameters = new[]
            {
                new SqlParameter("@LeaveYear", SqlDbType.Int) { Value = year },
                new SqlParameter("@LeaveTypeID", SqlDbType.Int) { Value = request.LeaveTypeId.Value },
                new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = DBNull.Value },
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = DBNull.Value },
                new SqlParameter("@DryRun", SqlDbType.Bit) { Value = false },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress }
            };

            var dt = _dba.GetData(sp, parameters);
            return Ok(new
            {
                success = true,
                message = "Leave type balances initialized successfully.",
                data = APIHelper.ConvertAnonymousType(dt)
            });
        }
        catch (Exception ex)
        {
            var (statusCode, result) = APIHelper.SanitizeException(ex, null, "LeaveTypeController");
            return StatusCode(statusCode, result);
        }
    }
}

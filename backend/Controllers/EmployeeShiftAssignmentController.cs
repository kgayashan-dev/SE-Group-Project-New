using System;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using backend.HelperClasses;
using backend.Model;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles employee shift assignment API requests, validation, and responses.
public class EmployeeShiftAssignmentController : ControllerBase
{
    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;
    private readonly ILogger<EmployeeShiftAssignmentController> _logger;
    private readonly backend.Services.Notification.INotificationService? _notificationService;

    public EmployeeShiftAssignmentController(
        DBAccess dba,
        IHttpContextAccessor httpContextAccessor,
        APIHelper apiHelper,
        ILogger<EmployeeShiftAssignmentController> logger,
        backend.Services.Notification.INotificationService? notificationService = null)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
        _logger = logger;
        _notificationService = notificationService;
    }

    // Handles the sql exception workflow.
    private IActionResult HandleSqlException(SqlException ex, string operationName)
    {
        if (ex.Number >= 56000 && ex.Number <= 56099)
        {
            _logger.LogWarning("Business validation rejection in EmployeeShiftAssignmentController.{Operation}: Code {Number}, Message: {Message}", operationName, ex.Number, ex.Message);
        }
        else
        {
            _logger.LogError(ex, "SQL error in EmployeeShiftAssignmentController.{Operation}: Code {Number}, Message: {Message}", operationName, ex.Number, ex.Message);
        }

        switch (ex.Number)
        {
            case 56001:
                return BadRequest(new { message = "Invalid Action specified. Must be 'I' (Insert) or 'U' (Update)." });
            case 56002:
                return BadRequest(new { message = "Valid EmployeeID is required." });
            case 56003:
                return BadRequest(new { message = "Specified employee does not exist or is inactive." });
            case 56004:
                return BadRequest(new { message = "Valid ShiftID is required." });
            case 56005:
                return BadRequest(new { message = "Specified work shift does not exist or is inactive." });
            case 56006:
                return BadRequest(new { message = "EffectiveFrom date is required." });
            case 56007:
                return BadRequest(new { message = "EffectiveTo date cannot be earlier than EffectiveFrom date." });
            case 56008:
                return BadRequest(new { message = "Valid positive AssignmentID is required." });
            case 56009:
                return NotFound(new { message = "Employee shift assignment record not found." });
            case 56010:
                return Conflict(new { message = "An active shift assignment already exists for this employee within the specified date range." });
            case 56011:
                return BadRequest(new { message = "User context is required." });
            case 56012:
                return BadRequest(new { message = "Effective end date cannot precede the effective start date." });
            case 56013:
                return BadRequest(new { message = "Cannot end an inactive shift assignment." });
            case 56014:
                return BadRequest(new { message = "Active status flag is required." });
            case 56015:
                return Conflict(new { message = "Cannot reactivate shift assignment because it overlaps with an existing active assignment for this employee." });
            case 56020:
                return BadRequest(new { message = "At least one EmployeeID must be specified for bulk assignment." });
            case 56025:
                return Conflict(new { message = "Data integrity error: Multiple active shift assignments detected for this employee on date." });
            default:
                return StatusCode(500, new { message = "An unexpected error occurred while processing the shift assignment request." });
        }
    }

    // Handles the generic exception workflow.
    private IActionResult HandleGenericException(Exception ex, string operationName)
    {
        _logger.LogError(ex, "Unexpected error in EmployeeShiftAssignmentController.{Operation}: {Message}", operationName, ex.Message);
        return StatusCode(500, new { message = "An unexpected error occurred while processing the shift assignment request." });
    }

    // Attempts try parse date and reports whether it succeeds.
    private static bool TryParseDate(string? dateString, out DateTime date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(dateString))
            return false;

        var formats = new[] { "yyyy-MM-dd", "yyyy/MM/dd", "dd/MM/yyyy", "MM/dd/yyyy" };
        if (DateTime.TryParseExact(dateString.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            return true;

        return DateTime.TryParse(dateString.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    /// <summary>
    /// POST api/EmployeeShiftAssignment/InsertOrUpdateEmployeeShiftAssignment
    /// Creates or updates an employee shift assignment in dbo.GP_EmployeeShiftAssignments.
    /// AccessID: 6003 (Shift Assignments)
    /// </summary>
    [HttpPost("InsertOrUpdateEmployeeShiftAssignment")]
    public IActionResult InsertOrUpdateEmployeeShiftAssignment([FromBody] InsertOrUpdateEmployeeShiftAssignmentRequest request)
    {
        var accessList = new[] { 6003 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Shift Assignment Management." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            var action = request.Action?.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(action) || (action != "I" && action != "U"))
                return BadRequest(new { message = "Action must be 'I' (Insert) or 'U' (Update)." });

            if (action == "U" && (!request.AssignmentId.HasValue || request.AssignmentId.Value <= 0))
                return BadRequest(new { message = "Valid positive AssignmentId is required for update." });

            if (request.EmployeeId <= 0)
                return BadRequest(new { message = "Valid EmployeeId is required." });

            if (request.ShiftId <= 0)
                return BadRequest(new { message = "Valid ShiftId is required." });

            if (!TryParseDate(request.EffectiveFrom, out var effectiveFrom))
                return BadRequest(new { message = "Valid EffectiveFrom date is required (YYYY-MM-DD)." });

            DateTime? effectiveTo = null;
            if (!string.IsNullOrWhiteSpace(request.EffectiveTo))
            {
                if (!TryParseDate(request.EffectiveTo, out var parsedTo))
                    return BadRequest(new { message = "Invalid EffectiveTo date format (YYYY-MM-DD)." });
                effectiveTo = parsedTo.Date;
            }

            if (effectiveTo.HasValue && effectiveTo.Value < effectiveFrom.Date)
                return BadRequest(new { message = "EffectiveTo date cannot be earlier than EffectiveFrom date." });

            var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
            var ipAddress = httpCtx.Connection.RemoteIpAddress?.ToString();
            var sessionUserId = APIHelper.GetActingUserId(httpCtx);

            var sp = "[dbo].[InsertOrUpdateEmployeeShiftAssignment]";
            var parameters = new[]
            {
                new SqlParameter("@Action", SqlDbType.Char, 1) { Value = action },
                new SqlParameter("@AssignmentID", SqlDbType.Int)
                    { Value = action == "U" && request.AssignmentId.HasValue ? (object)request.AssignmentId.Value : DBNull.Value },
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = request.EmployeeId },
                new SqlParameter("@ShiftID", SqlDbType.Int) { Value = request.ShiftId },
                new SqlParameter("@EffectiveFrom", SqlDbType.Date) { Value = effectiveFrom.Date },
                new SqlParameter("@EffectiveTo", SqlDbType.Date)
                    { Value = effectiveTo.HasValue ? (object)effectiveTo.Value : DBNull.Value },
                new SqlParameter("@AssignmentType", SqlDbType.NVarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(request.AssignmentType) ? "REGULAR" : (object)request.AssignmentType.Trim() },
                new SqlParameter("@Remarks", SqlDbType.NVarChar, 500)
                    { Value = string.IsNullOrWhiteSpace(request.Remarks) ? DBNull.Value : (object)request.Remarks.Trim() },
                new SqlParameter("@IsActive", SqlDbType.Bit)
                    { Value = request.IsActive ?? true },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress },
                new SqlParameter("@AutoEndPrevious", SqlDbType.Bit)
                    { Value = request.AutoEndPrevious ?? false }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            if (_notificationService != null)
            {
                try
                {
                    var eventCode = action == "I" ? "SHIFT_ASSIGNED" : "SHIFT_CHANGED";
                    _ = _notificationService.QueueOutboxEventAsync(
                        eventCode,
                        "Shifts",
                        request.EmployeeId.ToString(),
                        new Dictionary<string, object?>
                        {
                            ["EmployeeID"] = request.EmployeeId,
                            ["ShiftID"] = request.ShiftId,
                            ["ShiftName"] = $"Shift #{request.ShiftId}",
                            ["EffectiveDate"] = effectiveFrom.ToString("yyyy-MM-dd"),
                            ["StartTime"] = "Scheduled Time",
                            ["EndTime"] = "Scheduled End"
                        },
                        $"{eventCode}:{request.EmployeeId}:{request.ShiftId}:{effectiveFrom:yyyyMMdd}");
                }
                catch
                {
                }
            }

            return Ok(new
            {
                success = true,
                message = action == "I" ? "Employee shift assignment saved successfully" : "Employee shift assignment updated successfully",
                data = result
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "InsertOrUpdateEmployeeShiftAssignment");
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, "InsertOrUpdateEmployeeShiftAssignment");
        }
    }

    /// <summary>
    /// GET/POST api/EmployeeShiftAssignment/GetEmployeeShiftAssignmentList
    /// Retrieves filtered employee shift assignment list.
    /// AccessID: 6003 (Shift Assignments)
    /// </summary>
    [HttpGet("GetEmployeeShiftAssignmentList")]
    [HttpPost("GetEmployeeShiftAssignmentList")]
    public IActionResult GetEmployeeShiftAssignmentList(
        [FromQuery] string? searchText = null,
        [FromQuery] int? departmentId = null,
        [FromQuery] int? employeeId = null,
        [FromQuery] int? shiftId = null,
        [FromQuery] string? statusFilter = null,
        [FromQuery] string? effectiveDate = null,
        [FromBody] GetEmployeeShiftAssignmentListFilterRequest? filterBody = null)
    {
        var accessList = new[] { 6003 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Shift Assignment Management." });try
        {
            var effectiveSearch = !string.IsNullOrWhiteSpace(searchText) ? searchText : filterBody?.SearchText;
            var effectiveDept = departmentId ?? filterBody?.DepartmentId;
            var effectiveEmp = employeeId ?? filterBody?.EmployeeId;
            var effectiveShift = shiftId ?? filterBody?.ShiftId;
            var effectiveStatus = !string.IsNullOrWhiteSpace(statusFilter) ? statusFilter : filterBody?.StatusFilter ?? "ALL";
            var rawEffDate = !string.IsNullOrWhiteSpace(effectiveDate) ? effectiveDate : filterBody?.EffectiveDate;

            DateTime? parsedEffDate = null;
            if (!string.IsNullOrWhiteSpace(rawEffDate) && TryParseDate(rawEffDate, out var effDate))
            {
                parsedEffDate = effDate.Date;
            }

            var sp = "[dbo].[GetEmployeeShiftAssignmentList]";
            var parameters = new[]
            {
                new SqlParameter("@SearchText", SqlDbType.NVarChar, 100)
                    { Value = string.IsNullOrWhiteSpace(effectiveSearch) ? DBNull.Value : (object)effectiveSearch.Trim() },
                new SqlParameter("@DepartmentID", SqlDbType.Int)
                    { Value = effectiveDept.HasValue ? (object)effectiveDept.Value : DBNull.Value },
                new SqlParameter("@EmployeeID", SqlDbType.Int)
                    { Value = effectiveEmp.HasValue ? (object)effectiveEmp.Value : DBNull.Value },
                new SqlParameter("@ShiftID", SqlDbType.Int)
                    { Value = effectiveShift.HasValue ? (object)effectiveShift.Value : DBNull.Value },
                new SqlParameter("@StatusFilter", SqlDbType.VarChar, 20)
                    { Value = string.IsNullOrWhiteSpace(effectiveStatus) ? "ALL" : (object)effectiveStatus.Trim().ToUpperInvariant() },
                new SqlParameter("@EffectiveDate", SqlDbType.Date)
                    { Value = parsedEffDate.HasValue ? (object)parsedEffDate.Value : DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            return Ok(new { success = true, data = result });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "GetEmployeeShiftAssignmentList");
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, "GetEmployeeShiftAssignmentList");
        }
    }

    /// <summary>
    /// GET api/EmployeeShiftAssignment/GetEmployeeShiftAssignmentById?assignmentId=1
    /// Retrieves a single employee shift assignment with employee and shift metadata.
    /// AccessID: 6003 (Shift Assignments)
    /// </summary>
    [HttpGet("GetEmployeeShiftAssignmentById")]
    public IActionResult GetEmployeeShiftAssignmentById([FromQuery] int? assignmentId)
    {
        var accessList = new[] { 6003 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Shift Assignment Management." });try
        {
            if (!assignmentId.HasValue || assignmentId.Value <= 0)
                return BadRequest(new { message = "Valid positive assignmentId is required." });

            var sp = "[dbo].[GetEmployeeShiftAssignmentById]";
            var parameters = new[]
            {
                new SqlParameter("@AssignmentID", SqlDbType.Int) { Value = assignmentId.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt.Rows.Count == 0)
                return NotFound(new { message = "Employee shift assignment record not found." });

            var result = APIHelper.ConvertAnonymousType(dt);
            return Ok(new { success = true, data = result });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "GetEmployeeShiftAssignmentById");
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, "GetEmployeeShiftAssignmentById");
        }
    }

    /// <summary>
    /// POST api/EmployeeShiftAssignment/EndEmployeeShiftAssignment
    /// Ends an ongoing shift assignment by specifying its effective end date.
    /// AccessID: 6003 (Shift Assignments)
    /// </summary>
    [HttpPost("EndEmployeeShiftAssignment")]
    public IActionResult EndEmployeeShiftAssignment([FromBody] EndEmployeeShiftAssignmentRequest request)
    {
        var accessList = new[] { 6003 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Shift Assignment Management." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            if (request.AssignmentId <= 0)
                return BadRequest(new { message = "Valid positive AssignmentId is required." });

            DateTime? parsedTo = null;
            if (!string.IsNullOrWhiteSpace(request.EffectiveTo))
            {
                if (!TryParseDate(request.EffectiveTo, out var toDate))
                    return BadRequest(new { message = "Invalid EffectiveTo date format (YYYY-MM-DD)." });
                parsedTo = toDate.Date;
            }

            var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
            var ipAddress = httpCtx.Connection.RemoteIpAddress?.ToString();
            var sessionUserId = APIHelper.GetActingUserId(httpCtx);

            var sp = "[dbo].[EndEmployeeShiftAssignment]";
            var parameters = new[]
            {
                new SqlParameter("@AssignmentID", SqlDbType.Int) { Value = request.AssignmentId },
                new SqlParameter("@EffectiveTo", SqlDbType.Date)
                    { Value = parsedTo.HasValue ? (object)parsedTo.Value : DBNull.Value },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress },
                new SqlParameter("@Remarks", SqlDbType.NVarChar, 500)
                    { Value = string.IsNullOrWhiteSpace(request.Remarks) ? DBNull.Value : (object)request.Remarks.Trim() }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            return Ok(new
            {
                success = true,
                message = "Employee shift assignment ended successfully",
                data = result
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "EndEmployeeShiftAssignment");
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, "EndEmployeeShiftAssignment");
        }
    }

    /// <summary>
    /// POST api/EmployeeShiftAssignment/UpdateEmployeeShiftAssignmentStatus
    /// Activates or deactivates a shift assignment with overlap prevention.
    /// AccessID: 6003 (Shift Assignments)
    /// </summary>
    [HttpPost("UpdateEmployeeShiftAssignmentStatus")]
    public IActionResult UpdateEmployeeShiftAssignmentStatus([FromBody] UpdateEmployeeShiftAssignmentStatusRequest request)
    {
        var accessList = new[] { 6003 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Shift Assignment Management." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            if (request.AssignmentId <= 0)
                return BadRequest(new { message = "Valid positive AssignmentId is required." });

            var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
            var ipAddress = httpCtx.Connection.RemoteIpAddress?.ToString();
            var sessionUserId = APIHelper.GetActingUserId(httpCtx);

            var sp = "[dbo].[UpdateEmployeeShiftAssignmentStatus]";
            var parameters = new[]
            {
                new SqlParameter("@AssignmentID", SqlDbType.Int) { Value = request.AssignmentId },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = request.IsActive },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            return Ok(new
            {
                success = true,
                message = request.IsActive ? "Employee shift assignment activated successfully" : "Employee shift assignment deactivated successfully",
                data = result
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "UpdateEmployeeShiftAssignmentStatus");
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, "UpdateEmployeeShiftAssignmentStatus");
        }
    }

    /// <summary>
    /// POST api/EmployeeShiftAssignment/BulkAssignEmployeeShifts
    /// Bulk assigns a work shift to a list of employees.
    /// AccessID: 6003 (Shift Assignments)
    /// </summary>
    [HttpPost("BulkAssignEmployeeShifts")]
    public IActionResult BulkAssignEmployeeShifts([FromBody] BulkAssignEmployeeShiftsRequest request)
    {
        var accessList = new[] { 6003 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Shift Assignment Management." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            if (request.EmployeeIds == null || request.EmployeeIds.Count == 0)
                return BadRequest(new { message = "At least one EmployeeId must be provided." });

            if (request.ShiftId <= 0)
                return BadRequest(new { message = "Valid positive ShiftId is required." });

            if (!TryParseDate(request.EffectiveFrom, out var effectiveFrom))
                return BadRequest(new { message = "Valid EffectiveFrom date is required (YYYY-MM-DD)." });

            DateTime? effectiveTo = null;
            if (!string.IsNullOrWhiteSpace(request.EffectiveTo))
            {
                if (!TryParseDate(request.EffectiveTo, out var toDate))
                    return BadRequest(new { message = "Invalid EffectiveTo date format (YYYY-MM-DD)." });
                effectiveTo = toDate.Date;
            }

            if (effectiveTo.HasValue && effectiveTo.Value < effectiveFrom.Date)
                return BadRequest(new { message = "EffectiveTo date cannot be earlier than EffectiveFrom date." });

            var employeeIdCsv = string.Join(",", request.EmployeeIds.Where(id => id > 0).Distinct());
            if (string.IsNullOrWhiteSpace(employeeIdCsv))
                return BadRequest(new { message = "At least one valid positive EmployeeId must be provided." });

            var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
            var ipAddress = httpCtx.Connection.RemoteIpAddress?.ToString();
            var sessionUserId = APIHelper.GetActingUserId(httpCtx);

            var sp = "[dbo].[BulkAssignEmployeeShifts]";
            var parameters = new[]
            {
                new SqlParameter("@EmployeeIDs", SqlDbType.NVarChar, -1) { Value = employeeIdCsv },
                new SqlParameter("@ShiftID", SqlDbType.Int) { Value = request.ShiftId },
                new SqlParameter("@EffectiveFrom", SqlDbType.Date) { Value = effectiveFrom.Date },
                new SqlParameter("@EffectiveTo", SqlDbType.Date)
                    { Value = effectiveTo.HasValue ? (object)effectiveTo.Value : DBNull.Value },
                new SqlParameter("@AssignmentType", SqlDbType.NVarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(request.AssignmentType) ? "REGULAR" : (object)request.AssignmentType.Trim() },
                new SqlParameter("@Remarks", SqlDbType.NVarChar, 500)
                    { Value = string.IsNullOrWhiteSpace(request.Remarks) ? DBNull.Value : (object)request.Remarks.Trim() },
                new SqlParameter("@ConflictStrategy", SqlDbType.VarChar, 20)
                    { Value = string.Equals(request.ConflictStrategy, "FAIL_ALL", StringComparison.OrdinalIgnoreCase) ? "FAIL_ALL" : "SKIP" },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            return Ok(new
            {
                success = true,
                message = "Bulk shift assignment processed.",
                data = result
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "BulkAssignEmployeeShifts");
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, "BulkAssignEmployeeShifts");
        }
    }

    /// <summary>
    /// GET api/EmployeeShiftAssignment/GetEmployeeEffectiveShift?employeeId=1&attendanceDate=2026-11-01
    /// Resolves the single active work shift configuration effective for an employee on a specific calendar date.
    /// Used by Attendance Processing and Biometric Log processing.
    /// AccessID: 6003 (Shift Assignments), 6001 (Attendance Processing), 4001 (Employees)
    /// </summary>
    [HttpGet("GetEmployeeEffectiveShift")]
    public IActionResult GetEmployeeEffectiveShift([FromQuery] int? employeeId, [FromQuery] string? attendanceDate = null)
    {
        var accessList = new[] { 6003, 6001, 4001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Effective Shift lookup." });try
        {
            if (!employeeId.HasValue || employeeId.Value <= 0)
                return BadRequest(new { message = "Valid positive employeeId is required." });

            var dateToUse = DateTime.Today;
            if (!string.IsNullOrWhiteSpace(attendanceDate))
            {
                if (!TryParseDate(attendanceDate, out var parsedDate))
                    return BadRequest(new { message = "Invalid attendanceDate format (YYYY-MM-DD)." });
                dateToUse = parsedDate.Date;
            }

            var sp = "[dbo].[GetEmployeeEffectiveShift]";
            var parameters = new[]
            {
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = employeeId.Value },
                new SqlParameter("@AttendanceDate", SqlDbType.Date) { Value = dateToUse }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt.Rows.Count == 0)
                return Ok(new { success = true, hasShift = false, message = "No active work shift assigned for this date.", data = (object?)null });

            var result = APIHelper.ConvertAnonymousType(dt);
            return Ok(new { success = true, hasShift = true, data = result });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "GetEmployeeEffectiveShift");
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, "GetEmployeeEffectiveShift");
        }
    }

    /// <summary>
    /// GET api/EmployeeShiftAssignment/GetActiveEmployeeLookup?departmentId=1&searchText=John
    /// Lightweight lookup of active employees with their current active shift assignment.
    /// AccessID: 6003 (Shift Assignments), 4001 (Employees)
    /// </summary>
    [HttpGet("GetActiveEmployeeLookup")]
    public IActionResult GetActiveEmployeeLookup([FromQuery] int? departmentId = null, [FromQuery] string? searchText = null)
    {
        var accessList = new[] { 6003, 4001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Employee lookup." });try
        {
            var sp = "[dbo].[GetActiveEmployeeLookupForShiftAssignment]";
            var parameters = new[]
            {
                new SqlParameter("@DepartmentID", SqlDbType.Int)
                    { Value = departmentId.HasValue ? (object)departmentId.Value : DBNull.Value },
                new SqlParameter("@SearchText", SqlDbType.NVarChar, 100)
                    { Value = string.IsNullOrWhiteSpace(searchText) ? DBNull.Value : (object)searchText.Trim() }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            return Ok(new { success = true, data = result });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "GetActiveEmployeeLookup");
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, "GetActiveEmployeeLookup");
        }
    }
}

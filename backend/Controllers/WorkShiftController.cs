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
// Handles work shift API requests, validation, and responses.
public class WorkShiftController : ControllerBase
{
    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;
    private readonly ILogger<WorkShiftController> _logger;

    public WorkShiftController(
        DBAccess dba,
        IHttpContextAccessor httpContextAccessor,
        APIHelper apiHelper,
        ILogger<WorkShiftController> logger)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
        _logger = logger;
    }

    /// <summary>
    /// Translates database validation and constraint exceptions into safe client-facing messages.
    /// Internal details and stack traces are logged via ILogger and never exposed to the client.
    /// </summary>
    private IActionResult HandleSqlException(SqlException ex, string operationName)
    {
        _logger.LogError(ex, "SQL error in WorkShiftController.{Operation}: Code {Number}, Message: {Message}", operationName, ex.Number, ex.Message);

        switch (ex.Number)
        {
            case 55001:
                return BadRequest(new { message = "Invalid Action specified. Must be 'I' (Insert) or 'U' (Update)." });
            case 55002:
                return BadRequest(new { message = "Shift code is required." });
            case 55003:
                return BadRequest(new { message = "Shift name is required." });
            case 55004:
                return BadRequest(new { message = "Start time and end time are required." });
            case 55005:
                return BadRequest(new { message = "Break duration and grace periods cannot be negative values." });
            case 55006:
                return BadRequest(new { message = "End time must be after start time for a regular daytime shift. Enable Overnight Shift if crossing midnight." });
            case 55007:
                return BadRequest(new { message = "Gross shift duration must be greater than zero minutes." });
            case 55008:
                return BadRequest(new { message = "Break duration cannot be greater than or equal to total shift duration." });
            case 55009:
                return BadRequest(new { message = "Minimum full-day work minutes cannot exceed net scheduled shift duration." });
            case 55010:
                return BadRequest(new { message = "Minimum half-day work minutes cannot exceed minimum full-day minutes." });
            case 55011:
                return BadRequest(new { message = "At least one working day (Monday - Sunday) must be selected." });
            case 55012:
            case 55032:
                return BadRequest(new { message = "User context is required." });
            case 55013:
            case 55034:
                return Conflict(new { message = "Work shift code is already in use by an active work shift." });
            case 55014:
            case 55020:
            case 55030:
                return BadRequest(new { message = "Valid work shift ID is required." });
            case 55015:
            case 55033:
                return NotFound(new { message = "Work shift record was not found." });
            case 55031:
                return BadRequest(new { message = "Active status flag is required." });
            case 2601:
            case 2627:
                return Conflict(new { message = "A work shift with this code already exists." });
            default:
                return StatusCode(500, new { message = "An unexpected error occurred while processing the work shift request." });
        }
    }

    // Handles the generic exception workflow.
    private IActionResult HandleGenericException(Exception ex, string operationName)
    {
        _logger.LogError(ex, "Unexpected error in WorkShiftController.{Operation}: {Message}", operationName, ex.Message);
        return StatusCode(500, new { message = "An unexpected error occurred while processing the work shift request." });
    }

    // Attempts try parse time span and reports whether it succeeds.
    private static bool TryParseTimeSpan(string timeString, out TimeSpan timeSpan)
    {
        timeSpan = default;
        if (string.IsNullOrWhiteSpace(timeString))
            return false;

        var formats = new[] { "hh\\:mm\\:ss", "h\\:mm\\:ss", "hh\\:mm", "h\\:mm", "H:mm", "HH:mm", "H:mm:ss", "HH:mm:ss" };
        if (TimeSpan.TryParseExact(timeString.Trim(), formats, CultureInfo.InvariantCulture, out timeSpan))
            return true;

        if (DateTime.TryParse(timeString.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        {
            timeSpan = dt.TimeOfDay;
            return true;
        }

        return false;
    }

    /// <summary>
    /// POST api/WorkShift/InsertOrUpdateWorkShift
    /// Inserts (@Action = 'I') or updates (@Action = 'U') a work shift in dbo.GP_WorkShifts.
    /// AccessID: 4006 (Work Shift Management)
    /// </summary>
    [HttpPost("InsertOrUpdateWorkShift")]
    public IActionResult InsertOrUpdateWorkShift([FromBody] InsertOrUpdateWorkShiftRequest request)
    {
        var accessList = new[] { 4006 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Work Shift Management." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            var action = request.Action?.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(action) || (action != "I" && action != "U"))
                return BadRequest(new { message = "Action must be either 'I' (Insert) or 'U' (Update)." });

            if (action == "U")
            {
                if (!request.ShiftId.HasValue || request.ShiftId.Value <= 0)
                    return BadRequest(new { message = "Valid positive ShiftID is required for update." });
            }

            if (string.IsNullOrWhiteSpace(request.ShiftCode))
                return BadRequest(new { message = "Shift code is required." });

            var trimmedCode = request.ShiftCode.Trim().ToUpperInvariant();
            if (trimmedCode.Length > 50)
                return BadRequest(new { message = "Shift code cannot exceed 50 characters." });

            if (string.IsNullOrWhiteSpace(request.ShiftName))
                return BadRequest(new { message = "Shift name is required." });

            var trimmedName = request.ShiftName.Trim();
            if (trimmedName.Length > 150)
                return BadRequest(new { message = "Shift name cannot exceed 150 characters." });

            if (!TryParseTimeSpan(request.StartTime, out var startTimeSpan))
                return BadRequest(new { message = "Valid StartTime (HH:mm) is required." });

            if (!TryParseTimeSpan(request.EndTime, out var endTimeSpan))
                return BadRequest(new { message = "Valid EndTime (HH:mm) is required." });

            if (request.BreakDurationMinutes < 0)
                return BadRequest(new { message = "Break duration cannot be negative." });

            if (request.LateGraceMinutes < 0)
                return BadRequest(new { message = "Late grace minutes cannot be negative." });

            if (request.EarlyDepartureGraceMinutes < 0)
                return BadRequest(new { message = "Early departure grace minutes cannot be negative." });

            if (request.MinimumFullDayMinutes.HasValue && request.MinimumFullDayMinutes.Value < 0)
                return BadRequest(new { message = "Minimum full-day minutes cannot be negative." });

            if (request.MinimumHalfDayMinutes.HasValue && request.MinimumHalfDayMinutes.Value < 0)
                return BadRequest(new { message = "Minimum half-day minutes cannot be negative." });

            // Working day validation
            if (!request.IsMonday && !request.IsTuesday && !request.IsWednesday && !request.IsThursday &&
                !request.IsFriday && !request.IsSaturday && !request.IsSunday)
            {
                return BadRequest(new { message = "At least one working day (Monday - Sunday) must be selected." });
            }

            string? trimmedDescription = null;
            if (!string.IsNullOrWhiteSpace(request.Description))
            {
                trimmedDescription = request.Description.Trim();
                if (trimmedDescription.Length > 500)
                    return BadRequest(new { message = "Description cannot exceed 500 characters." });
            }

            var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
            var ipAddress = httpCtx.Connection.RemoteIpAddress?.ToString();
            var sessionUserId = APIHelper.GetActingUserId(httpCtx);

            var sp = "[dbo].[InsertOrUpdateWorkShift]";
            var parameters = new[]
            {
                new SqlParameter("@Action", SqlDbType.VarChar, 1) { Value = action },
                new SqlParameter("@ShiftID", SqlDbType.Int)
                    { Value = (action == "U" && request.ShiftId.HasValue && request.ShiftId.Value > 0) ? (object)request.ShiftId.Value : DBNull.Value },
                new SqlParameter("@ShiftCode", SqlDbType.NVarChar, 50) { Value = trimmedCode },
                new SqlParameter("@ShiftName", SqlDbType.NVarChar, 150) { Value = trimmedName },
                new SqlParameter("@Description", SqlDbType.NVarChar, 500)
                    { Value = string.IsNullOrWhiteSpace(trimmedDescription) ? DBNull.Value : (object)trimmedDescription },
                new SqlParameter("@StartTime", SqlDbType.Time) { Value = startTimeSpan },
                new SqlParameter("@EndTime", SqlDbType.Time) { Value = endTimeSpan },
                new SqlParameter("@BreakDurationMinutes", SqlDbType.Int) { Value = request.BreakDurationMinutes },
                new SqlParameter("@LateGraceMinutes", SqlDbType.Int) { Value = request.LateGraceMinutes },
                new SqlParameter("@EarlyDepartureGraceMinutes", SqlDbType.Int) { Value = request.EarlyDepartureGraceMinutes },
                new SqlParameter("@MinimumFullDayMinutes", SqlDbType.Int)
                    { Value = (request.MinimumFullDayMinutes.HasValue && request.MinimumFullDayMinutes.Value > 0) ? (object)request.MinimumFullDayMinutes.Value : DBNull.Value },
                new SqlParameter("@MinimumHalfDayMinutes", SqlDbType.Int)
                    { Value = (request.MinimumHalfDayMinutes.HasValue && request.MinimumHalfDayMinutes.Value > 0) ? (object)request.MinimumHalfDayMinutes.Value : DBNull.Value },
                new SqlParameter("@IsOvernightShift", SqlDbType.Bit) { Value = request.IsOvernightShift },
                new SqlParameter("@IsMonday", SqlDbType.Bit) { Value = request.IsMonday },
                new SqlParameter("@IsTuesday", SqlDbType.Bit) { Value = request.IsTuesday },
                new SqlParameter("@IsWednesday", SqlDbType.Bit) { Value = request.IsWednesday },
                new SqlParameter("@IsThursday", SqlDbType.Bit) { Value = request.IsThursday },
                new SqlParameter("@IsFriday", SqlDbType.Bit) { Value = request.IsFriday },
                new SqlParameter("@IsSaturday", SqlDbType.Bit) { Value = request.IsSaturday },
                new SqlParameter("@IsSunday", SqlDbType.Bit) { Value = request.IsSunday },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = request.IsActive.GetValueOrDefault(true) },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            int? returnId = request.ShiftId;
            if (dt.Rows.Count > 0 && dt.Columns.Contains("ShiftID") && dt.Rows[0]["ShiftID"] != DBNull.Value)
            {
                returnId = Convert.ToInt32(dt.Rows[0]["ShiftID"]);
            }

            return Ok(new
            {
                success = true,
                message = action == "I" ? "Work shift created successfully." : "Work shift updated successfully.",
                shiftId = returnId,
                data = result
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "InsertOrUpdateWorkShift");
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, "InsertOrUpdateWorkShift");
        }
    }

    /// <summary>
    /// GET/POST api/WorkShift/GetWorkShiftList (also Admin/GetWorkShiftList)
    /// Retrieves filtered work shift list from dbo.GP_WorkShifts.
    /// AccessID: 4006 (Work Shift Management)
    /// </summary>
    [HttpGet("GetWorkShiftList")]
    [HttpPost("GetWorkShiftList")]
    public IActionResult GetWorkShiftList(
        [FromQuery] string? searchText = null,
        [FromQuery] bool? isActive = null,
        [FromQuery] bool? isOvernightShift = null,
        [FromBody] GetWorkShiftListFilterRequest? filterBody = null)
    {
        var accessList = new[] { 4006 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Work Shift Management." });try
        {
            var effectiveSearch = !string.IsNullOrWhiteSpace(searchText) ? searchText : filterBody?.SearchText;
            var effectiveActive = isActive ?? filterBody?.IsActive;
            var effectiveOvernight = isOvernightShift ?? filterBody?.IsOvernightShift;

            var sp = "[dbo].[GetWorkShiftList]";
            var parameters = new[]
            {
                new SqlParameter("@SearchText", SqlDbType.NVarChar, 100)
                    { Value = string.IsNullOrWhiteSpace(effectiveSearch) ? DBNull.Value : (object)effectiveSearch.Trim() },
                new SqlParameter("@IsActive", SqlDbType.Bit)
                    { Value = effectiveActive.HasValue ? (object)effectiveActive.Value : DBNull.Value },
                new SqlParameter("@IsOvernightShift", SqlDbType.Bit)
                    { Value = effectiveOvernight.HasValue ? (object)effectiveOvernight.Value : DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);
            return Ok(new { success = true, data = result });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "GetWorkShiftList");
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, "GetWorkShiftList");
        }
    }

    /// <summary>
    /// GET api/WorkShift/GetWorkShiftById?shiftId=1
    /// Retrieves a single work shift by its primary key.
    /// AccessID: 4006 (Work Shift Management)
    /// </summary>
    [HttpGet("GetWorkShiftById")]
    public IActionResult GetWorkShiftById([FromQuery] int? shiftId)
    {
        var accessList = new[] { 4006 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Work Shift Management." });try
        {
            if (!shiftId.HasValue || shiftId.Value <= 0)
                return BadRequest(new { message = "Valid positive shiftId is required." });

            var sp = "[dbo].[GetWorkShiftById]";
            var parameters = new[]
            {
                new SqlParameter("@ShiftID", SqlDbType.Int) { Value = shiftId.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt.Rows.Count == 0)
                return NotFound(new { message = "Work shift record not found." });

            var result = APIHelper.ConvertAnonymousType(dt);
            return Ok(new { success = true, data = result });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "GetWorkShiftById");
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, "GetWorkShiftById");
        }
    }

    /// <summary>
    /// POST api/WorkShift/UpdateWorkShiftStatus
    /// Activates or deactivates a work shift with uniqueness check and audit logging.
    /// AccessID: 4006 (Work Shift Management)
    /// </summary>
    [HttpPost("UpdateWorkShiftStatus")]
    public IActionResult UpdateWorkShiftStatus([FromBody] UpdateWorkShiftStatusRequest request)
    {
        var accessList = new[] { 4006 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Work Shift Management." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            if (request.ShiftId <= 0)
                return BadRequest(new { message = "Valid positive ShiftId is required." });

            var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
            var ipAddress = httpCtx.Connection.RemoteIpAddress?.ToString();
            var sessionUserId = APIHelper.GetActingUserId(httpCtx);

            var sp = "[dbo].[UpdateWorkShiftStatus]";
            var parameters = new[]
            {
                new SqlParameter("@ShiftID", SqlDbType.Int) { Value = request.ShiftId },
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
                message = request.IsActive ? "Work shift activated successfully." : "Work shift deactivated successfully.",
                data = result
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "UpdateWorkShiftStatus");
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, "UpdateWorkShiftStatus");
        }
    }

    /// <summary>
    /// GET api/WorkShift/GetActiveWorkShiftLookup
    /// Lightweight canonical lookup of active work shifts for dropdown selectors (Employee setup, shift rosters, attendance).
    /// AccessID: 4006 (Work Shifts), 4001 (Employees), 6003 (Shift Assignments), 6001 (Daily Attendance), 6002 (Biometrics), 3002 (Reports), 3106 (Shift Reports), 1001 (Admin)
    /// </summary>
    [HttpGet("GetActiveWorkShiftLookup")]
    [HttpPost("GetActiveWorkShiftLookup")]
    public IActionResult GetActiveWorkShiftLookup([FromQuery] string? searchText = null)
    {
        var accessList = new[] { 4006, 4001, 6003, 6001, 6002, 3002, 3106, 1001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Work Shift lookup." });

        try
        {
            var sp = "[dbo].[GetActiveWorkShiftLookup]";
            var parameters = new[]
            {
                new SqlParameter("@SearchText", SqlDbType.NVarChar, 100)
                    { Value = string.IsNullOrWhiteSpace(searchText) ? DBNull.Value : (object)searchText.Trim() }
            };

            var dt = _dba.GetData(sp, parameters);
            var options = dt.Rows.Cast<DataRow>().Select(row =>
            {
                var id = row.Table.Columns.Contains("ShiftID") && row["ShiftID"] != DBNull.Value ? Convert.ToInt32(row["ShiftID"]) : 0;
                var code = row.Table.Columns.Contains("ShiftCode") && row["ShiftCode"] != DBNull.Value ? row["ShiftCode"]?.ToString() ?? "" : "";
                var name = row.Table.Columns.Contains("ShiftName") && row["ShiftName"] != DBNull.Value ? row["ShiftName"]?.ToString() ?? "" : "";
                var start = row.Table.Columns.Contains("StartTimeFormatted") && row["StartTimeFormatted"] != DBNull.Value ? row["StartTimeFormatted"]?.ToString() ?? "" : "";
                var end = row.Table.Columns.Contains("EndTimeFormatted") && row["EndTimeFormatted"] != DBNull.Value ? row["EndTimeFormatted"]?.ToString() ?? "" : "";
                var isOvernight = row.Table.Columns.Contains("IsOvernightShift") && row["IsOvernightShift"] != DBNull.Value && Convert.ToBoolean(row["IsOvernightShift"]);
                var isActive = !row.Table.Columns.Contains("IsActive") || row["IsActive"] == DBNull.Value || Convert.ToBoolean(row["IsActive"]);
                var workingDays = row.Table.Columns.Contains("WorkingDaysSummary") && row["WorkingDaysSummary"] != DBNull.Value ? row["WorkingDaysSummary"]?.ToString() : null;
                var breakMinutes = row.Table.Columns.Contains("BreakDurationMinutes") && row["BreakDurationMinutes"] != DBNull.Value ? Convert.ToInt32(row["BreakDurationMinutes"]) : 0;

                return new
                {
                    value = id.ToString(),
                    label = $"{code} – {name}",
                    description = $"{start} - {end}" + (isOvernight ? " (Overnight)" : ""),
                    isActive = isActive,
                    shiftID = id,
                    shiftCode = code,
                    shiftName = name,
                    startTimeFormatted = start,
                    endTimeFormatted = end,
                    isOvernightShift = isOvernight,
                    workingDaysSummary = workingDays,
                    breakDurationMinutes = breakMinutes
                };
            }).Where(o => o.shiftID > 0 && o.isActive).ToList();

            return Ok(new { success = true, data = options });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "GetActiveWorkShiftLookup");
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, "GetActiveWorkShiftLookup");
        }
    }
}

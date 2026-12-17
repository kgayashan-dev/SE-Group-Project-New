using System;
using System.Data;
using System.Data.SqlClient;
using backend.HelperClasses;
using backend.Model;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles holiday API requests, validation, and responses.
public class HolidayController : ControllerBase
{
    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;
    private readonly ILogger<HolidayController> _logger;

    public HolidayController(
        DBAccess dba, 
        IHttpContextAccessor httpContextAccessor, 
        APIHelper apiHelper,
        ILogger<HolidayController> logger)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
        _logger = logger;
    }

    /// <summary>
    /// Translates known database validation and constraint exceptions into safe client-facing messages.
    /// Internal details and stack traces are logged via ILogger and never exposed to the client.
    /// </summary>
    private IActionResult HandleSqlException(SqlException ex, string operationName)
    {
        _logger.LogError(ex, "SQL error in HolidayController.{Operation}: Code {Number}, Message: {Message}", operationName, ex.Number, ex.Message);

        switch (ex.Number)
        {
            case 54001:
                return BadRequest(new { message = "Invalid Action specified. Must be 'I' (Insert) or 'U' (Update)." });
            case 54002:
                return BadRequest(new { message = "Holiday name is required." });
            case 54003:
                return BadRequest(new { message = "Holiday date is required." });
            case 54004:
            case 54032:
                return BadRequest(new { message = "User context is required." });
            case 54005:
                return BadRequest(new { message = "Invalid HolidayType. Allowed values: PUBLIC, COMPANY, MERCANTILE, OPTIONAL, BANK." });
            case 54006:
                return BadRequest(new { message = "When IsHalfDay is enabled, HalfDayPeriod must be 'FIRST_HALF' or 'SECOND_HALF'." });
            case 54007:
            case 54034:
                return Conflict(new { message = "Holiday code is already in use." });
            case 54008:
            case 54010:
            case 54035:
            case 54037:
                return Conflict(new { message = "A holiday already exists for the selected date." });
            case 54009:
            case 54011:
            case 54036:
            case 54038:
                return Conflict(new { message = "The selected half-day period conflicts with another active holiday." });
            case 54012:
            case 54020:
            case 54030:
                return BadRequest(new { message = "Valid holiday ID is required." });
            case 54013:
            case 54033:
                return NotFound(new { message = "Holiday record was not found." });
            case 54031:
                return BadRequest(new { message = "Active status flag is required." });
            case 2601:
            case 2627:
                return Conflict(new { message = "A holiday with this code or date already exists." });
            default:
                return StatusCode(500, new { message = "An unexpected error occurred while processing the holiday request." });
        }
    }

    /// <summary>
    /// Handles unexpected exceptions by logging them internally and returning a generic client response.
    /// </summary>
    private IActionResult HandleGenericException(Exception ex, string operationName)
    {
        _logger.LogError(ex, "Unexpected error in HolidayController.{Operation}: {Message}", operationName, ex.Message);
        return StatusCode(500, new { message = "An unexpected error occurred while processing the holiday request." });
    }

    /// <summary>
    /// POST Holiday/InsertOrUpdateHoliday (also Admin/InsertOrUpdateHoliday)
    /// Inserts (@Action = 'I') or updates (@Action = 'U') a holiday in dbo.GP_Holidays.
    /// AccessID: 4005 (Holiday Management)
    /// </summary>
    [HttpPost("InsertOrUpdateHoliday")]
    public IActionResult InsertOrUpdateHoliday([FromBody] InsertOrUpdateHolidayRequest request)
    {
        var accessList = new[] { 4005 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Holiday Management." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            var action = request.Action?.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(action) || (action != "I" && action != "U"))
                return BadRequest(new { message = "Action must be either 'I' (Insert) or 'U' (Update)." });

            if (action == "U")
            {
                if (!request.HolidayId.HasValue || request.HolidayId.Value <= 0)
                    return BadRequest(new { message = "Valid positive HolidayID is required for update." });
            }

            if (string.IsNullOrWhiteSpace(request.HolidayName))
                return BadRequest(new { message = "Holiday name is required." });

            var trimmedName = request.HolidayName.Trim();
            if (trimmedName.Length > 200)
                return BadRequest(new { message = "Holiday name cannot exceed 200 characters." });

            if (string.IsNullOrWhiteSpace(request.HolidayDate) || !DateTime.TryParse(request.HolidayDate, out var parsedDate))
                return BadRequest(new { message = "Valid HolidayDate (YYYY-MM-DD) is required." });

            var trimmedType = string.IsNullOrWhiteSpace(request.HolidayType) ? "PUBLIC" : request.HolidayType.Trim().ToUpperInvariant();
            if (trimmedType != "PUBLIC" && trimmedType != "COMPANY" && trimmedType != "MERCANTILE" && trimmedType != "OPTIONAL" && trimmedType != "BANK")
                return BadRequest(new { message = "Invalid HolidayType. Allowed values: PUBLIC, COMPANY, MERCANTILE, OPTIONAL, BANK." });

            string? trimmedPeriod = null;
            if (request.IsHalfDay)
            {
                trimmedPeriod = request.HalfDayPeriod?.Trim().ToUpperInvariant();
                if (string.IsNullOrWhiteSpace(trimmedPeriod) || (trimmedPeriod != "FIRST_HALF" && trimmedPeriod != "SECOND_HALF"))
                    return BadRequest(new { message = "HalfDayPeriod must be 'FIRST_HALF' or 'SECOND_HALF' when IsHalfDay is enabled." });
            }

            string? trimmedCode = null;
            if (!string.IsNullOrWhiteSpace(request.HolidayCode))
            {
                trimmedCode = request.HolidayCode.Trim().ToUpperInvariant();
                if (trimmedCode.Length > 50)
                    return BadRequest(new { message = "Holiday code cannot exceed 50 characters." });
            }

            string? trimmedDescription = null;
            if (!string.IsNullOrWhiteSpace(request.Description))
            {
                trimmedDescription = request.Description.Trim();
                if (trimmedDescription.Length > 1000)
                    return BadRequest(new { message = "Description cannot exceed 1000 characters." });
            }

            var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
            var ipAddress = httpCtx.Connection.RemoteIpAddress?.ToString();
            var sessionUserId = APIHelper.GetActingUserId(httpCtx);

            var sp = "[dbo].[InsertOrUpdateHoliday]";
            var parameters = new[]
            {
                new SqlParameter("@Action", SqlDbType.VarChar, 1) { Value = action },
                new SqlParameter("@HolidayID", SqlDbType.Int)
                    { Value = (action == "U" && request.HolidayId.HasValue && request.HolidayId.Value > 0) ? (object)request.HolidayId.Value : DBNull.Value },
                new SqlParameter("@HolidayCode", SqlDbType.NVarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(trimmedCode) ? DBNull.Value : (object)trimmedCode },
                new SqlParameter("@HolidayName", SqlDbType.NVarChar, 200) { Value = trimmedName },
                new SqlParameter("@HolidayDate", SqlDbType.Date) { Value = parsedDate.Date },
                new SqlParameter("@HolidayType", SqlDbType.NVarChar, 50) { Value = trimmedType },
                new SqlParameter("@Description", SqlDbType.NVarChar, 1000)
                    { Value = string.IsNullOrWhiteSpace(trimmedDescription) ? DBNull.Value : (object)trimmedDescription },
                new SqlParameter("@IsHalfDay", SqlDbType.Bit) { Value = request.IsHalfDay },
                new SqlParameter("@HalfDayPeriod", SqlDbType.VarChar, 20)
                    { Value = (request.IsHalfDay && !string.IsNullOrWhiteSpace(trimmedPeriod)) ? (object)trimmedPeriod : DBNull.Value },
                new SqlParameter("@IsRecurring", SqlDbType.Bit) { Value = request.IsRecurring },
                new SqlParameter("@ApplicableYear", SqlDbType.Int)
                    { Value = (request.ApplicableYear.HasValue && request.ApplicableYear.Value > 0) ? (object)request.ApplicableYear.Value : (object)parsedDate.Year },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = request.IsActive.GetValueOrDefault(true) },
                new SqlParameter("@IsBankHoliday", SqlDbType.Bit)
                    { Value = request.IsBankHoliday.HasValue ? (object)request.IsBankHoliday.Value : DBNull.Value },
                new SqlParameter("@IsPublicHoliday", SqlDbType.Bit)
                    { Value = request.IsPublicHoliday.HasValue ? (object)request.IsPublicHoliday.Value : DBNull.Value },
                new SqlParameter("@IsMercantileHoliday", SqlDbType.Bit)
                    { Value = request.IsMercantileHoliday.HasValue ? (object)request.IsMercantileHoliday.Value : DBNull.Value },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            int? returnId = request.HolidayId;
            if (dt.Rows.Count > 0 && dt.Columns.Contains("HolidayID") && dt.Rows[0]["HolidayID"] != DBNull.Value)
            {
                returnId = Convert.ToInt32(dt.Rows[0]["HolidayID"]);
            }

            return Ok(new
            {
                success = true,
                message = action == "I" ? "Holiday created successfully." : "Holiday updated successfully.",
                holidayId = returnId,
                data = result
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(InsertOrUpdateHoliday));
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, nameof(InsertOrUpdateHoliday));
        }
    }

    /// <summary>
    /// POST Holiday/GetHolidayList (also Admin/GetHolidayList)
    /// Retrieves holidays with optional filters.
    /// AccessID: 4005 (Holiday Management)
    /// </summary>
    [HttpPost("GetHolidayList")]
    public IActionResult GetHolidayList([FromBody] HolidayListRequest? request)
    {
        var accessList = new[] { 4005, 1001, 4001, 5001, 5002 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions to view holidays." });try
        {
            DateTime? parsedDateFrom = null;
            if (!string.IsNullOrWhiteSpace(request?.DateFrom) && DateTime.TryParse(request.DateFrom, out var dFrom))
                parsedDateFrom = dFrom.Date;

            DateTime? parsedDateTo = null;
            if (!string.IsNullOrWhiteSpace(request?.DateTo) && DateTime.TryParse(request.DateTo, out var dTo))
                parsedDateTo = dTo.Date;

            var sp = "[dbo].[GetHolidayList]";
            var parameters = new[]
            {
                new SqlParameter("@SearchText", SqlDbType.NVarChar, 100)
                    { Value = string.IsNullOrWhiteSpace(request?.SearchText) ? DBNull.Value : (object)request.SearchText.Trim() },
                new SqlParameter("@ApplicableYear", SqlDbType.Int)
                    { Value = (request != null && request.ApplicableYear.HasValue && request.ApplicableYear.Value > 0) ? (object)request.ApplicableYear.Value : DBNull.Value },
                new SqlParameter("@HolidayType", SqlDbType.NVarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(request?.HolidayType) ? DBNull.Value : (object)request.HolidayType.Trim().ToUpperInvariant() },
                new SqlParameter("@IsActive", SqlDbType.Bit)
                    { Value = (request != null && request.IsActive.HasValue) ? (object)request.IsActive.Value : DBNull.Value },
                new SqlParameter("@DateFrom", SqlDbType.Date)
                    { Value = parsedDateFrom.HasValue ? (object)parsedDateFrom.Value : DBNull.Value },
                new SqlParameter("@DateTo", SqlDbType.Date)
                    { Value = parsedDateTo.HasValue ? (object)parsedDateTo.Value : DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            return Ok(new
            {
                success = true,
                count = dt.Rows.Count,
                data = result
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetHolidayList));
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, nameof(GetHolidayList));
        }
    }

    /// <summary>
    /// GET Holiday/GetHolidayById (also Admin/GetHolidayById)
    /// Retrieves a single holiday record by its HolidayID.
    /// AccessID: 4005 (Holiday Management)
    /// </summary>
    [HttpGet("GetHolidayById")]
    public IActionResult GetHolidayById([FromQuery] int holidayId)
    {
        var accessList = new[] { 4005 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Holiday Management." });if (holidayId <= 0)
            return BadRequest(new { message = "Valid positive holidayId is required." });

        try
        {
            var sp = "[dbo].[GetHolidayById]";
            var parameters = new[]
            {
                new SqlParameter("@HolidayID", SqlDbType.Int) { Value = holidayId }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt.Rows.Count == 0)
                return NotFound(new { message = $"Holiday with ID {holidayId} not found." });

            var result = APIHelper.ConvertAnonymousType(dt);
            return Ok(new
            {
                success = true,
                data = result[0]
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetHolidayById));
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, nameof(GetHolidayById));
        }
    }

    /// <summary>
    /// GET Holiday/GetActiveHolidayLookup (also Admin/GetActiveHolidayLookup)
    /// Retrieves active holidays for dropdowns, calendars, and working-day previews.
    /// Permissions: 4005, 5001, 5002, 1001, 4001, 4002
    /// </summary>
    [HttpGet("GetActiveHolidayLookup")]
    public IActionResult GetActiveHolidayLookup([FromQuery] int? year, [FromQuery] string? dateFrom, [FromQuery] string? dateTo)
    {
        var accessList = new[] { 4005, 5001, 5002, 1001, 4001, 4002 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions to access holiday lookup." });try
        {
            DateTime? parsedDateFrom = null;
            if (!string.IsNullOrWhiteSpace(dateFrom) && DateTime.TryParse(dateFrom, out var dFrom))
                parsedDateFrom = dFrom.Date;

            DateTime? parsedDateTo = null;
            if (!string.IsNullOrWhiteSpace(dateTo) && DateTime.TryParse(dateTo, out var dTo))
                parsedDateTo = dTo.Date;

            var sp = "[dbo].[GetActiveHolidayLookup]";
            var parameters = new[]
            {
                new SqlParameter("@Year", SqlDbType.Int)
                    { Value = (year.HasValue && year.Value > 0) ? (object)year.Value : DBNull.Value },
                new SqlParameter("@DateFrom", SqlDbType.Date)
                    { Value = parsedDateFrom.HasValue ? (object)parsedDateFrom.Value : DBNull.Value },
                new SqlParameter("@DateTo", SqlDbType.Date)
                    { Value = parsedDateTo.HasValue ? (object)parsedDateTo.Value : DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            return Ok(new
            {
                success = true,
                count = dt.Rows.Count,
                data = result
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetActiveHolidayLookup));
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, nameof(GetActiveHolidayLookup));
        }
    }

    /// <summary>
    /// POST Holiday/UpdateHolidayStatus (also Admin/UpdateHolidayStatus)
    /// Activates or deactivates a holiday with conflict prevention and audit logging.
    /// AccessID: 4005 (Holiday Management)
    /// </summary>
    [HttpPost("UpdateHolidayStatus")]
    public IActionResult UpdateHolidayStatus([FromBody] UpdateHolidayStatusRequest request)
    {
        var accessList = new[] { 4005 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Holiday Management." });if (request == null || request.HolidayId <= 0)
            return BadRequest(new { message = "Valid positive holidayId is required." });

        try
        {
            var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
            var ipAddress = httpCtx.Connection.RemoteIpAddress?.ToString();
            var sessionUserId = APIHelper.GetActingUserId(httpCtx);

            var sp = "[dbo].[UpdateHolidayStatus]";
            var parameters = new[]
            {
                new SqlParameter("@HolidayID", SqlDbType.Int) { Value = request.HolidayId },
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
                message = request.IsActive ? "Holiday activated successfully." : "Holiday deactivated successfully.",
                data = result
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(UpdateHolidayStatus));
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, nameof(UpdateHolidayStatus));
        }
    }

    /// <summary>
    /// POST api/Holiday/DeleteHoliday
    /// Permanently deletes a holiday from dbo.GP_Holidays if it is not within a finalized payroll period.
    /// AccessID: 4005 (Holiday Management)
    /// </summary>
    [HttpPost("DeleteHoliday")]
    public IActionResult DeleteHoliday([FromBody] DeleteHolidayRequest request)
    {
        var accessList = new[] { 4005 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Holiday Management." });
        if (request == null || request.HolidayId <= 0)
            return BadRequest(new { message = "Valid positive holidayId is required." });

        try
        {
            var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
            var ipAddress = httpCtx.Connection.RemoteIpAddress?.ToString();
            var sessionUserId = APIHelper.GetActingUserId(httpCtx);

            var parameters = new[]
            {
                new SqlParameter("@HolidayID", SqlDbType.Int) { Value = request.HolidayId },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress }
            };

            var dt = _dba.GetData("[dbo].[DeleteHoliday]", parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            return Ok(new
            {
                success = true,
                message = "Holiday deleted successfully.",
                data = result
            });
        }
        catch (SqlException ex) when (ex.Number == 54014)
        {
            return NotFound(new { success = false, message = ex.Message });
        }
        catch (SqlException ex) when (ex.Number == 54037)
        {
            return Conflict(new { success = false, message = ex.Message });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(DeleteHoliday));
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, nameof(DeleteHoliday));
        }
    }
}

using System;
using System.Collections.Generic;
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
// Handles attendance API requests, validation, and responses.
public class AttendanceController : ControllerBase
{
    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;
    private readonly ILogger<AttendanceController> _logger;

    public AttendanceController(
        DBAccess dba,
        IHttpContextAccessor httpContextAccessor,
        APIHelper apiHelper,
        ILogger<AttendanceController> logger)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
        _logger = logger;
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

    // Handles the sql exception workflow.
    private IActionResult HandleSqlException(SqlException ex, string operationName)
    {
        if (ex.Number >= 57000 && ex.Number <= 57099)
        {
            _logger.LogWarning("Business validation rejection in AttendanceController.{Operation}: Code {Number}, Message: {Message}", operationName, ex.Number, ex.Message);
        }
        else
        {
            _logger.LogError(ex, "SQL error in AttendanceController.{Operation}: Code {Number}, Message: {Message}", operationName, ex.Number, ex.Message);
        }

        switch (ex.Number)
        {
            case 57001:
                return BadRequest(new { message = "AttendanceDate is required." });
            case 57002:
                return BadRequest(new { message = "EmployeeID is invalid or does not exist." });
            case 57003:
                return BadRequest(new { message = "Valid positive AttendanceRecordID is required." });
            case 57004:
                return NotFound(new { message = "Attendance record not found." });
            case 57005:
                return BadRequest(new { message = "ReopenReason is required and cannot be empty." });
            case 57006:
                return BadRequest(new { message = "Attendance record is not finalized." });
            case 57010:
                return BadRequest(new { message = "StartDate and EndDate are required." });
            case 57011:
                return BadRequest(new { message = "EndDate cannot be earlier than StartDate." });
            case 57020:
                return Conflict(new { message = "Cannot reprocess: Attendance record is finalized. Reopen the record first with a justification reason." });
            case 57030:
                return BadRequest(new { message = "User context is required." });
            default:
                return StatusCode(500, new { message = ex.Message });
        }
    }

    // Checks whether the value meets the required conditions.
    private static bool HasValue(DataRow row, string col) =>
        row.Table.Columns.Contains(col) && row[col] != null && row[col] != DBNull.Value;

    // Returns the result produced by get int32 or default.
    private static int GetInt32OrDefault(DataRow row, string col, int defaultValue = 0) =>
        row.Table.Columns.Contains(col) && row[col] != null && row[col] != DBNull.Value
            ? Convert.ToInt32(row[col])
            : defaultValue;

    // Returns the result produced by get int32 or null.
    private static int? GetInt32OrNull(DataRow row, string col) =>
        row.Table.Columns.Contains(col) && row[col] != null && row[col] != DBNull.Value
            ? Convert.ToInt32(row[col])
            : null;

    // Returns the result produced by get int64 or default.
    private static long GetInt64OrDefault(DataRow row, string col, long defaultValue = 0) =>
        row.Table.Columns.Contains(col) && row[col] != null && row[col] != DBNull.Value
            ? Convert.ToInt64(row[col])
            : defaultValue;

    // Returns the result produced by get int64 or null.
    private static long? GetInt64OrNull(DataRow row, string col) =>
        row.Table.Columns.Contains(col) && row[col] != null && row[col] != DBNull.Value
            ? Convert.ToInt64(row[col])
            : null;

    // Returns the result produced by get boolean or default.
    private static bool GetBooleanOrDefault(DataRow row, string col, bool defaultValue = false) =>
        row.Table.Columns.Contains(col) && row[col] != null && row[col] != DBNull.Value
            ? Convert.ToBoolean(row[col])
            : defaultValue;

    // Returns the result produced by get string or null.
    private static string? GetStringOrNull(DataRow row, string col) =>
        row.Table.Columns.Contains(col) && row[col] != null && row[col] != DBNull.Value
            ? row[col].ToString()
            : null;

    // Returns the result produced by get string or default.
    private static string GetStringOrDefault(DataRow row, string col, string defaultValue = "") =>
        row.Table.Columns.Contains(col) && row[col] != null && row[col] != DBNull.Value
            ? row[col].ToString() ?? defaultValue
            : defaultValue;

    // Returns the result produced by get date string or null.
    private static string? GetDateStringOrNull(DataRow row, string col, string format) =>
        row.Table.Columns.Contains(col) && row[col] != null && row[col] != DBNull.Value
            ? Convert.ToDateTime(row[col]).ToString(format)
            : null;

    /// <summary>
    /// POST api/Attendance/ProcessDailyAttendance
    /// Reconciles biometric logs for a single date into daily attendance records.
    /// AccessID: 6001 (Daily Attendance)
    /// </summary>
    [HttpPost("ProcessDailyAttendance")]
    public IActionResult ProcessDailyAttendance([FromBody] ProcessDailyAttendanceRequest request)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        var accessList = new[] { 6001 };
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Daily Attendance Management." });if (request == null || !TryParseDate(request.AttendanceDate, out var attendanceDate))
            return BadRequest(new { message = "Valid AttendanceDate is required (YYYY-MM-DD)." });

        try
        {
            if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out var userId))
                return Unauthorized(new { message = "Authentication required." });
            var sp = "[dbo].[ProcessDailyAttendance]";
            var parameters = new[]
            {
                new SqlParameter("@AttendanceDate", SqlDbType.Date) { Value = attendanceDate.Date },
                new SqlParameter("@EmployeeID", SqlDbType.BigInt)
                    { Value = request.EmployeeId.HasValue && request.EmployeeId.Value > 0 ? (object)request.EmployeeId.Value : DBNull.Value },
                new SqlParameter("@OverwriteExisting", SqlDbType.Bit) { Value = request.OverwriteExisting ? 1 : 0 },
                new SqlParameter("@BSPUserID", SqlDbType.VarChar, 50) { Value = userId }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt != null && dt.Rows.Count > 0)
            {
                var row = dt.Rows[0];
                var summary = new
                {
                    totalEmployees = GetInt32OrDefault(row, "TotalEmployees"),
                    processedCount = GetInt32OrDefault(row, "ProcessedCount"),
                    presentCount = GetInt32OrDefault(row, "PresentCount"),
                    lateCount = GetInt32OrDefault(row, "LateCount"),
                    earlyDepartureCount = GetInt32OrDefault(row, "EarlyDepartureCount"),
                    absentCount = GetInt32OrDefault(row, "AbsentCount"),
                    onLeaveCount = GetInt32OrDefault(row, "OnLeaveCount"),
                    holidayCount = GetInt32OrDefault(row, "HolidayCount"),
                    incompletePunchCount = GetInt32OrDefault(row, "IncompletePunchCount"),
                    skippedFinalizedCount = GetInt32OrDefault(row, "SkippedFinalizedCount"),
                    executionDurationMs = GetInt32OrDefault(row, "ExecutionDurationMs")
                };

                return Ok(new
                {
                    success = true,
                    message = $"Processed attendance for {attendanceDate:yyyy-MM-dd}: {summary.processedCount} processed, {summary.presentCount} present, {summary.lateCount} late, {summary.absentCount} absent, {summary.skippedFinalizedCount} skipped finalized.",
                    data = summary
                });
            }

            return Ok(new { success = true, message = "Attendance processing completed." });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(ProcessDailyAttendance));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in AttendanceController.ProcessDailyAttendance: {Message}", ex.Message);
            return StatusCode(500, new { message = "An error occurred while processing daily attendance." });
        }
    }

    /// <summary>
    /// POST api/Attendance/ProcessAttendanceDateRange
    /// Processes attendance across a date range (e.g. for payroll period reconciliation).
    /// AccessID: 6001 (Daily Attendance)
    /// </summary>
    [HttpPost("ProcessAttendanceDateRange")]
    public IActionResult ProcessAttendanceDateRange([FromBody] ProcessAttendanceDateRangeRequest request)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        var accessList = new[] { 6001 };
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Daily Attendance Management." });if (request == null || !TryParseDate(request.StartDate, out var startDate) || !TryParseDate(request.EndDate, out var endDate))
            return BadRequest(new { message = "Valid StartDate and EndDate are required (YYYY-MM-DD)." });

        if (endDate < startDate)
            return BadRequest(new { message = "EndDate cannot be earlier than StartDate." });

        try
        {
            if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out var userId))
                return Unauthorized(new { message = "Authentication required." });
            var sp = "[dbo].[ProcessAttendanceDateRange]";
            var parameters = new[]
            {
                new SqlParameter("@StartDate", SqlDbType.Date) { Value = startDate.Date },
                new SqlParameter("@EndDate", SqlDbType.Date) { Value = endDate.Date },
                new SqlParameter("@DepartmentID", SqlDbType.Int)
                    { Value = request.DepartmentId.HasValue && request.DepartmentId.Value > 0 ? (object)request.DepartmentId.Value : DBNull.Value },
                new SqlParameter("@OverwriteExisting", SqlDbType.Bit) { Value = request.OverwriteExisting ? 1 : 0 },
                new SqlParameter("@BSPUserID", SqlDbType.VarChar, 50) { Value = userId }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt != null && dt.Rows.Count > 0)
            {
                var row = dt.Rows[0];
                var summary = new
                {
                    startDate = GetDateStringOrNull(row, "StartDate", "yyyy-MM-dd") ?? startDate.ToString("yyyy-MM-dd"),
                    endDate = GetDateStringOrNull(row, "EndDate", "yyyy-MM-dd") ?? endDate.ToString("yyyy-MM-dd"),
                    totalDaysProcessed = GetInt32OrDefault(row, "TotalDaysProcessed"),
                    totalEmployeeDaysProcessed = GetInt32OrDefault(row, "TotalEmployeeDaysProcessed"),
                    skippedFinalizedCount = GetInt32OrDefault(row, "SkippedFinalizedCount")
                };

                return Ok(new
                {
                    success = true,
                    message = $"Date range processing complete: {summary.totalDaysProcessed} days, {summary.totalEmployeeDaysProcessed} employee-day records processed.",
                    data = summary
                });
            }

            return Ok(new { success = true, message = "Date range processing completed." });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(ProcessAttendanceDateRange));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in AttendanceController.ProcessAttendanceDateRange: {Message}", ex.Message);
            return StatusCode(500, new { message = "An error occurred during date range processing." });
        }
    }

    /// <summary>
    /// POST api/Attendance/ReprocessEmployeeAttendance
    /// Force-reprocesses attendance for a specific employee on a single date.
    /// AccessID: 6001 (Daily Attendance)
    /// </summary>
    [HttpPost("ReprocessEmployeeAttendance")]
    public IActionResult ReprocessEmployeeAttendance([FromBody] ReprocessEmployeeAttendanceRequest request)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        var accessList = new[] { 6001 };
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Daily Attendance Management." });if (request == null || request.EmployeeId <= 0 || !TryParseDate(request.AttendanceDate, out var attendanceDate))
            return BadRequest(new { message = "Valid EmployeeId and AttendanceDate are required." });

        try
        {
            if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out var userId))
                return Unauthorized(new { message = "Authentication required." });
            var sp = "[dbo].[ReprocessEmployeeAttendance]";
            var parameters = new[]
            {
                new SqlParameter("@EmployeeID", SqlDbType.BigInt) { Value = request.EmployeeId },
                new SqlParameter("@AttendanceDate", SqlDbType.Date) { Value = attendanceDate.Date },
                new SqlParameter("@ForceOverwrite", SqlDbType.Bit) { Value = request.ForceOverwrite ? 1 : 0 },
                new SqlParameter("@BSPUserID", SqlDbType.VarChar, 50) { Value = userId }
            };

            var ds = _dba.GetDataSet(sp, parameters);
            // Table 0 is summary; Table 1 is updated record row
            if (ds != null && ds.Tables.Count > 1 && ds.Tables[1].Rows.Count > 0)
            {
                var record = MapAttendanceRecord(ds.Tables[1].Rows[0]);
                return Ok(new
                {
                    success = true,
                    message = $"Attendance reprocessed successfully for {record.EmployeeName} ({attendanceDate:yyyy-MM-dd}): Status is now {record.AttendanceStatus}.",
                    data = record
                });
            }

            return Ok(new { success = true, message = "Attendance reprocessed successfully." });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(ReprocessEmployeeAttendance));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in AttendanceController.ReprocessEmployeeAttendance: {Message}", ex.Message);
            return StatusCode(500, new { message = "An error occurred while reprocessing employee attendance." });
        }
    }

    /// <summary>
    /// GET api/Attendance/GetDailyAttendanceList
    /// Returns KPI summary and paginated attendance records for a specific date with filters.
    /// AccessID: 6001 (Daily Attendance)
    /// </summary>
    [HttpGet("GetDailyAttendanceList")]
    public IActionResult GetDailyAttendanceList(
        [FromQuery] string attendanceDate,
        [FromQuery] int? departmentId,
        [FromQuery] int? shiftId,
        [FromQuery] string? attendanceStatus,
        [FromQuery] bool? isFinalized,
        [FromQuery] string? searchText,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 50)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        var accessList = new[] { 6001 };
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Daily Attendance Management." });if (!TryParseDate(attendanceDate, out var parsedDate))
            return BadRequest(new { message = "Valid AttendanceDate is required (YYYY-MM-DD)." });

        int normalizedPageNumber = pageNumber < 1 ? 1 : pageNumber;
        int normalizedPageSize = pageSize < 1 ? 50 : (pageSize > 500 ? 500 : pageSize);

        try
        {
            var sp = "[dbo].[GetDailyAttendanceList]";
            var parameters = new[]
            {
                new SqlParameter("@AttendanceDate", SqlDbType.Date) { Value = parsedDate.Date },
                new SqlParameter("@DepartmentID", SqlDbType.Int)
                    { Value = departmentId.HasValue && departmentId.Value > 0 ? (object)departmentId.Value : DBNull.Value },
                new SqlParameter("@ShiftID", SqlDbType.Int)
                    { Value = shiftId.HasValue && shiftId.Value > 0 ? (object)shiftId.Value : DBNull.Value },
                new SqlParameter("@AttendanceStatus", SqlDbType.VarChar, 30)
                    { Value = string.IsNullOrWhiteSpace(attendanceStatus) || attendanceStatus.Trim().ToUpperInvariant() == "ALL" ? DBNull.Value : (object)attendanceStatus.Trim() },
                new SqlParameter("@IsFinalized", SqlDbType.Bit)
                    { Value = isFinalized.HasValue ? (object)isFinalized.Value : DBNull.Value },
                new SqlParameter("@SearchText", SqlDbType.NVarChar, 100)
                    { Value = string.IsNullOrWhiteSpace(searchText) ? DBNull.Value : (object)searchText.Trim() },
                new SqlParameter("@PageNumber", SqlDbType.Int) { Value = normalizedPageNumber },
                new SqlParameter("@PageSize", SqlDbType.Int) { Value = normalizedPageSize }
            };

            var ds = _dba.GetDataSet(sp, parameters);
            var summary = new DailyAttendanceSummaryDTO();
            var records = new List<DailyAttendanceRecordDTO>();

            if (ds != null && ds.Tables.Count > 0 && ds.Tables[0].Rows.Count > 0)
            {
                var sRow = ds.Tables[0].Rows[0];
                summary.TotalCount = HasValue(sRow, "TotalRecords")
                    ? GetInt32OrDefault(sRow, "TotalRecords")
                    : GetInt32OrDefault(sRow, "TotalCount");
                summary.PresentCount = GetInt32OrDefault(sRow, "PresentCount");
                summary.LateCount = GetInt32OrDefault(sRow, "LateCount");
                summary.EarlyDepartureCount = GetInt32OrDefault(sRow, "EarlyDepartureCount");
                summary.AbsentCount = GetInt32OrDefault(sRow, "AbsentCount");
                summary.OnLeaveCount = GetInt32OrDefault(sRow, "OnLeaveCount");
                summary.HolidayCount = GetInt32OrDefault(sRow, "HolidayCount");
                summary.IncompletePunchCount = HasValue(sRow, "IncompleteCount")
                    ? GetInt32OrDefault(sRow, "IncompleteCount")
                    : GetInt32OrDefault(sRow, "IncompletePunchCount");
                summary.FinalizedCount = GetInt32OrDefault(sRow, "FinalizedCount");
            }

            if (ds != null && ds.Tables.Count > 1)
            {
                var actorMap = APIHelper.ResolveActorDisplayNames(
                    ds.Tables[1].Rows.Cast<DataRow>().SelectMany(r => new[] { GetStringOrNull(r, "FinalizedBy"), GetStringOrNull(r, "ReopenedBy") }));
                foreach (DataRow row in ds.Tables[1].Rows)
                {
                    records.Add(MapAttendanceRecord(row, actorMap));
                }
            }

            return Ok(new
            {
                success = true,
                data = new DailyAttendanceResponse
                {
                    Summary = summary,
                    Records = records,
                    PageNumber = normalizedPageNumber,
                    PageSize = normalizedPageSize
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in AttendanceController.GetDailyAttendanceList: {Message}", ex.Message);
            return StatusCode(500, new { message = "An error occurred while retrieving attendance records." });
        }
    }

    /// <summary>
    /// GET api/Attendance/GetAttendanceRecordById
    /// Returns full details of an attendance record plus related biometric punch logs within the shift window.
    /// AccessID: 6001 (Daily Attendance)
    /// </summary>
    [HttpGet("GetAttendanceRecordById")]
    public IActionResult GetAttendanceRecordById([FromQuery] long attendanceRecordId)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        var accessList = new[] { 6001 };
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Daily Attendance Management." });if (attendanceRecordId <= 0)
            return BadRequest(new { message = "Valid positive attendanceRecordId is required." });

        try
        {
            var sp = "[dbo].[GetAttendanceRecordById]";
            var parameters = new[]
            {
                new SqlParameter("@AttendanceRecordID", SqlDbType.BigInt) { Value = attendanceRecordId }
            };

            var ds = _dba.GetDataSet(sp, parameters);
            if (ds == null || ds.Tables.Count == 0 || ds.Tables[0].Rows.Count == 0)
                return NotFound(new { message = "Attendance record not found." });

            var record = MapAttendanceRecord(ds.Tables[0].Rows[0]);
            var punches = new List<BiometricLogItemDTO>();

            if (ds.Tables.Count > 1)
            {
                foreach (DataRow row in ds.Tables[1].Rows)
                {
                    punches.Add(new BiometricLogItemDTO
                    {
                        LogID = HasValue(row, "BiometricLogID")
                            ? GetInt64OrDefault(row, "BiometricLogID")
                            : GetInt64OrDefault(row, "LogID"),
                        SourceRecordID = GetStringOrNull(row, "SourceRecordID"),
                        BiometricEmployeeCode = GetStringOrDefault(row, "BiometricEmployeeCode"),
                        PunchTime = GetDateStringOrNull(row, "PunchTime", "yyyy-MM-dd HH:mm:ss") ?? string.Empty,
                        PunchType = GetStringOrNull(row, "PunchType"),
                        DeviceID = GetStringOrNull(row, "DeviceID"),
                        DeviceName = GetStringOrNull(row, "DeviceName"),
                        Location = GetStringOrNull(row, "LocationName") ?? GetStringOrNull(row, "Location"),
                        VerificationMethod = GetStringOrNull(row, "VerificationMethod"),
                        IsProcessed = GetBooleanOrDefault(row, "IsProcessed")
                    });
                }
            }

            return Ok(new
            {
                success = true,
                data = new AttendanceRecordDetailResponse
                {
                    Record = record,
                    RelatedPunches = punches
                }
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetAttendanceRecordById));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in AttendanceController.GetAttendanceRecordById: {Message}", ex.Message);
            return StatusCode(500, new { message = "An error occurred while retrieving attendance details." });
        }
    }

    /// <summary>
    /// GET api/Attendance/GetEmployeeAttendanceHistory
    /// Returns historical attendance records for an employee across a date range.
    /// AccessID: 6001 (Daily Attendance)
    /// </summary>
    [HttpGet("GetEmployeeAttendanceHistory")]
    public IActionResult GetEmployeeAttendanceHistory(
        [FromQuery] long employeeId,
        [FromQuery] string? startDate,
        [FromQuery] string? endDate,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 31)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        var accessList = new[] { 6001 };
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Daily Attendance Management." });if (employeeId <= 0)
            return BadRequest(new { message = "Valid EmployeeId is required." });

        try
        {
            var sp = "[dbo].[GetEmployeeAttendanceHistory]";
            var parameters = new List<SqlParameter>
            {
                new SqlParameter("@EmployeeID", SqlDbType.BigInt) { Value = employeeId }
            };

            if (TryParseDate(startDate, out var parsedStart))
                parameters.Add(new SqlParameter("@StartDate", SqlDbType.Date) { Value = parsedStart.Date });
            else
                parameters.Add(new SqlParameter("@StartDate", SqlDbType.Date) { Value = DBNull.Value });

            if (TryParseDate(endDate, out var parsedEnd))
                parameters.Add(new SqlParameter("@EndDate", SqlDbType.Date) { Value = parsedEnd.Date });
            else
                parameters.Add(new SqlParameter("@EndDate", SqlDbType.Date) { Value = DBNull.Value });

            parameters.Add(new SqlParameter("@PageNumber", SqlDbType.Int) { Value = pageNumber < 1 ? 1 : pageNumber });
            parameters.Add(new SqlParameter("@PageSize", SqlDbType.Int) { Value = pageSize < 1 ? 31 : pageSize });

            var dt = _dba.GetData(sp, parameters.ToArray());

            var list = new List<DailyAttendanceRecordDTO>();
            int totalCount = 0;

            if (dt != null && dt.Rows.Count > 0)
            {
                totalCount = GetInt32OrDefault(dt.Rows[0], "TotalCount");
                var actorMap = APIHelper.ResolveActorDisplayNames(
                    dt.Rows.Cast<DataRow>().SelectMany(r => new[] { GetStringOrNull(r, "FinalizedBy"), GetStringOrNull(r, "ReopenedBy") }));
                foreach (DataRow row in dt.Rows)
                {
                    list.Add(MapAttendanceRecord(row, actorMap));
                }
            }

            return Ok(new
            {
                success = true,
                totalCount,
                data = list,
                pageNumber,
                pageSize
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in AttendanceController.GetEmployeeAttendanceHistory: {Message}", ex.Message);
            return StatusCode(500, new { message = "An error occurred while retrieving attendance history." });
        }
    }

    /// <summary>
    /// POST api/Attendance/FinalizeAttendanceRecords
    /// Finalizes attendance records across a date range, locking them against accidental re-calculation.
    /// AccessID: 6001 (Daily Attendance)
    /// </summary>
    [HttpPost("FinalizeAttendanceRecords")]
    public IActionResult FinalizeAttendanceRecords([FromBody] FinalizeAttendanceRequest request)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        var accessList = new[] { 6001 };
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Daily Attendance Management." });if (request == null || !TryParseDate(request.StartDate, out var startDate) || !TryParseDate(request.EndDate, out var endDate))
            return BadRequest(new { message = "Valid StartDate and EndDate are required (YYYY-MM-DD)." });

        if (endDate < startDate)
            return BadRequest(new { message = "EndDate cannot be earlier than StartDate." });

        try
        {
            if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out var userId))
                return Unauthorized(new { message = "Authentication required." });
            var sp = "[dbo].[FinalizeAttendanceRecords]";
            var parameters = new[]
            {
                new SqlParameter("@StartDate", SqlDbType.Date) { Value = startDate.Date },
                new SqlParameter("@EndDate", SqlDbType.Date) { Value = endDate.Date },
                new SqlParameter("@EmployeeID", SqlDbType.BigInt)
                    { Value = request.EmployeeId.HasValue && request.EmployeeId.Value > 0 ? (object)request.EmployeeId.Value : DBNull.Value },
                new SqlParameter("@DepartmentID", SqlDbType.Int)
                    { Value = request.DepartmentId.HasValue && request.DepartmentId.Value > 0 ? (object)request.DepartmentId.Value : DBNull.Value },
                new SqlParameter("@BSPUserID", SqlDbType.VarChar, 50) { Value = userId }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt != null && dt.Rows.Count > 0)
            {
                var row = dt.Rows[0];
                int finalized = GetInt32OrDefault(row, "FinalizedCount");
                int already = GetInt32OrDefault(row, "AlreadyFinalizedCount");

                return Ok(new
                {
                    success = true,
                    message = $"Finalization completed: {finalized} record(s) finalized ({already} already finalized).",
                    data = new { finalizedCount = finalized, alreadyFinalizedCount = already }
                });
            }

            return Ok(new { success = true, message = "Finalization completed." });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(FinalizeAttendanceRecords));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in AttendanceController.FinalizeAttendanceRecords: {Message}", ex.Message);
            return StatusCode(500, new { message = "An error occurred while finalizing attendance records." });
        }
    }

    /// <summary>
    /// POST api/Attendance/ReopenAttendanceRecord
    /// Reopens a finalized attendance record with mandatory audit reason.
    /// AccessID: 6001 (Daily Attendance)
    /// </summary>
    [HttpPost("ReopenAttendanceRecord")]
    public IActionResult ReopenAttendanceRecord([FromBody] ReopenAttendanceRequest request)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        var accessList = new[] { 6001 };
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Daily Attendance Management." });if (request == null || request.AttendanceRecordId <= 0)
            return BadRequest(new { message = "Valid positive AttendanceRecordId is required." });

        if (string.IsNullOrWhiteSpace(request.ReopenReason))
            return BadRequest(new { message = "ReopenReason is mandatory to audit this action." });

        try
        {
            if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out var userId))
                return Unauthorized(new { message = "Authentication required." });
            var sp = "[dbo].[ReopenAttendanceRecord]";
            var parameters = new[]
            {
                new SqlParameter("@AttendanceRecordID", SqlDbType.BigInt) { Value = request.AttendanceRecordId },
                new SqlParameter("@ReopenReason", SqlDbType.NVarChar, 500) { Value = request.ReopenReason.Trim() },
                new SqlParameter("@BSPUserID", SqlDbType.VarChar, 50) { Value = userId }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt != null && dt.Rows.Count > 0)
            {
                var record = MapAttendanceRecord(dt.Rows[0]);
                return Ok(new
                {
                    success = true,
                    message = $"Attendance record for {record.EmployeeName} on {record.AttendanceDate} reopened successfully.",
                    data = record
                });
            }

            return Ok(new { success = true, message = "Record reopened successfully." });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(ReopenAttendanceRecord));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in AttendanceController.ReopenAttendanceRecord: {Message}", ex.Message);
            return StatusCode(500, new { message = "An error occurred while reopening the attendance record." });
        }
    }

    // Converts data through map attendance record into the expected format.
    private static DailyAttendanceRecordDTO MapAttendanceRecord(DataRow row, IReadOnlyDictionary<string, string>? actorMap = null)
    {
        var recId = HasValue(row, "AttendanceRecordID")
            ? GetInt64OrDefault(row, "AttendanceRecordID")
            : GetInt64OrDefault(row, "RecordID");

        var scheduledStart = GetStringOrNull(row, "ScheduledStartTimeFormatted") ?? GetStringOrNull(row, "ScheduledStartTime");
        var scheduledEnd = GetStringOrNull(row, "ScheduledEndTimeFormatted") ?? GetStringOrNull(row, "ScheduledEndTime");

        return new DailyAttendanceRecordDTO
        {
            AttendanceRecordID = recId,
            RecordID = GetStringOrNull(row, "RecordID") ?? recId.ToString(),
            EmployeeID = GetInt64OrDefault(row, "EmployeeID"),
            EmployeeNumber = GetStringOrDefault(row, "EmployeeNumber"),
            EmployeeName = GetStringOrDefault(row, "EmployeeName"),
            BiometricEmployeeCode = GetStringOrNull(row, "BiometricEmployeeCode"),
            DepartmentID = GetInt32OrNull(row, "DepartmentID"),
            DepartmentName = GetStringOrNull(row, "DepartmentName"),
            ShiftID = GetInt32OrNull(row, "ShiftID"),
            ShiftCode = GetStringOrNull(row, "ShiftCode"),
            ShiftName = GetStringOrNull(row, "ShiftName"),
            AttendanceDate = GetDateStringOrNull(row, "AttendanceDate", "yyyy-MM-dd") ?? string.Empty,
            ScheduledStartTime = scheduledStart,
            ScheduledEndTime = scheduledEnd,
            IsOvernightShift = GetBooleanOrDefault(row, "IsOvernightShift"),
            FirstCheckIn = GetDateStringOrNull(row, "FirstCheckIn", "yyyy-MM-dd HH:mm:ss"),
            LastCheckOut = GetDateStringOrNull(row, "LastCheckOut", "yyyy-MM-dd HH:mm:ss"),
            WorkedMinutes = GetInt32OrDefault(row, "WorkedMinutes"),
            LateMinutes = GetInt32OrDefault(row, "LateMinutes"),
            EarlyDepartureMinutes = GetInt32OrDefault(row, "EarlyDepartureMinutes"),
            OvertimeMinutes = GetInt32OrDefault(row, "OvertimeMinutes"),
            AttendanceStatus = GetStringOrDefault(row, "AttendanceStatus"),
            LeaveRequestID = GetInt64OrNull(row, "LeaveRequestID"),
            LeaveRequestNumber = GetStringOrNull(row, "LeaveRequestNumber"),
            LeaveTypeName = GetStringOrNull(row, "LeaveTypeName"),
            HolidayID = GetInt32OrNull(row, "HolidayID"),
            HolidayName = GetStringOrNull(row, "HolidayName"),
            IsFinalized = GetBooleanOrDefault(row, "IsFinalized"),
            FinalizedDate = GetDateStringOrNull(row, "FinalizedDate", "yyyy-MM-dd HH:mm:ss"),
            FinalizedBy = APIHelper.ResolveActorDisplayName(GetStringOrNull(row, "FinalizedBy"), actorMap),
            ReopenedDate = GetDateStringOrNull(row, "ReopenedDate", "yyyy-MM-dd HH:mm:ss"),
            ReopenedBy = APIHelper.ResolveActorDisplayName(GetStringOrNull(row, "ReopenedBy"), actorMap),
            ReopenReason = GetStringOrNull(row, "ReopenReason"),
            Remarks = GetStringOrNull(row, "Remarks"),
            TotalRecords = GetInt32OrDefault(row, "FilteredCount") > 0 ? GetInt32OrDefault(row, "FilteredCount") : GetInt32OrDefault(row, "TotalRecords")
        };
    }
}

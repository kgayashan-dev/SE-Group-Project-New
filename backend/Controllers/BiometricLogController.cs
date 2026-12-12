using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using backend.HelperClasses;
using backend.Model;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles biometric log API requests, validation, and responses.
public class BiometricLogController : ControllerBase
{
    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;
    private readonly ILogger<BiometricLogController> _logger;

    public BiometricLogController(
        DBAccess dba,
        IHttpContextAccessor httpContextAccessor,
        APIHelper apiHelper,
        ILogger<BiometricLogController> logger)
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

    /// <summary>
    /// POST api/BiometricLog/ImportBiometricPunchLogs
    /// Imports a batch of biometric punch log records idempotently into dbo.GP_BiometricLogs.
    /// AccessID: 6002 (Biometric Punch Logs)
    /// </summary>
    [HttpPost("ImportBiometricPunchLogs")]
    public IActionResult ImportBiometricPunchLogs([FromBody] ImportBiometricPunchLogsRequest request)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        var accessList = new[] { 6002 };
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Biometric Log Management." });if (request == null || request.Punches == null || request.Punches.Count == 0)
            return BadRequest(new { message = "At least one biometric punch item is required." });

        try
        {
            var userId = APIHelper.GetActingUserId(httpCtx);
            var punchesJson = JsonSerializer.Serialize(request.Punches);

            var sp = "[dbo].[ImportBiometricPunchLogs]";
            var parameters = new[]
            {
                new SqlParameter("@PunchesJson", SqlDbType.NVarChar, -1) { Value = punchesJson },
                new SqlParameter("@BSPUserID", SqlDbType.VarChar, 50) { Value = userId }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt != null && dt.Rows.Count > 0)
            {
                var row = dt.Rows[0];
                int totalCount = row.Table.Columns.Contains("TotalCount")
                    ? Convert.ToInt32(row["TotalCount"])
                    : (row.Table.Columns.Contains("TotalReceived") ? Convert.ToInt32(row["TotalReceived"]) : 0);
                int insertedCount = row.Table.Columns.Contains("InsertedCount") ? Convert.ToInt32(row["InsertedCount"]) : 0;
                int duplicateCount = row.Table.Columns.Contains("DuplicateCount")
                    ? Convert.ToInt32(row["DuplicateCount"])
                    : (row.Table.Columns.Contains("SkippedDuplicateCount") ? Convert.ToInt32(row["SkippedDuplicateCount"]) : 0);
                int unmatchedCount = row.Table.Columns.Contains("UnmatchedCount") ? Convert.ToInt32(row["UnmatchedCount"]) : 0;
                int matchedCount = row.Table.Columns.Contains("MatchedCount")
                    ? Convert.ToInt32(row["MatchedCount"])
                    : Math.Max(0, insertedCount - unmatchedCount);

                var response = new ImportBiometricPunchLogsResponse
                {
                    TotalReceived = totalCount,
                    InsertedCount = insertedCount,
                    SkippedDuplicateCount = duplicateCount,
                    MatchedCount = matchedCount,
                    UnmatchedCount = unmatchedCount
                };

                return Ok(new
                {
                    success = true,
                    message = $"Import completed: {response.InsertedCount} inserted, {response.SkippedDuplicateCount} duplicates skipped, {response.UnmatchedCount} unmatched codes.",
                    data = response
                });
            }

            return Ok(new { success = true, message = "Import completed." });
        }
        catch (SqlException ex)
        {
            _logger.LogError(ex, "SQL error in BiometricLogController.ImportBiometricPunchLogs: {Message}", ex.Message);
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in BiometricLogController.ImportBiometricPunchLogs: {Message}", ex.Message);
            return StatusCode(500, new { message = "An error occurred while importing biometric punches." });
        }
    }

    /// <summary>
    /// GET api/BiometricLog/GetBiometricPunchLogList
    /// Retrieves paginated biometric punch logs with employee matching details.
    /// AccessID: 6002 (Biometric Punch Logs)
    /// </summary>
    [HttpGet("GetBiometricPunchLogList")]
    public IActionResult GetBiometricPunchLogList(
        [FromQuery] string? startDate,
        [FromQuery] string? endDate,
        [FromQuery] string? employeeCode,
        [FromQuery] bool? isProcessed,
        [FromQuery] bool? isMatched,
        [FromQuery] string? searchText,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 50)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        var accessList = new[] { 6002 };
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Biometric Log Management." });try
        {
            var sp = "[dbo].[GetBiometricPunchLogList]";
            var parameters = new List<SqlParameter>();

            if (TryParseDate(startDate, out var parsedStartDate))
                parameters.Add(new SqlParameter("@StartDate", SqlDbType.Date) { Value = parsedStartDate.Date });
            else
                parameters.Add(new SqlParameter("@StartDate", SqlDbType.Date) { Value = DBNull.Value });

            if (TryParseDate(endDate, out var parsedEndDate))
                parameters.Add(new SqlParameter("@EndDate", SqlDbType.Date) { Value = parsedEndDate.Date });
            else
                parameters.Add(new SqlParameter("@EndDate", SqlDbType.Date) { Value = DBNull.Value });

            parameters.Add(new SqlParameter("@BiometricEmployeeCode", SqlDbType.VarChar, 50)
                { Value = string.IsNullOrWhiteSpace(employeeCode) ? DBNull.Value : (object)employeeCode.Trim() });
            parameters.Add(new SqlParameter("@IsProcessed", SqlDbType.Bit)
                { Value = isProcessed.HasValue ? (object)isProcessed.Value : DBNull.Value });
            parameters.Add(new SqlParameter("@IsMatchedOnly", SqlDbType.Bit)
                { Value = isMatched.HasValue ? (object)isMatched.Value : DBNull.Value });
            parameters.Add(new SqlParameter("@SearchText", SqlDbType.NVarChar, 100)
                { Value = string.IsNullOrWhiteSpace(searchText) ? DBNull.Value : (object)searchText.Trim() });
            parameters.Add(new SqlParameter("@PageNumber", SqlDbType.Int)
                { Value = pageNumber < 1 ? 1 : pageNumber });
            parameters.Add(new SqlParameter("@PageSize", SqlDbType.Int)
                { Value = pageSize < 1 ? 50 : pageSize });

            var dt = _dba.GetData(sp, parameters.ToArray());

            var list = new List<BiometricLogItemDTO>();
            int totalCount = 0;

            if (dt != null && dt.Rows.Count > 0)
            {
                totalCount = dt.Rows[0].Table.Columns.Contains("TotalRecords")
                    ? Convert.ToInt32(dt.Rows[0]["TotalRecords"])
                    : (dt.Rows[0].Table.Columns.Contains("TotalCount") ? Convert.ToInt32(dt.Rows[0]["TotalCount"]) : dt.Rows.Count);

                foreach (DataRow row in dt.Rows)
                {
                    list.Add(new BiometricLogItemDTO
                    {
                        LogID = row.Table.Columns.Contains("BiometricLogID")
                            ? Convert.ToInt64(row["BiometricLogID"])
                            : Convert.ToInt64(row["LogID"]),
                        SourceRecordID = row.Table.Columns.Contains("SourceRecordID") && row["SourceRecordID"] != DBNull.Value ? row["SourceRecordID"].ToString() : null,
                        BiometricEmployeeCode = row["BiometricEmployeeCode"]?.ToString() ?? string.Empty,
                        EmployeeID = row.Table.Columns.Contains("EmployeeID") && row["EmployeeID"] != DBNull.Value ? Convert.ToInt64(row["EmployeeID"]) : null,
                        EmployeeNumber = row.Table.Columns.Contains("EmployeeNumber") && row["EmployeeNumber"] != DBNull.Value ? row["EmployeeNumber"].ToString() : null,
                        EmployeeName = row.Table.Columns.Contains("EmployeeName") && row["EmployeeName"] != DBNull.Value ? row["EmployeeName"].ToString() : null,
                        PunchTime = Convert.ToDateTime(row["PunchTime"]).ToString("yyyy-MM-dd HH:mm:ss"),
                        PunchType = row.Table.Columns.Contains("PunchType") && row["PunchType"] != DBNull.Value ? row["PunchType"].ToString() : null,
                        DeviceID = row.Table.Columns.Contains("DeviceID") && row["DeviceID"] != DBNull.Value ? row["DeviceID"].ToString() : null,
                        DeviceName = row.Table.Columns.Contains("DeviceName") && row["DeviceName"] != DBNull.Value ? row["DeviceName"].ToString() : null,
                        Location = row.Table.Columns.Contains("LocationName") && row["LocationName"] != DBNull.Value
                            ? row["LocationName"].ToString()
                            : (row.Table.Columns.Contains("Location") && row["Location"] != DBNull.Value ? row["Location"].ToString() : null),
                        VerificationMethod = row.Table.Columns.Contains("VerificationMethod") && row["VerificationMethod"] != DBNull.Value ? row["VerificationMethod"].ToString() : null,
                        IsProcessed = Convert.ToBoolean(row["IsProcessed"]),
                        ProcessedTime = row.Table.Columns.Contains("ProcessedTime") && row["ProcessedTime"] != DBNull.Value ? Convert.ToDateTime(row["ProcessedTime"]).ToString("yyyy-MM-dd HH:mm:ss") : null,
                        ProcessingErrorMessage = row.Table.Columns.Contains("ProcessingMessage") && row["ProcessingMessage"] != DBNull.Value
                            ? row["ProcessingMessage"].ToString()
                            : (row.Table.Columns.Contains("ProcessingErrorMessage") && row["ProcessingErrorMessage"] != DBNull.Value ? row["ProcessingErrorMessage"].ToString() : null),
                        IsMatched = Convert.ToBoolean(row["IsMatched"]),
                        CreatedDate = row.Table.Columns.Contains("ImportedDate") && row["ImportedDate"] != DBNull.Value
                            ? Convert.ToDateTime(row["ImportedDate"]).ToString("yyyy-MM-dd HH:mm:ss")
                            : (row.Table.Columns.Contains("CreatedDate") && row["CreatedDate"] != DBNull.Value ? Convert.ToDateTime(row["CreatedDate"]).ToString("yyyy-MM-dd HH:mm:ss") : DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss"))
                    });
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
            _logger.LogError(ex, "Error in BiometricLogController.GetBiometricPunchLogList: {Message}", ex.Message);
            return StatusCode(500, new { message = "An error occurred while retrieving biometric punch logs." });
        }
    }

    /// <summary>
    /// GET api/BiometricLog/GetUnmatchedBiometricCodes
    /// Returns unmatched biometric codes across punch logs for mapping resolution.
    /// AccessID: 6002 (Biometric Punch Logs)
    /// </summary>
    [HttpGet("GetUnmatchedBiometricCodes")]
    public IActionResult GetUnmatchedBiometricCodes()
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        var accessList = new[] { 6002 };
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Biometric Log Management." });try
        {
            var sp = "[dbo].[GetUnmatchedBiometricCodes]";
            var dt = _dba.GetData(sp);

            var list = new List<UnmatchedBiometricCodeDTO>();
            if (dt != null)
            {
                foreach (DataRow row in dt.Rows)
                {
                    list.Add(new UnmatchedBiometricCodeDTO
                    {
                        BiometricEmployeeCode = row["BiometricEmployeeCode"]?.ToString() ?? string.Empty,
                        PunchCount = Convert.ToInt32(row["PunchCount"]),
                        FirstPunchTime = row["FirstPunchTime"] != DBNull.Value ? Convert.ToDateTime(row["FirstPunchTime"]).ToString("yyyy-MM-dd HH:mm:ss") : null,
                        LastPunchTime = row["LastPunchTime"] != DBNull.Value ? Convert.ToDateTime(row["LastPunchTime"]).ToString("yyyy-MM-dd HH:mm:ss") : null,
                        SampleDeviceId = row["SampleDeviceId"] != DBNull.Value ? row["SampleDeviceId"].ToString() : null,
                        SampleLocation = row["SampleLocation"] != DBNull.Value ? row["SampleLocation"].ToString() : null
                    });
                }
            }

            return Ok(new { success = true, data = list });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in BiometricLogController.GetUnmatchedBiometricCodes: {Message}", ex.Message);
            return StatusCode(500, new { message = "An error occurred while retrieving unmatched biometric codes." });
        }
    }

    /// <summary>
    /// POST api/BiometricLog/MarkBiometricLogProcessingResult
    /// Manually marks a log processing result or updates its error state.
    /// AccessID: 6002 (Biometric Punch Logs)
    /// </summary>
    [HttpPost("MarkBiometricLogProcessingResult")]
    public IActionResult MarkBiometricLogProcessingResult([FromBody] MarkBiometricLogProcessedRequest request)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        var accessList = new[] { 6002 };
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Biometric Log Management." });if (request == null || request.LogId <= 0)
            return BadRequest(new { message = "Valid positive LogId is required." });

        try
        {
            var userId = APIHelper.GetActingUserId(httpCtx);
            var sp = "[dbo].[MarkBiometricLogProcessingResult]";
            var parameters = new[]
            {
                new SqlParameter("@LogID", SqlDbType.BigInt) { Value = request.LogId },
                new SqlParameter("@IsProcessed", SqlDbType.Bit) { Value = request.IsProcessed },
                new SqlParameter("@ProcessingErrorMessage", SqlDbType.NVarChar, 500)
                    { Value = string.IsNullOrWhiteSpace(request.ProcessingErrorMessage) ? DBNull.Value : (object)request.ProcessingErrorMessage.Trim() },
                new SqlParameter("@BSPUserID", SqlDbType.VarChar, 50) { Value = userId }
            };

            _dba.ExecuteCommand(sp, parameters);

            return Ok(new { success = true, message = "Punch log status updated successfully." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in BiometricLogController.MarkBiometricLogProcessingResult: {Message}", ex.Message);
            return StatusCode(500, new { message = "An error occurred while updating the punch log status." });
        }
    }
}

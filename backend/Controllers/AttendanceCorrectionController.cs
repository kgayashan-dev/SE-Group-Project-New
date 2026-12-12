using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Threading.Tasks;
using backend.HelperClasses;
using backend.Model;
using backend.Services.Notification;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles attendance correction API requests, validation, and responses.
public class AttendanceCorrectionController : ControllerBase
{
    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;
    private readonly ILogger<AttendanceCorrectionController> _logger;
    private readonly INotificationService? _notificationService;

    public const int ACCESS_ID_EMPLOYEE_CORRECTIONS = 6004;
    public const int ACCESS_ID_MANAGER_CORRECTION_APPROVALS = 6005;
    public const int ACCESS_ID_HR_CORRECTION_APPROVALS = 6006;

    /// <summary>
    /// Helper to evaluate HR approver permission (AccessID 6006).
    /// Manager-only approval (AccessID 6005) is retired; HR is the single authoritative approver.
    /// </summary>
    private (bool canManager, bool canHR) GetApproverPermissions(HttpContext httpCtx)
    {
        bool canHR = _apiHelper.AccessValidate(new[] { ACCESS_ID_HR_CORRECTION_APPROVALS }, httpCtx);
        return (false, canHR);
    }

    /// <summary>
    /// Trusted server-controlled submission deadline for attendance corrections (30 days).
    /// </summary>
    public const int TRUSTED_CORRECTION_WINDOW_DAYS = 30;

    public AttendanceCorrectionController(
        DBAccess dba,
        IHttpContextAccessor httpContextAccessor,
        APIHelper apiHelper,
        ILogger<AttendanceCorrectionController> logger,
        INotificationService? notificationService = null)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
        _logger = logger;
        _notificationService = notificationService;
    }

    private async Task QueueCorrectionNotificationAsync(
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
                "Attendance",
                relatedRecordId,
                payload,
                idempotencyKey);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to queue attendance correction notification {EventCode} for record {RelatedRecordID}", eventCode, relatedRecordId);
        }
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

    // Converts data through resolve employee id into the expected format.
    private int? ResolveEmployeeId(string loginId)
    {
        try
        {
            // Resolve strictly via GP_Employees.LoginID and GP_Users mapping.
            // Do NOT use username-based bypass, RoleID assumptions, first-employee fallbacks,
            // or non-unique unauthenticated fields.
            var query = @"
                SELECT TOP 1 e.[EmployeeID] 
                FROM [dbo].[GP_Employees] e
                WHERE e.[IsActive] = 1
                  AND (
                      e.[LoginID] = @LoginID
                      OR e.[LoginID] IN (
                          SELECT u.[LoginID] FROM [dbo].[GP_Users] u 
                          WHERE LOWER(LTRIM(RTRIM(u.[UserName]))) = LOWER(LTRIM(RTRIM(@LoginID)))
                             OR LOWER(LTRIM(RTRIM(u.[LoginID])))  = LOWER(LTRIM(RTRIM(@LoginID)))
                      )
                  )
                ORDER BY e.[EmployeeID];";

            var dt = _dba.GetDataByQuery(query, new[] { new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = loginId } });
            if (dt != null && dt.Rows.Count > 0 && dt.Rows[0]["EmployeeID"] != DBNull.Value)
            {
                return Convert.ToInt32(dt.Rows[0]["EmployeeID"]);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to resolve EmployeeID for LoginID {LoginID}", loginId);
        }
        return null;
    }

    // Handles the sql exception workflow.
    private IActionResult HandleSqlException(SqlException ex, string operationName)
    {
        if (ex.Number >= 57000 && ex.Number <= 57199)
        {
            _logger.LogWarning("Business rule validation in AttendanceCorrectionController.{Operation}: Code {Number}, Message: {Message}", operationName, ex.Number, ex.Message);
            return BadRequest(new { success = false, message = ex.Message, code = ex.Number });
        }
        else if (ex.Number == 56020)
        {
            return BadRequest(new { success = false, message = "Self-approval is strictly prohibited.", code = ex.Number });
        }

        // Sanitize unexpected database errors: never leak SQL, schemas, servers or internal exception text
        _logger.LogError(ex, "SQL error in AttendanceCorrectionController.{Operation}: Code {Number}, Message: {Message}", operationName, ex.Number, ex.Message);
        return StatusCode(500, new { success = false, message = "An error occurred while processing the attendance correction request. Please contact your system administrator." });
    }

    // =========================================================================
    // EMPLOYEE OPERATIONS (AccessID: 6004)
    // =========================================================================

    /// <summary>
    /// GET api/AttendanceCorrection/GetMyCorrectableAttendance
    /// Retrieves attendance records eligible for correction within the trusted correction window.
    /// AccessID: 6004
    /// </summary>
    [HttpGet("GetMyCorrectableAttendance")]
    public IActionResult GetMyCorrectableAttendance(
        [FromQuery] string? startDate,
        [FromQuery] string? endDate)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_EMPLOYEE_CORRECTIONS }, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "Access denied. Insufficient permissions for Attendance Correction Requests." });var userId = APIHelper.GetActingUserId(httpCtx);
        var empId = ResolveEmployeeId(userId);
        if (!empId.HasValue)
            return BadRequest(new { success = false, message = "No active employee profile is linked to this account." });

        try
        {
            var sp = "[dbo].[GetMyCorrectableAttendance]";
            var parameters = new[]
            {
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = empId.Value },
                new SqlParameter("@StartDate", SqlDbType.Date)
                    { Value = TryParseDate(startDate, out var s) ? (object)s.Date : DBNull.Value },
                new SqlParameter("@EndDate", SqlDbType.Date)
                    { Value = TryParseDate(endDate, out var e) ? (object)e.Date : DBNull.Value },
                new SqlParameter("@CorrectionWindowDays", SqlDbType.Int) { Value = TRUSTED_CORRECTION_WINDOW_DAYS }
            };

            var dt = _dba.GetData(sp, parameters);
            return Ok(new { success = true, data = APIHelper.ConvertAnonymousType(dt) });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetMyCorrectableAttendance));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error in GetMyCorrectableAttendance");
            return StatusCode(500, new { success = false, message = "Failed to retrieve correctable attendance records." });
        }
    }

    /// <summary>
    /// POST api/AttendanceCorrection/CreateAttendanceCorrectionRequest
    /// Submits a new attendance correction request.
    /// AccessID: 6004
    /// </summary>
    [HttpPost("CreateAttendanceCorrectionRequest")]
    public async Task<IActionResult> CreateAttendanceCorrectionRequest([FromBody] CreateAttendanceCorrectionRequestDTO request)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_EMPLOYEE_CORRECTIONS }, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "Access denied. Insufficient permissions for Attendance Correction Requests." });if (request == null)
            return BadRequest(new { success = false, message = "Request body is required." });

        if (!ModelState.IsValid)
            return BadRequest(new { success = false, message = "Validation failed.", errors = ModelState });

        var userId = APIHelper.GetActingUserId(httpCtx);
        var empId = ResolveEmployeeId(userId);
        if (!empId.HasValue)
            return BadRequest(new { success = false, message = "No active employee profile is linked to this account." });

        try
        {
            var sp = "[dbo].[CreateAttendanceCorrectionRequest]";
            var parameters = new[]
            {
                new SqlParameter("@AttendanceRecordID", SqlDbType.BigInt) { Value = request.AttendanceRecordID },
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = empId.Value },
                new SqlParameter("@CorrectionType", SqlDbType.VarChar, 30) { Value = request.CorrectionType.Trim() },
                new SqlParameter("@RequestedCheckIn", SqlDbType.DateTime2)
                    { Value = (object?)request.RequestedCheckIn ?? DBNull.Value },
                new SqlParameter("@RequestedCheckOut", SqlDbType.DateTime2)
                    { Value = (object?)request.RequestedCheckOut ?? DBNull.Value },
                new SqlParameter("@RequestedAttendanceStatus", SqlDbType.NVarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(request.RequestedAttendanceStatus) ? DBNull.Value : (object)request.RequestedAttendanceStatus.Trim() },
                new SqlParameter("@ReasonCode", SqlDbType.NVarChar, 50) { Value = request.ReasonCode.Trim() },
                new SqlParameter("@EmployeeReason", SqlDbType.NVarChar, 1000) { Value = request.EmployeeReason.Trim() },
                new SqlParameter("@SupportingDocumentPath", SqlDbType.NVarChar, 500) { Value = DBNull.Value },
                new SqlParameter("@CorrectionWindowDays", SqlDbType.Int) { Value = TRUSTED_CORRECTION_WINDOW_DAYS },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = userId },
                new SqlParameter("@SkipDirectNotification", SqlDbType.Bit) { Value = _notificationService != null }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt != null && dt.Rows.Count > 0)
            {
                var row = dt.Rows[0];
                var reqNum = row["CorrectionRequestNumber"]?.ToString() ?? "";
                var corrId = dt.Columns.Contains("AttendanceCorrectionID") && row["AttendanceCorrectionID"] != DBNull.Value
                    ? Convert.ToInt64(row["AttendanceCorrectionID"])
                    : 0;
                var empName = dt.Columns.Contains("EmployeeName") ? row["EmployeeName"]?.ToString() ?? "Employee" : "Employee";
                var attDate = dt.Columns.Contains("AttendanceDate") && row["AttendanceDate"] != DBNull.Value
                    ? Convert.ToDateTime(row["AttendanceDate"]).ToString("yyyy-MM-dd")
                    : "";

                await QueueCorrectionNotificationAsync(
                    "ATTENDANCE_CORRECTION_SUBMITTED",
                    corrId.ToString(),
                    new Dictionary<string, object?>
                    {
                        ["AttendanceCorrectionID"] = corrId,
                        ["CorrectionRequestNumber"] = reqNum,
                        ["EmployeeID"] = empId.Value,
                        ["EmployeeName"] = empName,
                        ["AttendanceDate"] = attDate
                    },
                    $"ATT_CORR_SUBMITTED:{corrId}:{userId}");

                return Ok(new
                {
                    success = true,
                    message = $"Attendance correction request {reqNum} submitted successfully.",
                    data = APIHelper.ConvertAnonymousType(dt)
                });
            }

            return Ok(new { success = true, message = "Attendance correction request created successfully." });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(CreateAttendanceCorrectionRequest));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error in CreateAttendanceCorrectionRequest");
            return StatusCode(500, new { success = false, message = "Failed to submit attendance correction request." });
        }
    }

    /// <summary>
    /// GET api/AttendanceCorrection/GetMyRequests
    /// Retrieves correction request history for current employee.
    /// AccessID: 6004
    /// </summary>
    [HttpGet("GetMyRequests")]
    [HttpGet("GetMyAttendanceCorrectionRequests")]
    public IActionResult GetMyRequests([FromQuery] string? status, [FromQuery] string? statusFilter, [FromQuery] string? startDate, [FromQuery] string? endDate)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_EMPLOYEE_CORRECTIONS }, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "Access denied. Insufficient permissions for Attendance Correction Requests." });var userId = APIHelper.GetActingUserId(httpCtx);
        var empId = ResolveEmployeeId(userId);
        if (!empId.HasValue)
            return BadRequest(new { success = false, message = "No active employee profile is linked to this account." });

        try
        {
            var effectiveStatus = !string.IsNullOrWhiteSpace(status) ? status : statusFilter;
            var sp = "[dbo].[GetMyAttendanceCorrectionRequests]";
            var parameters = new[]
            {
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = empId.Value },
                new SqlParameter("@Status", SqlDbType.NVarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(effectiveStatus) ? DBNull.Value : (object)effectiveStatus.Trim() },
                new SqlParameter("@StartDate", SqlDbType.Date)
                    { Value = TryParseDate(startDate, out var s) ? (object)s.Date : DBNull.Value },
                new SqlParameter("@EndDate", SqlDbType.Date)
                    { Value = TryParseDate(endDate, out var e) ? (object)e.Date : DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            return Ok(new { success = true, data = APIHelper.ConvertAnonymousType(dt) });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetMyRequests));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error in GetMyRequests");
            return StatusCode(500, new { success = false, message = "Failed to retrieve attendance correction requests." });
        }
    }

    /// <summary>
    /// GET api/AttendanceCorrection/GetRequestById?id=1
    /// Retrieves details of a single correction request with approval history.
    /// AccessID: 6004, 6005, or 6006
    /// </summary>
    [HttpGet("GetRequestById")]
    public IActionResult GetRequestById([FromQuery] long id)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        var (canManager, canHR) = GetApproverPermissions(httpCtx);
        var canEmployee = _apiHelper.AccessValidate(new[] { ACCESS_ID_EMPLOYEE_CORRECTIONS }, httpCtx);

        if (!canEmployee && !canManager && !canHR)
            return Unauthorized(new { success = false, message = "Access denied." });

        var userId = APIHelper.GetActingUserId(httpCtx);
        var empId = ResolveEmployeeId(userId);

        try
        {
            var sp = "[dbo].[GetAttendanceCorrectionRequestById]";
            var parameters = new[]
            {
                new SqlParameter("@AttendanceCorrectionID", SqlDbType.BigInt) { Value = id },
                new SqlParameter("@CallerEmployeeID", SqlDbType.Int)
                    { Value = empId.HasValue ? (object)empId.Value : DBNull.Value },
                new SqlParameter("@CanPerformManagerReview", SqlDbType.Bit) { Value = canManager },
                new SqlParameter("@CanPerformHRReview", SqlDbType.Bit) { Value = canHR }
            };

            var ds = _dba.GetDataSet(sp, parameters);
            if (ds != null && ds.Tables.Count > 0 && ds.Tables[0].Rows.Count > 0)
            {
                var details = APIHelper.ConvertAnonymousType(ds.Tables[0]);
                var history = ds.Tables.Count > 1 ? APIHelper.ConvertAnonymousType(ds.Tables[1]) : new List<System.Dynamic.ExpandoObject>();

                return Ok(new
                {
                    success = true,
                    data = new
                    {
                        details = details is IEnumerable<object> list ? System.Linq.Enumerable.FirstOrDefault(list) : details,
                        history
                    }
                });
            }

            return NotFound(new { success = false, message = "Attendance correction request not found." });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetRequestById));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error in GetRequestById");
            return StatusCode(500, new { success = false, message = "Failed to retrieve correction request details." });
        }
    }

    /// <summary>
    /// POST api/AttendanceCorrection/CancelRequest
    /// Cancels a pending or returned correction request.
    /// AccessID: 6004
    /// </summary>
    [HttpPost("CancelRequest")]
    [HttpPost("CancelAttendanceCorrectionRequest")]
    public IActionResult CancelRequest([FromBody] CancelAttendanceCorrectionRequestDTO request)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_EMPLOYEE_CORRECTIONS }, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "Access denied. Insufficient permissions for Attendance Correction Requests." });if (request == null || request.AttendanceCorrectionID <= 0 || string.IsNullOrWhiteSpace(request.CancellationReason))
            return BadRequest(new { success = false, message = "Valid AttendanceCorrectionID and CancellationReason are required." });

        var userId = APIHelper.GetActingUserId(httpCtx);
        var empId = ResolveEmployeeId(userId);
        if (!empId.HasValue)
            return BadRequest(new { success = false, message = "No active employee profile is linked to this account." });

        try
        {
            var sp = "[dbo].[CancelAttendanceCorrectionRequest]";
            var parameters = new[]
            {
                new SqlParameter("@AttendanceCorrectionID", SqlDbType.BigInt) { Value = request.AttendanceCorrectionID },
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = empId.Value },
                new SqlParameter("@CancellationReason", SqlDbType.NVarChar, 500) { Value = request.CancellationReason.Trim() },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = userId }
            };

            _dba.ExecuteCommand(sp, parameters);
            return Ok(new { success = true, message = "Attendance correction request cancelled successfully." });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(CancelRequest));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error in CancelRequest");
            return StatusCode(500, new { success = false, message = "Failed to cancel attendance correction request." });
        }
    }

    /// <summary>
    /// POST api/AttendanceCorrection/ResubmitRequest
    /// Resubmits a returned attendance correction request with updated information.
    /// AccessID: 6004
    /// </summary>
    [HttpPost("ResubmitRequest")]
    [HttpPost("ResubmitAttendanceCorrectionRequest")]
    public async Task<IActionResult> ResubmitRequest([FromBody] ResubmitAttendanceCorrectionRequestDTO request)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_EMPLOYEE_CORRECTIONS }, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "Access denied. Insufficient permissions for Attendance Correction Requests." });if (request == null || request.AttendanceCorrectionID <= 0)
            return BadRequest(new { success = false, message = "Valid AttendanceCorrectionID is required." });

        if (!ModelState.IsValid)
            return BadRequest(new { success = false, message = "Validation failed.", errors = ModelState });

        var userId = APIHelper.GetActingUserId(httpCtx);
        var empId = ResolveEmployeeId(userId);
        if (!empId.HasValue)
            return BadRequest(new { success = false, message = "No active employee profile is linked to this account." });

        try
        {
            var sp = "[dbo].[ResubmitAttendanceCorrectionRequest]";
            var parameters = new[]
            {
                new SqlParameter("@AttendanceCorrectionID", SqlDbType.BigInt) { Value = request.AttendanceCorrectionID },
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = empId.Value },
                new SqlParameter("@CorrectionType", SqlDbType.VarChar, 30) { Value = request.CorrectionType.Trim() },
                new SqlParameter("@RequestedCheckIn", SqlDbType.DateTime2)
                    { Value = (object?)request.RequestedCheckIn ?? DBNull.Value },
                new SqlParameter("@RequestedCheckOut", SqlDbType.DateTime2)
                    { Value = (object?)request.RequestedCheckOut ?? DBNull.Value },
                new SqlParameter("@RequestedAttendanceStatus", SqlDbType.NVarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(request.RequestedAttendanceStatus) ? DBNull.Value : (object)request.RequestedAttendanceStatus.Trim() },
                new SqlParameter("@ReasonCode", SqlDbType.NVarChar, 50) { Value = request.ReasonCode.Trim() },
                new SqlParameter("@EmployeeReason", SqlDbType.NVarChar, 1000) { Value = request.EmployeeReason.Trim() },
                new SqlParameter("@SupportingDocumentPath", SqlDbType.NVarChar, 500) { Value = DBNull.Value },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = userId }
            };

            _dba.ExecuteCommand(sp, parameters);

            var metaDt = _dba.GetData(
                @"SELECT TOP 1 c.[CorrectionRequestNumber], e.[DisplayName] AS [EmployeeName], CONVERT(VARCHAR(10), r.[AttendanceDate], 120) AS [AttendanceDate]
                  FROM [dbo].[GP_AttendanceCorrections] c
                  INNER JOIN [dbo].[GP_Employees] e ON c.[EmployeeID] = e.[EmployeeID]
                  INNER JOIN [dbo].[GP_AttendanceRecords] r ON c.[AttendanceRecordID] = r.[AttendanceRecordID]
                  WHERE c.[AttendanceCorrectionID] = @ID;",
                new[] { new SqlParameter("@ID", request.AttendanceCorrectionID) });
            var reqNum = metaDt != null && metaDt.Rows.Count > 0 ? metaDt.Rows[0]["CorrectionRequestNumber"]?.ToString() ?? "" : "";
            var empName = metaDt != null && metaDt.Rows.Count > 0 ? metaDt.Rows[0]["EmployeeName"]?.ToString() ?? "Employee" : "Employee";
            var attDate = metaDt != null && metaDt.Rows.Count > 0 ? metaDt.Rows[0]["AttendanceDate"]?.ToString() ?? "" : "";

            await QueueCorrectionNotificationAsync(
                "ATTENDANCE_CORRECTION_SUBMITTED",
                request.AttendanceCorrectionID.ToString(),
                new Dictionary<string, object?>
                {
                    ["AttendanceCorrectionID"] = request.AttendanceCorrectionID,
                    ["CorrectionRequestNumber"] = reqNum,
                    ["EmployeeID"] = empId.Value,
                    ["EmployeeName"] = empName,
                    ["AttendanceDate"] = attDate
                },
                $"ATT_CORR_RESUBMITTED:{request.AttendanceCorrectionID}:{DateTime.UtcNow:yyyyMMddHHmmss}");

            return Ok(new { success = true, message = "Attendance correction request resubmitted successfully." });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(ResubmitRequest));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error in ResubmitRequest");
            return StatusCode(500, new { success = false, message = "Failed to resubmit attendance correction request." });
        }
    }

    // =========================================================================
    // APPROVER OPERATIONS (AccessID 6005 for Manager, AccessID 6006 for HR)
    // =========================================================================

    /// <summary>
    /// GET api/AttendanceCorrection/GetApprovalQueue
    /// Retrieves queue items for Manager review (6005), HR review (6006), or Processed requests (6005 or 6006).
    /// </summary>
    [HttpGet("GetApprovalQueue")]
    [HttpGet("GetAttendanceCorrectionApprovalQueue")]
    public IActionResult GetApprovalQueue(
        [FromQuery] string queueType = "MANAGER",
        [FromQuery] int? departmentId = null,
        [FromQuery] int? employeeId = null,
        [FromQuery] string? startDate = null,
        [FromQuery] string? endDate = null,
        [FromQuery] string? searchTerm = null)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });

        var (_, canHR) = GetApproverPermissions(httpCtx);
        if (!canHR)
            return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "Access denied. HR Correction Approvals permission (AccessID 6006) is required." });

        var normQueue = string.Equals((queueType ?? "HR").Trim(), "PROCESSED", StringComparison.OrdinalIgnoreCase)
            ? "PROCESSED"
            : "HR";

        var userId = APIHelper.GetActingUserId(httpCtx);
        var approverEmpId = ResolveEmployeeId(userId);

        try
        {
            var sp = "[dbo].[GetAttendanceCorrectionApprovalQueue]";
            var parameters = new[]
            {
                new SqlParameter("@ApproverEmployeeID", SqlDbType.Int)
                    { Value = approverEmpId.HasValue ? (object)approverEmpId.Value : DBNull.Value },
                new SqlParameter("@QueueType", SqlDbType.NVarChar, 20) { Value = normQueue },
                new SqlParameter("@CanPerformHRReview", SqlDbType.Bit) { Value = canHR },
                new SqlParameter("@DepartmentID", SqlDbType.Int)
                    { Value = departmentId.HasValue && departmentId.Value > 0 ? (object)departmentId.Value : DBNull.Value },
                new SqlParameter("@EmployeeID", SqlDbType.Int)
                    { Value = employeeId.HasValue && employeeId.Value > 0 ? (object)employeeId.Value : DBNull.Value },
                new SqlParameter("@StartDate", SqlDbType.Date)
                    { Value = TryParseDate(startDate, out var s) ? (object)s.Date : DBNull.Value },
                new SqlParameter("@EndDate", SqlDbType.Date)
                    { Value = TryParseDate(endDate, out var e) ? (object)e.Date : DBNull.Value },
                new SqlParameter("@SearchTerm", SqlDbType.NVarChar, 100)
                    { Value = string.IsNullOrWhiteSpace(searchTerm) ? DBNull.Value : (object)searchTerm.Trim() }
            };

            var dt = _dba.GetData(sp, parameters);
            return Ok(new { success = true, data = APIHelper.ConvertAnonymousType(dt) });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetApprovalQueue));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error in GetApprovalQueue");
            return StatusCode(500, new { success = false, message = "Failed to retrieve approval queue." });
        }
    }

    /// <summary>
    /// GET api/AttendanceCorrection/GetApprovalDetails?id=1
    /// Retrieves comprehensive verification details, punches, and recalculation context for approvers.
    /// AccessID: 6005 (Manager) or 6006 (HR)
    /// </summary>
    [HttpGet("GetApprovalDetails")]
    [HttpGet("GetAttendanceCorrectionApprovalDetails")]
    public IActionResult GetApprovalDetails([FromQuery] long? id, [FromQuery] long? attendanceCorrectionID)
    {
        var targetId = (id.HasValue && id.Value > 0) ? id.Value : (attendanceCorrectionID.HasValue ? attendanceCorrectionID.Value : 0);
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });

        var (canManager, canHR) = GetApproverPermissions(httpCtx);
        if (!canHR)
            return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "Access denied. HR Correction Approvals permission (AccessID 6006) is required." });

        var userId = APIHelper.GetActingUserId(httpCtx);
        var approverEmpId = ResolveEmployeeId(userId);

        try
        {
            var sp = "[dbo].[GetAttendanceCorrectionApprovalDetails]";
            var parameters = new[]
            {
                new SqlParameter("@AttendanceCorrectionID", SqlDbType.BigInt) { Value = targetId },
                new SqlParameter("@ApproverEmployeeID", SqlDbType.Int)
                    { Value = approverEmpId.HasValue ? (object)approverEmpId.Value : DBNull.Value },
                new SqlParameter("@CanPerformManagerReview", SqlDbType.Bit) { Value = canManager },
                new SqlParameter("@CanPerformHRReview", SqlDbType.Bit) { Value = canHR }
            };

            var ds = _dba.GetDataSet(sp, parameters);
            if (ds != null && ds.Tables.Count > 0 && ds.Tables[0].Rows.Count > 0)
            {
                var details = APIHelper.ConvertAnonymousType(ds.Tables[0]);
                var punches = ds.Tables.Count > 1 ? APIHelper.ConvertAnonymousType(ds.Tables[1]) : new List<System.Dynamic.ExpandoObject>();
                var history = ds.Tables.Count > 2 ? APIHelper.ConvertAnonymousType(ds.Tables[2]) : new List<System.Dynamic.ExpandoObject>();

                return Ok(new
                {
                    success = true,
                    data = new
                    {
                        details = details is IEnumerable<object> list ? System.Linq.Enumerable.FirstOrDefault(list) : details,
                        punches,
                        history
                    }
                });
            }

            return NotFound(new { success = false, message = "Attendance correction request not found." });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetApprovalDetails));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error in GetApprovalDetails");
            return StatusCode(500, new { success = false, message = "Failed to retrieve approval details." });
        }
    }

    /// <summary>
    /// POST api/AttendanceCorrection/ManagerDecision
    /// Executes Level 1 Reporting Manager decision (APPROVED, REJECTED, RETURNED).
    /// AccessID: 6005
    /// </summary>
    [HttpPost("ManagerDecision")]
    [HttpPost("DecideAttendanceCorrectionManager")]
    public IActionResult ManagerDecision([FromBody] AttendanceCorrectionDecisionDTO request)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });

        return StatusCode(StatusCodes.Status403Forbidden, new
        {
            success = false,
            message = "Manager-level approval is disabled. All attendance correction requests are reviewed and decided directly by HR."
        });
    }

    /// <summary>
    /// POST api/AttendanceCorrection/HRDecision
    /// Executes Level 2 HR decision (APPROVED, REJECTED, RETURNED).
    /// On APPROVED: atomically recalculates and applies corrected attendance metrics!
    /// AccessID: 6006
    /// </summary>
    [HttpPost("HRDecision")]
    [HttpPost("DecideAttendanceCorrectionHR")]
    public async Task<IActionResult> HRDecision([FromBody] AttendanceCorrectionDecisionDTO request)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_HR_CORRECTION_APPROVALS }, httpCtx))
            return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "Access denied. Insufficient permissions for HR Attendance Correction Approvals." });if (request == null || request.AttendanceCorrectionID <= 0)
            return BadRequest(new { success = false, message = "Valid AttendanceCorrectionID is required." });

        if (!ModelState.IsValid)
            return BadRequest(new { success = false, message = "Validation failed.", errors = ModelState });

        var userId = APIHelper.GetActingUserId(httpCtx);
        var approverEmpId = ResolveEmployeeId(userId);
        if (!approverEmpId.HasValue)
            return BadRequest(new { success = false, message = "No active employee profile is linked to this account." });

        try
        {
            var sp = "[dbo].[DecideAttendanceCorrectionHR]";
            var parameters = new[]
            {
                new SqlParameter("@AttendanceCorrectionID", SqlDbType.BigInt) { Value = request.AttendanceCorrectionID },
                new SqlParameter("@ApproverEmployeeID", SqlDbType.Int) { Value = approverEmpId.Value },
                new SqlParameter("@Decision", SqlDbType.NVarChar, 50) { Value = request.Decision.Trim().ToUpperInvariant() },
                new SqlParameter("@Comments", SqlDbType.NVarChar, 1000)
                    { Value = string.IsNullOrWhiteSpace(request.Comments) ? DBNull.Value : (object)request.Comments.Trim() },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = userId },
                new SqlParameter("@CanPerformHRReview", SqlDbType.Bit) { Value = true },
                new SqlParameter("@SkipDirectNotification", SqlDbType.Bit) { Value = _notificationService != null }
            };

            var dt = _dba.GetData(sp, parameters);
            var decisionUpper = request.Decision.Trim().ToUpperInvariant();
            var isApproved = decisionUpper == "APPROVED";

            var metaDt = _dba.GetData(
                @"SELECT TOP 1 c.[EmployeeID], c.[CorrectionRequestNumber], CONVERT(VARCHAR(10), r.[AttendanceDate], 120) AS [AttendanceDate]
                  FROM [dbo].[GP_AttendanceCorrections] c
                  INNER JOIN [dbo].[GP_AttendanceRecords] r ON c.[AttendanceRecordID] = r.[AttendanceRecordID]
                  WHERE c.[AttendanceCorrectionID] = @ID;",
                new[] { new SqlParameter("@ID", request.AttendanceCorrectionID) });
            if (metaDt != null && metaDt.Rows.Count > 0)
            {
                var targetEmpId = Convert.ToInt32(metaDt.Rows[0]["EmployeeID"]);
                var reqNum = metaDt.Rows[0]["CorrectionRequestNumber"]?.ToString() ?? "";
                var attDate = metaDt.Rows[0]["AttendanceDate"]?.ToString() ?? "";
                var eventCode = decisionUpper switch
                {
                    "APPROVED" => "ATTENDANCE_CORRECTION_APPROVED",
                    "REJECTED" => "ATTENDANCE_CORRECTION_REJECTED",
                    _ => "ATTENDANCE_CORRECTION_RETURNED"
                };

                await QueueCorrectionNotificationAsync(
                    eventCode,
                    request.AttendanceCorrectionID.ToString(),
                    new Dictionary<string, object?>
                    {
                        ["AttendanceCorrectionID"] = request.AttendanceCorrectionID,
                        ["CorrectionRequestNumber"] = reqNum,
                        ["EmployeeID"] = targetEmpId,
                        ["AttendanceDate"] = attDate,
                        ["DecisionReason"] = string.IsNullOrWhiteSpace(request.Comments) ? "No comments provided." : request.Comments.Trim()
                    },
                    $"{eventCode}:{request.AttendanceCorrectionID}:{decisionUpper}:{DateTime.UtcNow:yyyyMMddHHmmss}");
            }

            return Ok(new
            {
                success = true,
                message = isApproved
                    ? "Attendance correction request approved and applied successfully. Daily attendance recalculated."
                    : $"Attendance correction request {request.Decision.ToLowerInvariant()} successfully.",
                data = APIHelper.ConvertAnonymousType(dt)
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(HRDecision));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error in HRDecision");
            return StatusCode(500, new { success = false, message = "Failed to record HR decision." });
        }
    }

    /// <summary>
    /// GET api/AttendanceCorrection/GetApprovalHistory?id=1
    /// Retrieves approval audit history steps for a correction request.
    /// AccessID: 6004, 6005, or 6006
    /// </summary>
    [HttpGet("GetApprovalHistory")]
    public IActionResult GetApprovalHistory([FromQuery] long id)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        var (canManager, canHR) = GetApproverPermissions(httpCtx);
        var canEmployee = _apiHelper.AccessValidate(new[] { ACCESS_ID_EMPLOYEE_CORRECTIONS }, httpCtx);

        if (!canEmployee && !canManager && !canHR)
            return Unauthorized(new { success = false, message = "Access denied." });

        var userId = APIHelper.GetActingUserId(httpCtx);
        var empId = ResolveEmployeeId(userId);

        try
        {
            var sp = "[dbo].[GetAttendanceCorrectionApprovalHistory]";
            var parameters = new[]
            {
                new SqlParameter("@AttendanceCorrectionID", SqlDbType.BigInt) { Value = id },
                new SqlParameter("@CallerEmployeeID", SqlDbType.Int)
                    { Value = empId.HasValue ? (object)empId.Value : DBNull.Value },
                new SqlParameter("@CanPerformManagerReview", SqlDbType.Bit) { Value = canManager },
                new SqlParameter("@CanPerformHRReview", SqlDbType.Bit) { Value = canHR }
            };

            var dt = _dba.GetData(sp, parameters);
            return Ok(new { success = true, data = APIHelper.ConvertAnonymousType(dt) });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetApprovalHistory));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error in GetApprovalHistory");
            return StatusCode(500, new { success = false, message = "Failed to retrieve approval history." });
        }
    }
}

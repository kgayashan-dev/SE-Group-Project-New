using System.Data;
using System.Data.SqlClient;
using backend.HelperClasses;
using backend.Model;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles leave request API requests, validation, and responses.
public class LeaveRequestController : ControllerBase
{
    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;
    private readonly IWebHostEnvironment _env;
    private readonly backend.Services.Notification.INotificationService? _notificationService;
    private readonly ILogger<LeaveRequestController>? _logger;

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".jpg", ".jpeg", ".png"
    };

    private const long MaxFileSizeBytes = 5 * 1024 * 1024; // 5 MB

    public LeaveRequestController(
        DBAccess dba,
        IHttpContextAccessor httpContextAccessor,
        APIHelper apiHelper,
        IWebHostEnvironment env,
        backend.Services.Notification.INotificationService? notificationService = null,
        ILogger<LeaveRequestController>? logger = null)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
        _env = env;
        _notificationService = notificationService;
        _logger = logger;
    }

    /// <summary>
    /// POST Leave/CalculateLeaveDays
    /// Authoritative server-side working day calculation excluding weekends & configured holidays.
    /// AccessID: 5001 (Apply for Leave)
    /// </summary>
    [HttpPost("CalculateLeaveDays")]
    public IActionResult CalculateLeaveDays([FromBody] CalculateLeaveDaysRequest? request)
    {
        var accessList = new[] { 5001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Leave Application." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            if (string.IsNullOrWhiteSpace(request.StartDate) || string.IsNullOrWhiteSpace(request.EndDate))
                return BadRequest(new { message = "Start date and End date are required." });

            if (!DateTime.TryParse(request.StartDate, out var parsedStartDate) || !DateTime.TryParse(request.EndDate, out var parsedEndDate))
                return BadRequest(new { message = "Invalid date format. Expected YYYY-MM-DD." });

            if (parsedStartDate.Date > parsedEndDate.Date)
                return BadRequest(new { message = "Start date cannot be after End date." });

            if (parsedStartDate.Year != parsedEndDate.Year)
                return BadRequest(new { message = "Leave requests cannot cross leave years. Please create separate requests for each year." });

            var isHalfDay = request.IsHalfDay || (request.DayType?.Trim().ToUpperInvariant() == "HALF_DAY");

            var sp = "[dbo].[CalculateLeaveRequestDays]";
            var parameters = new[]
            {
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = DBNull.Value },
                new SqlParameter("@StartDate", SqlDbType.Date) { Value = parsedStartDate.Date },
                new SqlParameter("@EndDate", SqlDbType.Date) { Value = parsedEndDate.Date },
                new SqlParameter("@IsHalfDay", SqlDbType.Bit) { Value = isHalfDay },
                new SqlParameter("@HalfDayPeriod", SqlDbType.NVarChar, 20)
                    { Value = string.IsNullOrWhiteSpace(request.HalfDayPeriod) ? DBNull.Value : (object)request.HalfDayPeriod.Trim().ToUpperInvariant() }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt.Rows.Count > 0)
            {
                var row = dt.Rows[0];
                var response = new CalculateLeaveDaysResponse
                {
                    RequestedDays = row["RequestedDays"] != DBNull.Value ? Convert.ToDecimal(row["RequestedDays"]) : 0.00m,
                    WorkingDays = row["WorkingDays"] != DBNull.Value ? Convert.ToDecimal(row["WorkingDays"]) : 0.00m,
                    HolidaysCount = row["HolidaysCount"] != DBNull.Value ? Convert.ToInt32(row["HolidaysCount"]) : 0,
                    NonWorkingDaysCount = row["NonWorkingDaysCount"] != DBNull.Value ? Convert.ToInt32(row["NonWorkingDaysCount"]) : 0,
                    TotalDaysCount = row["TotalDaysCount"] != DBNull.Value ? Convert.ToInt32(row["TotalDaysCount"]) : 0,
                    IsValid = row["IsValid"] != DBNull.Value && Convert.ToBoolean(row["IsValid"]),
                    Message = row["Message"]?.ToString() ?? string.Empty
                };
                return Ok(response);
            }

            return BadRequest(new { message = "Failed to calculate working days." });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception)
        {
            return StatusCode(500, new { message = "An error occurred while calculating leave days." });
        }
    }

    /// <summary>
    /// POST Leave/InsertOrUpdateLeaveRequest
    /// Inserts (@Action = 'I') or updates (@Action = 'U') a leave request as draft or direct submission.
    /// AccessID: 5001 (Apply for Leave)
    /// </summary>
    [HttpPost("InsertOrUpdateLeaveRequest")]
    public async Task<IActionResult> InsertOrUpdateLeaveRequest([FromBody] InsertOrUpdateLeaveRequestModel? request)
    {
        var accessList = new[] { 5001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Leave Application." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required." });

            var action = request.Action?.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(action) || (action != "I" && action != "U"))
                return BadRequest(new { message = "Action must be either 'I' (Insert) or 'U' (Update)." });

            if (action == "U" && (!request.LeaveRequestId.HasValue || request.LeaveRequestId.Value < 0))
                return BadRequest(new { message = "Valid LeaveRequestID is required for update." });

            if (request.LeaveTypeId <= 0)
                return BadRequest(new { message = "Valid positive LeaveTypeID is required." });

            if (string.IsNullOrWhiteSpace(request.StartDate) || string.IsNullOrWhiteSpace(request.EndDate))
                return BadRequest(new { message = "Start date and End date are required." });

            if (!DateTime.TryParse(request.StartDate, out var parsedStartDate) || !DateTime.TryParse(request.EndDate, out var parsedEndDate))
                return BadRequest(new { message = "Invalid date format. Expected YYYY-MM-DD." });

            if (parsedStartDate.Date > parsedEndDate.Date)
                return BadRequest(new { message = "Start date cannot be after End date." });

            if (parsedStartDate.Year != parsedEndDate.Year)
                return BadRequest(new { message = "Leave requests cannot cross leave years. Please create separate requests for each year." });

            var trimmedReason = (request.Reason ?? request.LeaveReason)?.Trim();
            if (string.IsNullOrWhiteSpace(trimmedReason))
                return BadRequest(new { message = "Reason for leave is required." });

            if (trimmedReason.Length > 1000)
                return BadRequest(new { message = "Reason for leave cannot exceed 1000 characters." });

            var isHalfDay = request.IsHalfDay || (request.DayType?.Trim().ToUpperInvariant() == "HALF_DAY");
            var dayType = isHalfDay ? "HALF_DAY" : "FULL_DAY";

            var halfDayPeriod = string.IsNullOrWhiteSpace(request.HalfDayPeriod) ? null : request.HalfDayPeriod.Trim().ToUpperInvariant();
            if (isHalfDay && (halfDayPeriod != "FIRST_HALF" && halfDayPeriod != "SECOND_HALF"))
                return BadRequest(new { message = "Valid half-day period (FIRST_HALF or SECOND_HALF) is required for half-day leave." });

            var attachmentPath = (request.AttachmentPath ?? request.SupportingDocumentPath)?.Trim();

            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
            var sessionUserId = APIHelper.GetActingUserId(_httpContextAccessor.HttpContext ?? HttpContext);

            var sp = "[dbo].[InsertOrUpdateLeaveRequest]";
            var parameters = new[]
            {
                new SqlParameter("@Action", SqlDbType.Char, 1) { Value = action },
                new SqlParameter("@LeaveRequestID", SqlDbType.BigInt)
                    { Value = (action == "U" && request.LeaveRequestId.HasValue) ? (object)request.LeaveRequestId.Value : DBNull.Value },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@LeaveTypeID", SqlDbType.Int) { Value = request.LeaveTypeId },
                new SqlParameter("@StartDate", SqlDbType.Date) { Value = parsedStartDate.Date },
                new SqlParameter("@EndDate", SqlDbType.Date) { Value = parsedEndDate.Date },
                new SqlParameter("@IsHalfDay", SqlDbType.Bit) { Value = isHalfDay },
                new SqlParameter("@HalfDayPeriod", SqlDbType.NVarChar, 20)
                    { Value = string.IsNullOrWhiteSpace(halfDayPeriod) ? DBNull.Value : (object)halfDayPeriod },
                new SqlParameter("@Reason", SqlDbType.NVarChar, 1000) { Value = trimmedReason },
                new SqlParameter("@AttachmentPath", SqlDbType.NVarChar, 1000)
                    { Value = string.IsNullOrWhiteSpace(attachmentPath) ? DBNull.Value : (object)attachmentPath },
                new SqlParameter("@IsSubmit", SqlDbType.Bit) { Value = request.IsSubmit },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            long returnId = request.LeaveRequestId.GetValueOrDefault(0);
            string returnNumber = string.Empty;
            string returnStatus = request.IsSubmit ? "PENDING" : "DRAFT";
            decimal returnDays = 0.00m;
            string returnMessage = request.IsSubmit ? "Leave request submitted successfully for approval." : "Leave request draft saved successfully.";

            if (dt.Rows.Count > 0)
            {
                var row = dt.Rows[0];
                if (dt.Columns.Contains("LeaveRequestID") && row["LeaveRequestID"] != DBNull.Value)
                    returnId = Convert.ToInt64(row["LeaveRequestID"]);
                if (dt.Columns.Contains("RequestNumber") && row["RequestNumber"] != DBNull.Value)
                    returnNumber = row["RequestNumber"]?.ToString() ?? string.Empty;
                if (dt.Columns.Contains("RequestStatus") && row["RequestStatus"] != DBNull.Value)
                    returnStatus = row["RequestStatus"]?.ToString() ?? returnStatus;
                if (dt.Columns.Contains("RequestedDays") && row["RequestedDays"] != DBNull.Value)
                    returnDays = Convert.ToDecimal(row["RequestedDays"]);
                if (dt.Columns.Contains("Message") && row["Message"] != DBNull.Value)
                    returnMessage = row["Message"]?.ToString() ?? returnMessage;
            }

            if (request.IsSubmit && returnId > 0 && _notificationService != null)
            {
                try
                {
                    var empDt = _dba.GetDataByQuery(@"
                        SELECT TOP 1 r.EmployeeID, ISNULL(NULLIF(e.DisplayName, ''), e.FirstName + ISNULL(' ' + e.LastName, '')) AS EmployeeName,
                                     lt.LeaveTypeName,
                                     (SELECT COUNT(1) FROM [dbo].[GP_LeaveRequestApprovals] a WHERE a.[LeaveRequestID] = r.[LeaveRequestID]) AS ApprovalCount
                        FROM [dbo].[GP_LeaveRequests] r
                        JOIN [dbo].[GP_Employees] e ON r.EmployeeID = e.EmployeeID
                        JOIN [dbo].[GP_LeaveTypes] lt ON r.LeaveTypeID = lt.LeaveTypeID
                        WHERE r.LeaveRequestID = @LID",
                        new[] { new SqlParameter("@LID", SqlDbType.BigInt) { Value = returnId } });

                    int notifEmpId = 0;
                    string empName = sessionUserId;
                    string leaveType = "Leave";
                    int approvalCount = 0;
                    if (empDt != null && empDt.Rows.Count > 0)
                    {
                        notifEmpId = Convert.ToInt32(empDt.Rows[0]["EmployeeID"]);
                        empName = empDt.Rows[0]["EmployeeName"]?.ToString() ?? sessionUserId;
                        leaveType = empDt.Rows[0]["LeaveTypeName"]?.ToString() ?? "Leave";
                        if (empDt.Columns.Contains("ApprovalCount") && empDt.Rows[0]["ApprovalCount"] != DBNull.Value)
                            approvalCount = Convert.ToInt32(empDt.Rows[0]["ApprovalCount"]);
                    }

                    int submitCycle = 1 + approvalCount;

                    await _notificationService.QueueOutboxEventAsync(
                        "LEAVE_SUBMITTED",
                        "Leave",
                        returnId.ToString(),
                        new Dictionary<string, object?>
                        {
                            ["LeaveRequestID"] = returnId,
                            ["RequestNumber"] = returnNumber,
                            ["EmployeeID"] = notifEmpId,
                            ["EmployeeName"] = empName,
                            ["StartDate"] = parsedStartDate.ToString("yyyy-MM-dd"),
                            ["EndDate"] = parsedEndDate.ToString("yyyy-MM-dd"),
                            ["LeaveType"] = leaveType
                        },
                        $"LEAVE_SUBMITTED:{returnId}:{submitCycle}");
                }
                catch (Exception notifEx)
                {
                    _logger?.LogWarning(notifEx, "Failed to queue outbox notification for submitted leave request {LeaveRequestId}", returnId);
                }
            }

            return Ok(new
            {
                success = true,
                message = returnMessage,
                leaveRequestId = returnId,
                requestNumber = returnNumber,
                requestStatus = returnStatus,
                requestedDays = returnDays,
                data = result
            });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception)
        {
            return StatusCode(500, new { message = "An error occurred while calculating leave days." });
        }
    }

    /// <summary>
    /// POST Leave/SubmitLeaveRequest
    /// Submits an existing DRAFT or RETURNED leave request for manager/HR approval.
    /// Reserves pending balance days transactionally.
    /// AccessID: 5001 (Apply for Leave)
    /// </summary>
    [HttpPost("SubmitLeaveRequest")]
    public IActionResult SubmitLeaveRequest([FromBody] SubmitLeaveRequestModel? request)
    {
        var accessList = new[] { 5001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Leave Application." });try
        {
            if (request == null || request.LeaveRequestId < 0)
                return BadRequest(new { message = "Valid leaveRequestId is required." });

            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
            var sessionUserId = APIHelper.GetActingUserId(_httpContextAccessor.HttpContext ?? HttpContext);

            var sp = "[dbo].[SubmitLeaveRequest]";
            var parameters = new[]
            {
                new SqlParameter("@LeaveRequestID", SqlDbType.BigInt) { Value = request.LeaveRequestId },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt.Rows.Count > 0)
            {
                var row = dt.Rows[0];
                var reqId = row["LeaveRequestID"] != DBNull.Value ? Convert.ToInt64(row["LeaveRequestID"]) : request.LeaveRequestId;
                var reqNum = row["RequestNumber"]?.ToString() ?? string.Empty;

                if (_notificationService != null)
                {
                    try
                    {
                        _ = _notificationService.QueueOutboxEventAsync(
                            "LEAVE_SUBMITTED",
                            "Leave",
                            reqId.ToString(),
                            new Dictionary<string, object?>
                            {
                                ["LeaveRequestID"] = reqId,
                                ["RequestNumber"] = reqNum,
                                ["EmployeeName"] = sessionUserId,
                                ["LeaveType"] = "Leave"
                            },
                            $"LEAVE_SUBMITTED:{reqId}:{sessionUserId}");
                    }
                    catch
                    {
                        // Non-blocking
                    }
                }

                return Ok(new
                {
                    success = true,
                    message = row["Message"]?.ToString() ?? "Leave request submitted successfully for approval.",
                    leaveRequestId = row["LeaveRequestID"] != DBNull.Value ? Convert.ToInt64(row["LeaveRequestID"]) : request.LeaveRequestId,
                    requestNumber = row["RequestNumber"]?.ToString() ?? string.Empty,
                    requestStatus = row["RequestStatus"]?.ToString() ?? "PENDING",
                    requestedDays = row["RequestedDays"] != DBNull.Value ? Convert.ToDecimal(row["RequestedDays"]) : 0.00m,
                    newPendingDays = row["NewPendingDays"] != DBNull.Value ? Convert.ToDecimal(row["NewPendingDays"]) : 0.00m,
                    newRemainingDays = row["NewRemainingDays"] != DBNull.Value ? Convert.ToDecimal(row["NewRemainingDays"]) : 0.00m,
                    data = APIHelper.ConvertAnonymousType(dt)
                });
            }

            return BadRequest(new { message = "Failed to submit leave request." });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception)
        {
            return StatusCode(500, new { message = "An error occurred while calculating leave days." });
        }
    }

    /// <summary>
    /// POST Leave/CancelLeaveRequest
    /// Cancels an eligible request (DRAFT or PENDING). Releases reserved pending days.
    /// AccessID: 5001 (Apply for Leave)
    /// </summary>
    [HttpPost("CancelLeaveRequest")]
    public IActionResult CancelLeaveRequest([FromBody] CancelLeaveRequestModel? request)
    {
        var accessList = new[] { 5001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Leave Application." });try
        {
            if (request == null || request.LeaveRequestId < 0)
                return BadRequest(new { message = "Valid leaveRequestId is required." });

            var trimmedReason = request.CancellationReason?.Trim();
            if (string.IsNullOrWhiteSpace(trimmedReason))
                return BadRequest(new { message = "Cancellation reason is mandatory." });

            if (trimmedReason.Length > 500)
                return BadRequest(new { message = "Cancellation reason cannot exceed 500 characters." });

            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
            var sessionUserId = APIHelper.GetActingUserId(_httpContextAccessor.HttpContext ?? HttpContext);

            var sp = "[dbo].[CancelLeaveRequest]";
            var parameters = new[]
            {
                new SqlParameter("@LeaveRequestID", SqlDbType.BigInt) { Value = request.LeaveRequestId },
                new SqlParameter("@CancellationReason", SqlDbType.NVarChar, 500) { Value = trimmedReason },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt.Rows.Count > 0)
            {
                var row = dt.Rows[0];
                var reqId = row["LeaveRequestID"] != DBNull.Value ? Convert.ToInt64(row["LeaveRequestID"]) : request.LeaveRequestId;
                var reqNum = row["RequestNumber"]?.ToString() ?? string.Empty;

                if (_notificationService != null)
                {
                    try
                    {
                        _ = _notificationService.QueueOutboxEventAsync(
                            "LEAVE_SUBMITTED",
                            "Leave",
                            reqId.ToString(),
                            new Dictionary<string, object?>
                            {
                                ["LeaveRequestID"] = reqId,
                                ["RequestNumber"] = reqNum,
                                ["EmployeeName"] = sessionUserId,
                                ["LeaveType"] = "Leave"
                            },
                            $"LEAVE_SUBMITTED:{reqId}:{sessionUserId}");
                    }
                    catch
                    {
                        // Non-blocking
                    }
                }

                return Ok(new
                {
                    success = true,
                    message = row["Message"]?.ToString() ?? "Leave request cancelled successfully.",
                    leaveRequestId = row["LeaveRequestID"] != DBNull.Value ? Convert.ToInt64(row["LeaveRequestID"]) : request.LeaveRequestId,
                    requestNumber = row["RequestNumber"]?.ToString() ?? string.Empty,
                    requestStatus = row["RequestStatus"]?.ToString() ?? "CANCELLED"
                });
            }

            return BadRequest(new { message = "Failed to cancel leave request." });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception)
        {
            return StatusCode(500, new { message = "An error occurred while calculating leave days." });
        }
    }

    /// <summary>
    /// GET/POST Leave/GetMyLeaveRequests or Admin/GetMyLeaveRequests
    /// Retrieves filtered leave requests belonging exclusively to the authenticated employee.
    /// AccessID: 5001 (Apply for Leave)
    /// </summary>
    [HttpGet("GetMyLeaveRequests")]
    [HttpPost("GetMyLeaveRequests")]
    public IActionResult GetMyLeaveRequests([FromBody] GetEmployeeLeaveRequestListFilter? filter)
    {
        var accessList = new[] { 5001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Leave Application." });try
        {
            var sessionUserId = APIHelper.GetActingUserId(_httpContextAccessor.HttpContext ?? HttpContext);
            var sp = "[dbo].[GetEmployeeLeaveRequestList]";
            var parameters = new[]
            {
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@LeaveRequestID", SqlDbType.BigInt)
                    { Value = (filter?.LeaveRequestId.HasValue == true && filter.LeaveRequestId.Value > 0) ? (object)filter.LeaveRequestId.Value : DBNull.Value },
                new SqlParameter("@LeaveTypeID", SqlDbType.Int)
                    { Value = (filter?.LeaveTypeId.HasValue == true && filter.LeaveTypeId.Value > 0) ? (object)filter.LeaveTypeId.Value : DBNull.Value },
                new SqlParameter("@LeaveYear", SqlDbType.Int)
                    { Value = (filter?.LeaveYear.HasValue == true && filter.LeaveYear.Value > 0) ? (object)filter.LeaveYear.Value : DBNull.Value },
                new SqlParameter("@RequestStatus", SqlDbType.NVarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(filter?.RequestStatus) ? DBNull.Value : (object)filter.RequestStatus.Trim() },
                new SqlParameter("@StartDate", SqlDbType.Date)
                    { Value = (!string.IsNullOrWhiteSpace(filter?.StartDate) && DateTime.TryParse(filter.StartDate, out var s)) ? (object)s.Date : DBNull.Value },
                new SqlParameter("@EndDate", SqlDbType.Date)
                    { Value = (!string.IsNullOrWhiteSpace(filter?.EndDate) && DateTime.TryParse(filter.EndDate, out var e)) ? (object)e.Date : DBNull.Value },
                new SqlParameter("@SearchText", SqlDbType.NVarChar, 100)
                    { Value = string.IsNullOrWhiteSpace(filter?.SearchText) ? DBNull.Value : (object)filter.SearchText.Trim() }
            };

            var dt = _dba.GetData(sp, parameters);
            return Ok(APIHelper.ConvertAnonymousType(dt));
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception)
        {
            return StatusCode(500, new { message = "An error occurred while calculating leave days." });
        }
    }

    /// <summary>
    /// GET Leave/GetMyLeaveRequestById?leaveRequestId=1
    /// Retrieves a single request verifying ownership.
    /// AccessID: 5001 (Apply for Leave)
    /// </summary>
    [HttpGet("GetMyLeaveRequestById")]
    public IActionResult GetMyLeaveRequestById([FromQuery] long leaveRequestId)
    {
        var accessList = new[] { 5001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            if (leaveRequestId < 0)
                return BadRequest(new { message = "Valid leaveRequestId is required." });

            var sessionUserId = APIHelper.GetActingUserId(_httpContextAccessor.HttpContext ?? HttpContext);
            var sp = "[dbo].[GetEmployeeLeaveRequestById]";
            var parameters = new[]
            {
                new SqlParameter("@LeaveRequestID", SqlDbType.BigInt) { Value = leaveRequestId },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt.Rows.Count > 0)
            {
                var list = APIHelper.ConvertAnonymousType(dt);
                return Ok(list[0]);
            }

            return NotFound(new { message = "Leave request not found or you do not have permission to view it." });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception)
        {
            return StatusCode(500, new { message = "An error occurred while calculating leave days." });
        }
    }

    /// <summary>
    /// GET Leave/GetMyLeaveApplicationSummary?leaveYear=2026
    /// Returns dashboard summary: employee details, request status counts, and available balances.
    /// AccessID: 5001 (Apply for Leave)
    /// </summary>
    [HttpGet("GetMyLeaveApplicationSummary")]
    [HttpPost("GetMyLeaveApplicationSummary")]
    public IActionResult GetMyLeaveApplicationSummary([FromQuery] int? leaveYear)
    {
        var accessList = new[] { 5001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            var sessionUserId = APIHelper.GetActingUserId(_httpContextAccessor.HttpContext ?? HttpContext);
            var sp = "[dbo].[GetEmployeeLeaveApplicationSummary]";
            var parameters = new[]
            {
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@LeaveYear", SqlDbType.Int)
                    { Value = (leaveYear.HasValue && leaveYear.Value > 0) ? (object)leaveYear.Value : DBNull.Value }
            };

            var ds = _dba.GetDataSet(sp, parameters);
            object? employeeInfo = null;
            object? statusCounts = null;
            var balances = new List<System.Dynamic.ExpandoObject>();
            var leaveTypes = new List<System.Dynamic.ExpandoObject>();

            if (ds.Tables.Count > 0 && ds.Tables[0].Rows.Count > 0)
            {
                var empList = APIHelper.ConvertAnonymousType(ds.Tables[0]);
                if (empList.Count > 0) employeeInfo = empList[0];
            }

            if (ds.Tables.Count > 1 && ds.Tables[1].Rows.Count > 0)
            {
                var countList = APIHelper.ConvertAnonymousType(ds.Tables[1]);
                if (countList.Count > 0) statusCounts = countList[0];
            }

            if (ds.Tables.Count > 2)
            {
                balances = APIHelper.ConvertAnonymousType(ds.Tables[2]);
            }

            if (ds.Tables.Count > 3)
            {
                leaveTypes = APIHelper.ConvertAnonymousType(ds.Tables[3]);
            }

            return Ok(new
            {
                employee = employeeInfo,
                counts = statusCounts,
                balances = balances,
                leaveTypes = leaveTypes
            });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception)
        {
            return StatusCode(500, new { message = "An error occurred while calculating leave days." });
        }
    }

    /// <summary>
    /// GET Leave/GetMyEligibleLeaveTypes?leaveYear=2026
    /// Returns all active company leave types with employee-specific balance, eligibility, and selectability.
    /// AccessID: 5001 (Apply for Leave)
    /// </summary>
    [HttpGet("GetMyEligibleLeaveTypes")]
    [HttpPost("GetMyEligibleLeaveTypes")]
    public IActionResult GetMyEligibleLeaveTypes([FromQuery] int? leaveYear)
    {
        var accessList = new[] { 5001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            var sessionUserId = APIHelper.GetActingUserId(_httpContextAccessor.HttpContext ?? HttpContext);
            var sp = "[dbo].[GetEmployeeEligibleLeaveTypes]";
            var parameters = new[]
            {
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@LeaveYear", SqlDbType.Int)
                    { Value = (leaveYear.HasValue && leaveYear.Value > 0) ? (object)leaveYear.Value : DBNull.Value },
                new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = DBNull.Value }
            };

            var dt = _dba.GetData(sp, parameters);
            var list = APIHelper.ConvertAnonymousType(dt);
            return Ok(list);
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception)
        {
            return StatusCode(500, new { message = "An error occurred while fetching eligible leave types." });
        }
    }

    /// <summary>
    /// POST Leave/UploadSupportingDocument
    /// Secure file upload for leave supporting documentation (PDF, JPG, PNG up to 5MB).
    /// Enforces magic byte inspection, random GUID filenames, and isolated storage.
    /// AccessID: 5001 (Apply for Leave)
    /// </summary>
    [HttpPost("UploadSupportingDocument")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> UploadSupportingDocument(IFormFile? file)
    {
        var accessList = new[] { 5001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions to upload documents." });try
        {
            if (file == null || file.Length == 0)
                return BadRequest(new { message = "No file was uploaded." });

            if (file.Length > MaxFileSizeBytes)
                return BadRequest(new { message = "File size exceeds the 5 MB limit." });

            var extension = Path.GetExtension(file.FileName);
            if (string.IsNullOrWhiteSpace(extension) || !AllowedExtensions.Contains(extension))
                return BadRequest(new { message = "Invalid file type. Only PDF, JPG, JPEG, and PNG files are allowed." });

            // Inspect magic bytes to verify actual file content
            using (var stream = file.OpenReadStream())
            {
                var headerBytes = new byte[8];
                var bytesRead = await stream.ReadAsync(headerBytes.AsMemory(0, headerBytes.Length));
                if (bytesRead < 4)
                    return BadRequest(new { message = "Uploaded file is corrupted or too small." });

                var extLower = extension.ToLowerInvariant();
                var isValidHeader = extLower switch
                {
                    ".pdf" => headerBytes[0] == 0x25 && headerBytes[1] == 0x50 && headerBytes[2] == 0x44 && headerBytes[3] == 0x46, // %PDF
                    ".jpg" or ".jpeg" => headerBytes[0] == 0xFF && headerBytes[1] == 0xD8 && headerBytes[2] == 0xFF,
                    ".png" => headerBytes[0] == 0x89 && headerBytes[1] == 0x50 && headerBytes[2] == 0x4E && headerBytes[3] == 0x47,
                    _ => false
                };

                if (!isValidHeader)
                    return BadRequest(new { message = "File signature does not match its declared extension." });
            }

            // Safe isolated storage directory outside wwwroot and frontend
            var uploadDir = Path.Combine(_env.ContentRootPath, "App_Data", "LeaveDocuments");
            if (!Directory.Exists(uploadDir))
                Directory.CreateDirectory(uploadDir);

            // Generate opaque random server-side filename
            var safeFileName = $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}";
            var targetFilePath = Path.Combine(uploadDir, safeFileName);

            await using (var fileStream = new FileStream(targetFilePath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await file.CopyToAsync(fileStream);
            }

            return Ok(new
            {
                success = true,
                message = "Supporting document uploaded successfully.",
                documentPath = safeFileName,
                filePath = safeFileName,
                originalFileName = Path.GetFileName(file.FileName),
                fileName = Path.GetFileName(file.FileName),
                fileSize = file.Length
            });
        }
        catch (Exception)
        {
            return StatusCode(500, new { message = "An error occurred while uploading the supporting document." });
        }
    }

    /// <summary>
    /// GET Leave/DownloadSupportingDocument?leaveRequestId=123
    /// Secure document download strictly enforcing request ownership.
    /// Approvers and System Administrators download via /LeaveApproval/DownloadSupportingDocument.
    /// AccessID: 5001 (Apply for Leave)
    /// </summary>
    [HttpGet("DownloadSupportingDocument")]
    public IActionResult DownloadSupportingDocument([FromQuery] long? leaveRequestId)
    {
        var accessList = new[] { 5001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions to download documents." });try
        {
            if (!leaveRequestId.HasValue || leaveRequestId.Value < 0)
                return BadRequest(new { message = "Valid leaveRequestId is required. Raw filename downloads are prohibited." });

            var sessionUserId = APIHelper.GetActingUserId(_httpContextAccessor.HttpContext ?? HttpContext);

            var query = @"
                SELECT TOP 1 r.[AttachmentPath], r.[EmployeeID], e.[LoginID]
                FROM [dbo].[GP_LeaveRequests] r
                JOIN [dbo].[GP_Employees] e ON r.[EmployeeID] = e.[EmployeeID]
                WHERE r.[LeaveRequestID] = @ReqID AND r.[IsActive] = 1;";

            var dt = _dba.GetDataByQuery(query, new[] { new SqlParameter("@ReqID", SqlDbType.BigInt) { Value = leaveRequestId.Value } });
            if (dt == null || dt.Rows.Count == 0)
                return NotFound(new { message = "Leave request not found." });

            var ownerLoginID = dt.Rows[0]["LoginID"]?.ToString();
            var targetFileName = dt.Rows[0]["AttachmentPath"]?.ToString();

            // Strict request ownership check: only the employee who submitted the request can download through this endpoint
            var isOwner = string.Equals(ownerLoginID, sessionUserId, StringComparison.OrdinalIgnoreCase);
            if (!isOwner)
                return StatusCode(403, new { message = "Access denied. You can only download supporting documents for your own leave requests." });

            if (string.IsNullOrWhiteSpace(targetFileName))
                return NotFound(new { message = "No supporting document is attached to this leave request." });

            // Prevent path traversal
            var safeName = Path.GetFileName(targetFileName);
            var filePath = Path.Combine(_env.ContentRootPath, "App_Data", "LeaveDocuments", safeName);

            if (!System.IO.File.Exists(filePath))
                return NotFound(new { message = "Supporting document not found on storage." });

            var ext = Path.GetExtension(safeName).ToLowerInvariant();
            var contentType = ext switch
            {
                ".pdf" => "application/pdf",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".png" => "image/png",
                _ => "application/octet-stream"
            };

            return PhysicalFile(filePath, contentType, safeName);
        }
        catch (Exception)
        {
            return StatusCode(500, new { message = "An error occurred while downloading the document." });
        }
    }

    /// <summary>
    /// GET LeaveRequest/GetMyDashboardCalendar?dateFrom=yyyy-MM-dd&dateTo=yyyy-MM-dd
    /// Returns self-scoped employee leave events, active holidays, and summary statistics.
    /// AccessID: 1001 (Dashboard) or 5001 (Apply Leave).
    /// </summary>
    [HttpGet("GetMyDashboardCalendar")]
    public IActionResult GetMyDashboardCalendar([FromQuery] string? dateFrom, [FromQuery] string? dateTo)
    {
        var accessList = new[] { 1001, 5001 };
        var httpContext = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.TryGetAuthenticatedUserId(httpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, httpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "Access denied." });try
        {
            var sessionUserId = APIHelper.GetActingUserId(httpContext);
            if (string.IsNullOrWhiteSpace(sessionUserId))
                return Unauthorized(new { success = false, message = "Session expired or invalid user." });

            DateTime parsedFrom;
            DateTime parsedTo;

            if (string.IsNullOrWhiteSpace(dateFrom))
                parsedFrom = new DateTime(DateTime.Today.Year, 1, 1);
            else if (!DateTime.TryParseExact(dateFrom, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out parsedFrom))
                return BadRequest(new { success = false, message = "Invalid dateFrom format. Expected yyyy-MM-dd." });

            if (string.IsNullOrWhiteSpace(dateTo))
                parsedTo = new DateTime(DateTime.Today.Year, 12, 31);
            else if (!DateTime.TryParseExact(dateTo, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out parsedTo))
                return BadRequest(new { success = false, message = "Invalid dateTo format. Expected yyyy-MM-dd." });

            if (parsedFrom > parsedTo)
                return BadRequest(new { success = false, message = "Start date cannot be after End date." });

            if ((parsedTo - parsedFrom).TotalDays > 550)
                return BadRequest(new { success = false, message = "Date range cannot exceed 18 months." });

            var sp = "[dbo].[GetMyDashboardCalendar]";
            var parameters = new[]
            {
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@DateFrom", SqlDbType.Date) { Value = parsedFrom.Date },
                new SqlParameter("@DateTo", SqlDbType.Date) { Value = parsedTo.Date }
            };

            var ds = _dba.GetDataSet(sp, parameters);
            if (ds == null || ds.Tables.Count < 3)
            {
                return StatusCode(500, new { success = false, message = "Failed to load calendar data." });
            }

            // Table 0: Metadata & Summary
            var metaRow = ds.Tables[0].Rows.Count > 0 ? ds.Tables[0].Rows[0] : null;
            bool isValid = metaRow != null && Convert.ToBoolean(metaRow["IsValid"]);
            bool isLinked = metaRow != null && Convert.ToBoolean(metaRow["IsLinkedToEmployee"]);
            string message = metaRow != null ? Convert.ToString(metaRow["Message"]) ?? "Success" : "Success";
            decimal approvedLeaveDays = metaRow != null ? Convert.ToDecimal(metaRow["ApprovedLeaveDays"]) : 0.0m;
            decimal pastLeaveDays = metaRow != null ? Convert.ToDecimal(metaRow["PastLeaveDays"]) : 0.0m;
            decimal upcomingLeaveDays = metaRow != null ? Convert.ToDecimal(metaRow["UpcomingLeaveDays"]) : 0.0m;
            int holidayCount = metaRow != null ? Convert.ToInt32(metaRow["HolidayCount"]) : 0;

            if (!isValid)
            {
                return BadRequest(new { success = false, message });
            }

            // Table 1: Leave Events
            var leaveEvents = new List<object>();
            foreach (DataRow row in ds.Tables[1].Rows)
            {
                leaveEvents.Add(new
                {
                    eventId = Convert.ToString(row["EventID"]),
                    eventType = Convert.ToString(row["EventType"]),
                    eventDate = Convert.ToDateTime(row["EventDate"]).ToString("yyyy-MM-dd"),
                    title = Convert.ToString(row["Title"]),
                    leaveRequestId = Convert.ToInt64(row["LeaveRequestID"]),
                    requestNumber = Convert.ToString(row["RequestNumber"]),
                    leaveTypeId = Convert.ToInt32(row["LeaveTypeID"]),
                    leaveTypeCode = Convert.ToString(row["LeaveTypeCode"]),
                    duration = Convert.ToDecimal(row["Duration"]),
                    isHalfDay = Convert.ToBoolean(row["IsHalfDay"]),
                    halfDayPeriod = row["HalfDayPeriod"] == DBNull.Value ? null : Convert.ToString(row["HalfDayPeriod"]),
                    status = Convert.ToString(row["Status"]),
                    cancellationStatus = row["CancellationStatus"] == DBNull.Value ? null : Convert.ToString(row["CancellationStatus"]),
                    isCancellationPending = Convert.ToBoolean(row["IsCancellationPending"]),
                    isHolidayOverlap = Convert.ToBoolean(row["IsHolidayOverlap"]),
                    isNonChargeable = Convert.ToBoolean(row["IsNonChargeable"]),
                    overlappingHolidayTitle = row["OverlappingHolidayTitle"] == DBNull.Value ? null : Convert.ToString(row["OverlappingHolidayTitle"]),
                    colorKey = Convert.ToString(row["ColorKey"])
                });
            }

            // Table 2: Holidays
            var holidayEvents = new List<object>();
            foreach (DataRow row in ds.Tables[2].Rows)
            {
                holidayEvents.Add(new
                {
                    eventId = Convert.ToString(row["EventID"]),
                    eventType = Convert.ToString(row["EventType"]),
                    eventDate = Convert.ToDateTime(row["EventDate"]).ToString("yyyy-MM-dd"),
                    title = Convert.ToString(row["Title"]),
                    holidayId = Convert.ToInt32(row["HolidayID"]),
                    holidayType = Convert.ToString(row["HolidayType"]),
                    sourceType = Convert.ToString(row["SourceType"]),
                    isHalfDay = Convert.ToBoolean(row["IsHalfDay"]),
                    halfDayPeriod = row["HalfDayPeriod"] == DBNull.Value ? null : Convert.ToString(row["HalfDayPeriod"]),
                    isBankHoliday = Convert.ToBoolean(row["IsBankHoliday"]),
                    isPublicHoliday = Convert.ToBoolean(row["IsPublicHoliday"]),
                    isMercantileHoliday = Convert.ToBoolean(row["IsMercantileHoliday"]),
                    isRecurring = Convert.ToBoolean(row["IsRecurring"]),
                    description = row["Description"] == DBNull.Value ? null : Convert.ToString(row["Description"]),
                    colorKey = Convert.ToString(row["ColorKey"])
                });
            }

            // Combined sorted events
            var allEvents = leaveEvents.Concat(holidayEvents).ToList();

            return Ok(new
            {
                success = true,
                isLinkedToEmployee = isLinked,
                message,
                dateFrom = parsedFrom.ToString("yyyy-MM-dd"),
                dateTo = parsedTo.ToString("yyyy-MM-dd"),
                events = allEvents,
                summary = new
                {
                    approvedLeaveDays,
                    pastLeaveDays,
                    upcomingLeaveDays,
                    holidayCount
                }
            });
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Error in GetMyDashboardCalendar");
            return StatusCode(500, new { success = false, message = "An error occurred while loading calendar data." });
        }
    }
}

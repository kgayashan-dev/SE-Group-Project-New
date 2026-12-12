using System.Data;
using System.Data.SqlClient;
using backend.HelperClasses;
using backend.Model;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles leave approval API requests, validation, and responses.
public class LeaveApprovalController : ControllerBase
{
    private const int CombinedApprovalAccessId = 5002;
    private const int ManagerApprovalAccessId = 5006;
    private const int HrApprovalAccessId = 5007;
    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;
    private readonly IWebHostEnvironment _env;
    private readonly backend.Services.Notification.INotificationService? _notificationService;
    private readonly ILogger<LeaveApprovalController>? _logger;

    public LeaveApprovalController(
        DBAccess dba,
        IHttpContextAccessor httpContextAccessor,
        APIHelper apiHelper,
        IWebHostEnvironment env,
        backend.Services.Notification.INotificationService? notificationService = null,
        ILogger<LeaveApprovalController>? logger = null)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
        _env = env;
        _notificationService = notificationService;
        _logger = logger;
    }

    // Performs notify manager leave decision for Level 1 review.
    private async Task NotifyManagerLeaveDecisionAsync(long leaveRequestId, long approvalId, string decisionUpper, string? comments, string actingUserId)
    {
        if (_notificationService == null) return;
        try
        {
            var dt = _dba.GetDataByQuery(@"
                SELECT TOP 1 r.EmployeeID, ISNULL(NULLIF(e.DisplayName, ''), e.FirstName + ISNULL(' ' + e.LastName, '')) AS EmployeeName,
                             r.StartDate, r.EndDate, lt.LeaveTypeName, r.RequestNumber
                FROM [dbo].[GP_LeaveRequests] r
                JOIN [dbo].[GP_Employees] e ON r.EmployeeID = e.EmployeeID
                JOIN [dbo].[GP_LeaveTypes] lt ON r.LeaveTypeID = lt.LeaveTypeID
                WHERE r.LeaveRequestID = @LID",
                new[] { new SqlParameter("@LID", SqlDbType.BigInt) { Value = leaveRequestId } });

            if (dt != null && dt.Rows.Count > 0)
            {
                var row = dt.Rows[0];
                var empId = Convert.ToInt32(row["EmployeeID"]);
                var empName = row["EmployeeName"]?.ToString() ?? "Employee";
                var leaveTypeName = row["LeaveTypeName"]?.ToString() ?? "Leave";
                var startDate = Convert.ToDateTime(row["StartDate"]).ToString("yyyy-MM-dd");
                var endDate = Convert.ToDateTime(row["EndDate"]).ToString("yyyy-MM-dd");

                var payload = new Dictionary<string, object?>
                {
                    ["EmployeeID"] = empId,
                    ["EmployeeName"] = empName,
                    ["LeaveType"] = leaveTypeName,
                    ["StartDate"] = startDate,
                    ["EndDate"] = endDate,
                    ["DecisionReason"] = comments ?? string.Empty,
                    ["ApprovalID"] = approvalId
                };

                if (decisionUpper == "APPROVED")
                {
                    // 1. Notify applicant that manager endorsed their request
                    await _notificationService.QueueOutboxEventAsync(
                        "LEAVE_MANAGER_APPROVED",
                        "Leave",
                        leaveRequestId.ToString(),
                        payload,
                        $"LEAVE_MGR_APPROVED:{leaveRequestId}:{approvalId}");

                    // 2. Notify HR that request is pending Level 2 review
                    await _notificationService.QueueOutboxEventAsync(
                        "LEAVE_HR_PENDING",
                        "Leave",
                        leaveRequestId.ToString(),
                        payload,
                        $"LEAVE_HR_PENDING:{leaveRequestId}:{approvalId}");
                }
                else if (decisionUpper == "RETURNED")
                {
                    // Level 1 returned for correction -> applicant only (HR receives nothing)
                    await _notificationService.QueueOutboxEventAsync(
                        "LEAVE_RETURNED",
                        "Leave",
                        leaveRequestId.ToString(),
                        payload,
                        $"LEAVE_MGR_RETURNED:{leaveRequestId}:{approvalId}");
                }
                else
                {
                    // Level 1 rejected -> applicant only (HR receives nothing)
                    await _notificationService.QueueOutboxEventAsync(
                        "LEAVE_REJECTED",
                        "Leave",
                        leaveRequestId.ToString(),
                        payload,
                        $"LEAVE_MGR_REJECTED:{leaveRequestId}:{approvalId}");
                }
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to queue outbox notification for manager decision on request {LeaveRequestId}", leaveRequestId);
        }
    }

    // Performs notify HR leave decision for Level 2 final review.
    private async Task NotifyHRLeaveDecisionAsync(long leaveRequestId, long approvalId, string decisionUpper, string? comments, string actingUserId)
    {
        if (_notificationService == null) return;
        try
        {
            var dt = _dba.GetDataByQuery(@"
                SELECT TOP 1 r.EmployeeID, ISNULL(NULLIF(e.DisplayName, ''), e.FirstName + ISNULL(' ' + e.LastName, '')) AS EmployeeName,
                             r.StartDate, r.EndDate, lt.LeaveTypeName, r.RequestNumber
                FROM [dbo].[GP_LeaveRequests] r
                JOIN [dbo].[GP_Employees] e ON r.EmployeeID = e.EmployeeID
                JOIN [dbo].[GP_LeaveTypes] lt ON r.LeaveTypeID = lt.LeaveTypeID
                WHERE r.LeaveRequestID = @LID",
                new[] { new SqlParameter("@LID", SqlDbType.BigInt) { Value = leaveRequestId } });

            if (dt != null && dt.Rows.Count > 0)
            {
                var row = dt.Rows[0];
                var empId = Convert.ToInt32(row["EmployeeID"]);
                var empName = row["EmployeeName"]?.ToString() ?? "Employee";
                var leaveTypeName = row["LeaveTypeName"]?.ToString() ?? "Leave";
                var startDate = Convert.ToDateTime(row["StartDate"]).ToString("yyyy-MM-dd");
                var endDate = Convert.ToDateTime(row["EndDate"]).ToString("yyyy-MM-dd");

                var payload = new Dictionary<string, object?>
                {
                    ["EmployeeID"] = empId,
                    ["EmployeeName"] = empName,
                    ["LeaveType"] = leaveTypeName,
                    ["StartDate"] = startDate,
                    ["EndDate"] = endDate,
                    ["DecisionReason"] = comments ?? string.Empty,
                    ["ApprovalID"] = approvalId
                };

                string eventCode = decisionUpper switch
                {
                    "APPROVED" => "LEAVE_APPROVED",
                    "RETURNED" => "LEAVE_RETURNED",
                    _ => "LEAVE_REJECTED"
                };

                await _notificationService.QueueOutboxEventAsync(
                    eventCode,
                    "Leave",
                    leaveRequestId.ToString(),
                    payload,
                    $"LEAVE_HR_{decisionUpper}:{leaveRequestId}:{approvalId}");
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to queue outbox notification for HR decision on request {LeaveRequestId}", leaveRequestId);
        }
    }

    /// <summary>
    /// POST LeaveApproval/GetManagerQueue
    /// Retrieves requests pending Level 1 review for the authenticated manager.
    /// AccessID: 5006 (Manager Leave Approvals)
    /// </summary>
    [HttpPost("GetManagerQueue")]
    [HttpGet("GetManagerQueue")]
    public IActionResult GetManagerQueue([FromBody] LeaveApprovalQueueFilter? filter)
    {
        var accessList = new[] { CombinedApprovalAccessId, ManagerApprovalAccessId };
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(403, new { message = "Access denied. Manager leave approval permission is required." });

        try
        {
            var sessionUserId = APIHelper.GetActingUserId(_httpContextAccessor.HttpContext ?? HttpContext);
            var sp = "[dbo].[GetManagerLeaveApprovalQueue]";
            var parameters = new[]
            {
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@LeaveRequestID", SqlDbType.BigInt)
                    { Value = (filter?.LeaveRequestId.HasValue == true && filter.LeaveRequestId.Value >= 0) ? (object)filter.LeaveRequestId.Value : DBNull.Value },
                new SqlParameter("@EmployeeID", SqlDbType.Int)
                    { Value = (filter?.EmployeeId.HasValue == true && filter.EmployeeId.Value > 0) ? (object)filter.EmployeeId.Value : DBNull.Value },
                new SqlParameter("@DepartmentID", SqlDbType.Int)
                    { Value = (filter?.DepartmentId.HasValue == true && filter.DepartmentId.Value > 0) ? (object)filter.DepartmentId.Value : DBNull.Value },
                new SqlParameter("@LeaveTypeID", SqlDbType.Int)
                    { Value = (filter?.LeaveTypeId.HasValue == true && filter.LeaveTypeId.Value > 0) ? (object)filter.LeaveTypeId.Value : DBNull.Value },
                new SqlParameter("@StartDate", SqlDbType.Date)
                    { Value = (!string.IsNullOrWhiteSpace(filter?.StartDate) && DateTime.TryParse(filter.StartDate, out var s)) ? (object)s.Date : DBNull.Value },
                new SqlParameter("@EndDate", SqlDbType.Date)
                    { Value = (!string.IsNullOrWhiteSpace(filter?.EndDate) && DateTime.TryParse(filter.EndDate, out var e)) ? (object)e.Date : DBNull.Value },
                new SqlParameter("@RequestStatus", SqlDbType.NVarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(filter?.RequestStatus) ? DBNull.Value : (object)filter.RequestStatus.Trim() },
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
            return StatusCode(500, new { message = "An error occurred while retrieving the manager approval queue." });
        }
    }

    /// <summary>
    /// POST LeaveApproval/GetHRQueue
    /// Retrieves requests pending Level 2 (HR) review.
    /// AccessID: 5007 (HR Leave Approvals)
    /// </summary>
    [HttpPost("GetHRQueue")]
    [HttpGet("GetHRQueue")]
    public IActionResult GetHRQueue([FromBody] LeaveApprovalQueueFilter? filter)
    {
        var accessList = new[] { CombinedApprovalAccessId, HrApprovalAccessId };
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(403, new { message = "Access denied. HR leave approval permission is required." });

        try
        {
            var sessionUserId = APIHelper.GetActingUserId(_httpContextAccessor.HttpContext ?? HttpContext);
            var sp = "[dbo].[GetHRLeaveApprovalQueue]";
            var parameters = new[]
            {
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@LeaveRequestID", SqlDbType.BigInt)
                    { Value = (filter?.LeaveRequestId.HasValue == true && filter.LeaveRequestId.Value >= 0) ? (object)filter.LeaveRequestId.Value : DBNull.Value },
                new SqlParameter("@EmployeeID", SqlDbType.Int)
                    { Value = (filter?.EmployeeId.HasValue == true && filter.EmployeeId.Value > 0) ? (object)filter.EmployeeId.Value : DBNull.Value },
                new SqlParameter("@DepartmentID", SqlDbType.Int)
                    { Value = (filter?.DepartmentId.HasValue == true && filter.DepartmentId.Value > 0) ? (object)filter.DepartmentId.Value : DBNull.Value },
                new SqlParameter("@LeaveTypeID", SqlDbType.Int)
                    { Value = (filter?.LeaveTypeId.HasValue == true && filter.LeaveTypeId.Value > 0) ? (object)filter.LeaveTypeId.Value : DBNull.Value },
                new SqlParameter("@StartDate", SqlDbType.Date)
                    { Value = (!string.IsNullOrWhiteSpace(filter?.StartDate) && DateTime.TryParse(filter.StartDate, out var s)) ? (object)s.Date : DBNull.Value },
                new SqlParameter("@EndDate", SqlDbType.Date)
                    { Value = (!string.IsNullOrWhiteSpace(filter?.EndDate) && DateTime.TryParse(filter.EndDate, out var e)) ? (object)e.Date : DBNull.Value },
                new SqlParameter("@RequestStatus", SqlDbType.NVarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(filter?.RequestStatus) ? DBNull.Value : (object)filter.RequestStatus.Trim() },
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
            return StatusCode(500, new { message = "An error occurred while retrieving the HR approval queue." });
        }
    }

    /// <summary>
    /// GET LeaveApproval/GetRequestById?leaveRequestId=123
    /// Full request details, employee balance, history, and actionability flags.
    /// AccessID: 5006 or 5007
    /// </summary>
    [HttpGet("GetRequestById")]
    [HttpPost("GetRequestById")]
    public IActionResult GetRequestById([FromQuery] long? leaveRequestId, [FromQuery] long? leaveRequestID, [FromQuery] long? id)
    {
        var accessList = new[] { CombinedApprovalAccessId, ManagerApprovalAccessId, HrApprovalAccessId };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            var resolvedId = leaveRequestId ?? leaveRequestID ?? id ?? -1;
            if (resolvedId < 0)
                return BadRequest(new { message = "Valid leaveRequestId is required." });

            var sessionUserId = APIHelper.GetActingUserId(_httpContextAccessor.HttpContext ?? HttpContext);
            var sp = "[dbo].[GetLeaveApprovalRequestById]";
            var parameters = new[]
            {
                new SqlParameter("@LeaveRequestID", SqlDbType.BigInt) { Value = resolvedId },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId }
            };

            var ds = _dba.GetDataSet(sp, parameters);
            if (ds == null || ds.Tables.Count == 0 || ds.Tables[0].Rows.Count == 0)
                return NotFound(new { message = "Leave request was not found or you do not have permission to view it." });

            object? requestData = null;
            object? balanceData = null;
            var historyData = new List<System.Dynamic.ExpandoObject>();

            if (ds.Tables[0].Rows.Count > 0)
            {
                var reqList = APIHelper.ConvertAnonymousType(ds.Tables[0]);
                if (reqList.Count > 0) requestData = reqList[0];
            }

            if (ds.Tables.Count > 1 && ds.Tables[1].Rows.Count > 0)
            {
                var balList = APIHelper.ConvertAnonymousType(ds.Tables[1]);
                if (balList.Count > 0) balanceData = balList[0];
            }

            if (ds.Tables.Count > 2)
            {
                historyData = APIHelper.ConvertAnonymousType(ds.Tables[2]);
            }

            return Ok(new
            {
                request = requestData,
                balance = balanceData,
                history = historyData
            });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception)
        {
            return StatusCode(500, new { message = "An error occurred while loading request details." });
        }
    }

    /// <summary>
    /// POST LeaveApproval/ProcessManagerDecision
    /// Executes Level 1 (Manager) decision.
    /// AccessID: 5006 (Manager Leave Approvals)
    /// </summary>
    [HttpPost("ProcessManagerDecision")]
    public async Task<IActionResult> ProcessManagerDecision([FromBody] ProcessLeaveDecisionRequest request)
    {
        var accessList = new[] { CombinedApprovalAccessId, ManagerApprovalAccessId };
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(403, new { message = "Access denied. Manager leave approval permission is required." });

        try
        {
            if (request == null)
                return BadRequest(new { message = "Request payload is required." });

            if (request.LeaveRequestId < 0)
                return BadRequest(new { message = "Valid leaveRequestId is required." });

            var decisionUpper = request.Decision.Trim().ToUpperInvariant();
            if (decisionUpper != "APPROVED" && decisionUpper != "REJECTED" && decisionUpper != "RETURNED")
                return BadRequest(new { message = "Invalid decision. Allowed values are APPROVED, REJECTED, or RETURNED." });

            if ((decisionUpper == "REJECTED" || decisionUpper == "RETURNED") && string.IsNullOrWhiteSpace(request.Comments))
                return BadRequest(new { message = "Comments are mandatory when rejecting or returning a leave request." });

            var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
            var sessionUserId = APIHelper.GetActingUserId(httpCtx);
            var ipAddress = httpCtx.Connection.RemoteIpAddress?.ToString();
            var userAgent = httpCtx.Request.Headers["User-Agent"].ToString();

            var sp = "[dbo].[ProcessManagerLeaveDecision]";
            var parameters = new[]
            {
                new SqlParameter("@LeaveRequestID", SqlDbType.BigInt) { Value = request.LeaveRequestId },
                new SqlParameter("@Decision", SqlDbType.NVarChar, 50) { Value = decisionUpper },
                new SqlParameter("@Comments", SqlDbType.NVarChar, 1000)
                    { Value = string.IsNullOrWhiteSpace(request.Comments) ? DBNull.Value : (object)request.Comments.Trim() },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress },
                new SqlParameter("@UserAgent", SqlDbType.NVarChar, 255)
                    { Value = string.IsNullOrWhiteSpace(userAgent) ? DBNull.Value : (object)userAgent }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt != null && dt.Rows.Count > 0)
            {
                long approvalId = 0;
                if (dt.Columns.Contains("LeaveApprovalID") && dt.Rows[0]["LeaveApprovalID"] != DBNull.Value)
                    approvalId = Convert.ToInt64(dt.Rows[0]["LeaveApprovalID"]);
                else if (dt.Columns.Contains("ApprovalID") && dt.Rows[0]["ApprovalID"] != DBNull.Value)
                    approvalId = Convert.ToInt64(dt.Rows[0]["ApprovalID"]);

                if (approvalId > 0)
                {
                    await NotifyManagerLeaveDecisionAsync(request.LeaveRequestId, approvalId, decisionUpper, request.Comments, sessionUserId);
                }
                else
                {
                    _logger?.LogWarning("ProcessManagerLeaveDecision did not return a valid LeaveApprovalID for request {LeaveRequestId}. Outbox notification skipped.", request.LeaveRequestId);
                }

                var list = APIHelper.ConvertAnonymousType(dt);
                return Ok(list[0]);
            }

            return Ok(new { success = true, message = "Manager decision processed successfully." });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception)
        {
            return StatusCode(500, new { message = "An error occurred while processing the manager decision." });
        }
    }

    /// <summary>
    /// POST LeaveApproval/ProcessHRDecision
    /// Executes Level 2 (HR Final) decision. Atomically converts PendingDays to UsedDays upon approval.
    /// AccessID: 5007 (HR Leave Approvals)
    /// </summary>
    [HttpPost("ProcessHRDecision")]
    public async Task<IActionResult> ProcessHRDecision([FromBody] ProcessLeaveDecisionRequest request)
    {
        var accessList = new[] { CombinedApprovalAccessId, HrApprovalAccessId };
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(403, new { message = "Access denied. HR leave approval permission is required." });

        try
        {
            if (request == null)
                return BadRequest(new { message = "Request payload is required." });

            if (request.LeaveRequestId < 0)
                return BadRequest(new { message = "Valid leaveRequestId is required." });

            var decisionUpper = request.Decision.Trim().ToUpperInvariant();
            if (decisionUpper != "APPROVED" && decisionUpper != "REJECTED" && decisionUpper != "RETURNED")
                return BadRequest(new { message = "Invalid decision. Allowed values are APPROVED, REJECTED, or RETURNED." });

            if ((decisionUpper == "REJECTED" || decisionUpper == "RETURNED") && string.IsNullOrWhiteSpace(request.Comments))
                return BadRequest(new { message = "Comments are mandatory when rejecting or returning a leave request." });

            var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
            var sessionUserId = APIHelper.GetActingUserId(httpCtx);
            var ipAddress = httpCtx.Connection.RemoteIpAddress?.ToString();
            var userAgent = httpCtx.Request.Headers["User-Agent"].ToString();

            var sp = "[dbo].[ProcessHRLeaveDecision]";
            var parameters = new[]
            {
                new SqlParameter("@LeaveRequestID", SqlDbType.BigInt) { Value = request.LeaveRequestId },
                new SqlParameter("@Decision", SqlDbType.NVarChar, 50) { Value = decisionUpper },
                new SqlParameter("@Comments", SqlDbType.NVarChar, 1000)
                    { Value = string.IsNullOrWhiteSpace(request.Comments) ? DBNull.Value : (object)request.Comments.Trim() },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress },
                new SqlParameter("@UserAgent", SqlDbType.NVarChar, 255)
                    { Value = string.IsNullOrWhiteSpace(userAgent) ? DBNull.Value : (object)userAgent }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt != null && dt.Rows.Count > 0)
            {
                long approvalId = 0;
                if (dt.Columns.Contains("LeaveApprovalID") && dt.Rows[0]["LeaveApprovalID"] != DBNull.Value)
                    approvalId = Convert.ToInt64(dt.Rows[0]["LeaveApprovalID"]);
                else if (dt.Columns.Contains("ApprovalID") && dt.Rows[0]["ApprovalID"] != DBNull.Value)
                    approvalId = Convert.ToInt64(dt.Rows[0]["ApprovalID"]);

                if (approvalId > 0)
                {
                    await NotifyHRLeaveDecisionAsync(request.LeaveRequestId, approvalId, decisionUpper, request.Comments, sessionUserId);
                }
                else
                {
                    _logger?.LogWarning("ProcessHRLeaveDecision did not return a valid LeaveApprovalID for request {LeaveRequestId}. Outbox notification skipped.", request.LeaveRequestId);
                }

                var list = APIHelper.ConvertAnonymousType(dt);
                return Ok(list[0]);
            }

            return Ok(new { success = true, message = "HR final decision processed successfully." });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception)
        {
            return StatusCode(500, new { message = "An error occurred while processing the HR decision." });
        }
    }

    /// <summary>
    /// GET LeaveApproval/GetApprovalHistory?leaveRequestId=123
    /// Retrieves full chronological approval actions for a request.
    /// AccessID: 5006 or 5007
    /// </summary>
    [HttpGet("GetApprovalHistory")]
    [HttpPost("GetApprovalHistory")]
    public IActionResult GetApprovalHistory([FromQuery] long? leaveRequestId, [FromQuery] long? leaveRequestID, [FromQuery] long? id)
    {
        var accessList = new[] { CombinedApprovalAccessId, ManagerApprovalAccessId, HrApprovalAccessId };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            var resolvedId = leaveRequestId ?? leaveRequestID ?? id ?? -1;
            if (resolvedId < 0)
                return BadRequest(new { message = "Valid leaveRequestId is required." });

            var sessionUserId = APIHelper.GetActingUserId(_httpContextAccessor.HttpContext ?? HttpContext);
            var sp = "[dbo].[GetLeaveRequestApprovalHistory]";
            var parameters = new[]
            {
                new SqlParameter("@LeaveRequestID", SqlDbType.BigInt) { Value = resolvedId },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId }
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
            return StatusCode(500, new { message = "An error occurred while loading approval history." });
        }
    }

    /// <summary>
    /// GET LeaveApproval/GetDashboardSummary
    /// Retrieves personalized metrics (Pending Manager, Pending HR, Approved Today, etc.).
    /// AccessID: 5006 or 5007
    /// </summary>
    [HttpGet("GetDashboardSummary")]
    [HttpGet("GetLeaveApprovalSummary")]
    [HttpPost("GetDashboardSummary")]
    [HttpPost("GetLeaveApprovalSummary")]
    // Returns the result produced by get dashboard summary.
    public IActionResult GetDashboardSummary()
    {
        var accessList = new[] { CombinedApprovalAccessId, ManagerApprovalAccessId, HrApprovalAccessId };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied." });try
        {
            var sessionUserId = APIHelper.GetActingUserId(_httpContextAccessor.HttpContext ?? HttpContext);
            var sp = "[dbo].[GetLeaveApprovalDashboardSummary]";
            var parameters = new[]
            {
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt != null && dt.Rows.Count > 0)
            {
                var list = APIHelper.ConvertAnonymousType(dt);
                return Ok(list[0]);
            }

            return Ok(new
            {
                pendingManagerCount = 0,
                pendingHRCount = 0,
                approvedTodayCount = 0,
                rejectedTodayCount = 0,
                returnedTodayCount = 0,
                totalActionableCount = 0
            });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception)
        {
            return StatusCode(500, new { message = "An error occurred while loading dashboard summary." });
        }
    }

    /// <summary>
    /// GET LeaveApproval/DownloadSupportingDocument?leaveRequestId=123
    /// Secure document download enforcing Manager or HR leave-approval permission.
    /// </summary>
    [HttpGet("DownloadSupportingDocument")]
    public IActionResult DownloadSupportingDocument([FromQuery] long? leaveRequestId, [FromQuery] long? leaveRequestID, [FromQuery] long? id)
    {
        var accessList = new[] { CombinedApprovalAccessId, ManagerApprovalAccessId, HrApprovalAccessId };
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(403, new { message = "Access denied. Leave approval permission is required to download this document." });

        try
        {
            var resolvedId = leaveRequestId ?? leaveRequestID ?? id ?? -1;
            if (resolvedId < 0)
                return BadRequest(new { message = "Valid leaveRequestId is required. Raw filename downloads are prohibited." });

            var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
            var sessionUserId = APIHelper.GetActingUserId(httpCtx);

            // Fetch request attachment path and request details
            var query = @"
                SELECT TOP 1
                    r.[LeaveRequestID],
                    r.[RequestNumber],
                    r.[AttachmentPath],
                    r.[EmployeeID],
                    e.[EmployeeNumber],
                    ISNULL(NULLIF(e.[DisplayName], ''), e.[FirstName] + ISNULL(' ' + e.[LastName], '')) AS [EmployeeName]
                FROM [dbo].[GP_LeaveRequests] r
                JOIN [dbo].[GP_Employees] e ON r.[EmployeeID] = e.[EmployeeID]
                WHERE r.[LeaveRequestID] = @ReqID AND r.[IsActive] = 1;";

            var dt = _dba.GetDataByQuery(query, new[] { new SqlParameter("@ReqID", SqlDbType.BigInt) { Value = resolvedId } });
            if (dt == null || dt.Rows.Count == 0)
                return NotFound(new { message = "Leave request not found." });

            var row = dt.Rows[0];
            var targetFileName = row["AttachmentPath"]?.ToString();
            var requestNumber = row["RequestNumber"]?.ToString();
            var employeeName = row["EmployeeName"]?.ToString();
            var employeeNumber = row["EmployeeNumber"]?.ToString();

            if (string.IsNullOrWhiteSpace(targetFileName))
                return NotFound(new { message = "No supporting document is attached to this leave request." });

            var safeName = Path.GetFileName(targetFileName);
            var filePath = Path.Combine(_env.ContentRootPath, "App_Data", "LeaveDocuments", safeName);

            if (!System.IO.File.Exists(filePath))
                return NotFound(new { message = "Supporting document not found on storage." });

            // Audit the document download via usp_InsertAuditTrail
            try
            {
                var ipAddress = httpCtx.Connection.RemoteIpAddress?.ToString();
                var userAgent = httpCtx.Request.Headers["User-Agent"].ToString();
                var narration = $"Supporting document for Leave Request {requestNumber} ({employeeName}, {employeeNumber}) downloaded by approver {sessionUserId}.";

                var auditParams = new[]
                {
                    new SqlParameter("@TableName", SqlDbType.NVarChar, 100) { Value = "GP_LeaveRequests" },
                    new SqlParameter("@RecordId", SqlDbType.BigInt) { Value = resolvedId },
                    new SqlParameter("@ActionType", SqlDbType.VarChar, 50) { Value = "DOCUMENT_DOWNLOAD" },
                    new SqlParameter("@Module", SqlDbType.NVarChar, 100) { Value = "Leave Management" },
                    new SqlParameter("@Narration", SqlDbType.NVarChar, -1) { Value = narration },
                    new SqlParameter("@UserId", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                    new SqlParameter("@UserRole", SqlDbType.NVarChar, 100) { Value = "APPROVAL_USER" },
                    new SqlParameter("@IPAddress", SqlDbType.VarChar, 50) { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress },
                    new SqlParameter("@UserAgent", SqlDbType.NVarChar, 255) { Value = string.IsNullOrWhiteSpace(userAgent) ? DBNull.Value : (object)userAgent }
                };
                _dba.ExecuteCommand("[dbo].[usp_InsertAuditTrail]", auditParams);
            }
            catch
            {
                // Non-fatal audit log failure
            }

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
}

using System.Data;
using System.Data.SqlClient;
using backend.HelperClasses;
using backend.Model;
using backend.Services.Notification;
using Microsoft.AspNetCore.Mvc;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles leave cancellation API requests, validation, and responses.
public class LeaveCancellationController : ControllerBase
{
    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;
    private readonly INotificationService? _notificationService;

    public LeaveCancellationController(
        DBAccess dba,
        IHttpContextAccessor httpContextAccessor,
        APIHelper apiHelper,
        INotificationService? notificationService = null)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
        _notificationService = notificationService;
    }

    /// <summary>
    /// POST LeaveCancellation/SubmitCancellationRequest
    /// Submits a cancellation request for an approved leave request.
    /// AccessID: 5001 (Apply for Leave)
    /// </summary>
    [HttpPost("SubmitCancellationRequest")]
    public IActionResult SubmitCancellationRequest([FromBody] SubmitLeaveCancellationRequestModel request)
    {
        var accessList = new[] { 5001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions to submit leave cancellation requests (AccessID: 5001)." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request payload is required." });

            if (request.LeaveRequestId < 0)
                return BadRequest(new { message = "Valid leaveRequestId is required." });

            if (string.IsNullOrWhiteSpace(request.CancellationReason))
                return BadRequest(new { message = "Cancellation reason is mandatory." });

            if (request.CancellationReason.Trim().Length > 1000)
                return BadRequest(new { message = "Cancellation reason cannot exceed 1000 characters." });

            var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
            var sessionUserId = APIHelper.GetActingUserId(httpCtx);
            var ipAddress = httpCtx.Connection.RemoteIpAddress?.ToString();
            var userAgent = httpCtx.Request.Headers["User-Agent"].ToString();

            var sp = "[dbo].[SubmitLeaveCancellationRequest]";
            var parameters = new[]
            {
                new SqlParameter("@LeaveRequestID", SqlDbType.BigInt) { Value = request.LeaveRequestId },
                new SqlParameter("@CancellationReason", SqlDbType.NVarChar, 1000) { Value = request.CancellationReason.Trim() },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress },
                new SqlParameter("@UserAgent", SqlDbType.NVarChar, 255)
                    { Value = string.IsNullOrWhiteSpace(userAgent) ? DBNull.Value : (object)userAgent }
            };

            var dt = _dba.GetData(sp, parameters);

            if (_notificationService != null)
            {
                try
                {
                    var detailsDt = _dba.GetDataByQuery(@"
                        SELECT TOP 1 r.EmployeeID, e.DisplayName, e.FirstName, e.LastName, r.StartDate, r.EndDate, lt.LeaveTypeName
                        FROM [dbo].[GP_LeaveRequests] r
                        JOIN [dbo].[GP_Employees] e ON r.EmployeeID = e.EmployeeID
                        JOIN [dbo].[GP_LeaveTypes] lt ON r.LeaveTypeID = lt.LeaveTypeID
                        WHERE r.LeaveRequestID = @LID",
                        new[] { new SqlParameter("@LID", SqlDbType.BigInt) { Value = request.LeaveRequestId } });

                    if (detailsDt != null && detailsDt.Rows.Count > 0)
                    {
                        var dRow = detailsDt.Rows[0];
                        var empId = Convert.ToInt32(dRow["EmployeeID"]);
                        var empName = dRow["DisplayName"]?.ToString();
                        if (string.IsNullOrWhiteSpace(empName))
                            empName = $"{dRow["FirstName"]} {dRow["LastName"]}".Trim();

                        _ = _notificationService.QueueOutboxEventAsync(
                            "LEAVE_CANCEL_REQUESTED",
                            "Leave",
                            request.LeaveRequestId.ToString(),
                            new Dictionary<string, object?>
                            {
                                ["EmployeeID"] = empId,
                                ["EmployeeName"] = empName,
                                ["LeaveType"] = dRow["LeaveTypeName"]?.ToString() ?? "Leave",
                                ["StartDate"] = Convert.ToDateTime(dRow["StartDate"]).ToString("yyyy-MM-dd"),
                                ["EndDate"] = Convert.ToDateTime(dRow["EndDate"]).ToString("yyyy-MM-dd"),
                                ["Reason"] = request.CancellationReason.Trim()
                            },
                            $"LEAVE_CANCEL_REQUESTED:{request.LeaveRequestId}:{DateTime.UtcNow:yyyyMMddHHmmss}");
                    }
                }
                catch
                {
                }
            }

            if (dt != null && dt.Rows.Count > 0)
            {
                var list = APIHelper.ConvertAnonymousType(dt);
                return Ok(list[0]);
            }

            return Ok(new { success = true, message = "Leave cancellation request submitted successfully." });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception)
        {
            return StatusCode(500, new { message = "An error occurred while submitting your cancellation request." });
        }
    }

    /// <summary>
    /// POST LeaveCancellation/GetMyCancellationRequests
    /// Retrieves all cancellation requests submitted by the authenticated employee.
    /// AccessID: 5001 (Apply for Leave / My Requests)
    /// </summary>
    [HttpPost("GetMyCancellationRequests")]
    [HttpGet("GetMyCancellationRequests")]
    public IActionResult GetMyCancellationRequests([FromBody] GetMyLeaveCancellationRequestsFilter? filter)
    {
        var accessList = new[] { 5001 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions to view leave cancellation requests (AccessID: 5001)." });try
        {
            var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
            var sessionUserId = APIHelper.GetActingUserId(httpCtx);

            var sp = "[dbo].[GetMyLeaveCancellationRequests]";
            var parameters = new[]
            {
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@LeaveRequestID", SqlDbType.BigInt)
                    { Value = (filter?.LeaveRequestId.HasValue == true && filter.LeaveRequestId.Value >= 0) ? (object)filter.LeaveRequestId.Value : DBNull.Value },
                new SqlParameter("@CancellationStatus", SqlDbType.NVarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(filter?.CancellationStatus) ? DBNull.Value : (object)filter.CancellationStatus.Trim().ToUpperInvariant() }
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
            return StatusCode(500, new { message = "An error occurred while loading your cancellation requests." });
        }
    }

    /// <summary>
    /// POST LeaveCancellation/GetCancellationApprovalQueue
    /// Retrieves active cancellation requests awaiting decision.
    /// AccessID: 5005 (Leave Cancellation Approvals)
    /// </summary>
    [HttpPost("GetCancellationApprovalQueue")]
    [HttpGet("GetCancellationApprovalQueue")]
    public IActionResult GetCancellationApprovalQueue([FromBody] GetLeaveCancellationQueueFilter? filter)
    {
        var accessList = new[] { 5005 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Leave Cancellation Approvals (AccessID: 5005)." });try
        {
            var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
            var sessionUserId = APIHelper.GetActingUserId(httpCtx);

            var sp = "[dbo].[GetLeaveCancellationApprovalQueue]";
            var parameters = new[]
            {
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@DepartmentID", SqlDbType.Int)
                    { Value = (filter?.DepartmentId.HasValue == true && filter.DepartmentId.Value > 0) ? (object)filter.DepartmentId.Value : DBNull.Value },
                new SqlParameter("@LeaveTypeID", SqlDbType.Int)
                    { Value = (filter?.LeaveTypeId.HasValue == true && filter.LeaveTypeId.Value > 0) ? (object)filter.LeaveTypeId.Value : DBNull.Value },
                new SqlParameter("@CancellationStatus", SqlDbType.NVarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(filter?.Status) ? (object)DBNull.Value : filter.Status.Trim().ToUpperInvariant() },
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
            return StatusCode(500, new { message = "An error occurred while loading the cancellation approval queue." });
        }
    }

    /// <summary>
    /// GET LeaveCancellation/GetCancellationRequestById
    /// Retrieves cancellation details, balance context, and history.
    /// AccessID: 5005 (Approvers) or 5001 (Request Owner)
    /// </summary>
    [HttpGet("GetCancellationRequestById")]
    [HttpPost("GetCancellationRequestById")]
    public IActionResult GetCancellationRequestById(
        [FromQuery] long? cancellationRequestId,
        [FromQuery] long? leaveRequestId,
        [FromQuery] long? id)
    {
        var hasApproverAccess = _apiHelper.AccessValidate(new[] { 5005 }, _httpContextAccessor.HttpContext ?? HttpContext);
        var hasEmployeeAccess = _apiHelper.AccessValidate(new[] { 5001 }, _httpContextAccessor.HttpContext ?? HttpContext);

        if (!hasApproverAccess && !hasEmployeeAccess)
            return Unauthorized(new { message = "Access denied. Insufficient permissions to view cancellation details." });

        try
        {
            var resolvedCancId = cancellationRequestId ?? (id.HasValue && id.Value >= 0 ? id : null);
            var resolvedLeaveId = leaveRequestId;

            if ((!resolvedCancId.HasValue || resolvedCancId.Value < 0) && (!resolvedLeaveId.HasValue || resolvedLeaveId.Value < 0))
                return BadRequest(new { message = "Valid cancellationRequestId or leaveRequestId is required." });

            var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
            var sessionUserId = APIHelper.GetActingUserId(httpCtx);

            var sp = "[dbo].[GetLeaveCancellationRequestById]";
            var parameters = new[]
            {
                new SqlParameter("@CancellationRequestID", SqlDbType.BigInt)
                    { Value = resolvedCancId.HasValue ? (object)resolvedCancId.Value : DBNull.Value },
                new SqlParameter("@LeaveRequestID", SqlDbType.BigInt)
                    { Value = resolvedLeaveId.HasValue ? (object)resolvedLeaveId.Value : DBNull.Value },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId }
            };

            var ds = _dba.GetDataSet(sp, parameters);
            if (ds == null || ds.Tables.Count == 0 || ds.Tables[0].Rows.Count == 0)
                return NotFound(new { message = "Cancellation request not found." });

            var requestRow = ds.Tables[0].Rows[0];

            // Ownership check for non-approvers
            if (!hasApproverAccess)
            {
                var ownerQuery = @"
                    SELECT TOP 1 e.[LoginID]
                    FROM [dbo].[GP_LeaveCancellationRequests] c
                    JOIN [dbo].[GP_Employees] e ON c.[EmployeeID] = e.[EmployeeID]
                    WHERE c.[CancellationRequestID] = @CID;";

                var cid = Convert.ToInt64(requestRow["CancellationRequestID"]);
                var ownerDt = _dba.GetDataByQuery(ownerQuery, new[] { new SqlParameter("@CID", SqlDbType.BigInt) { Value = cid } });
                if (ownerDt == null || ownerDt.Rows.Count == 0 || !string.Equals(ownerDt.Rows[0]["LoginID"]?.ToString(), sessionUserId, StringComparison.OrdinalIgnoreCase))
                {
                    return Unauthorized(new { message = "Access denied. You can only view your own cancellation requests." });
                }
            }

            object? cancellationData = null;
            object? balanceData = null;
            var historyData = new List<System.Dynamic.ExpandoObject>();

            if (ds.Tables[0].Rows.Count > 0)
            {
                var reqList = APIHelper.ConvertAnonymousType(ds.Tables[0]);
                if (reqList.Count > 0) cancellationData = reqList[0];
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
                request = cancellationData,
                cancellationRequest = cancellationData,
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
            return StatusCode(500, new { message = "An error occurred while loading cancellation details." });
        }
    }

    /// <summary>
    /// POST LeaveCancellation/ProcessCancellationDecision
    /// Approves or rejects a pending leave cancellation request.
    /// AccessID: 5005 (Leave Cancellation Approvals)
    /// </summary>
    [HttpPost("ProcessCancellationDecision")]
    public IActionResult ProcessCancellationDecision([FromBody] ProcessLeaveCancellationDecisionRequest request)
    {
        var accessList = new[] { 5005 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Leave Cancellation Approvals (AccessID: 5005)." });try
        {
            if (request == null)
                return BadRequest(new { message = "Request payload is required." });

            if (request.CancellationRequestId < 0)
                return BadRequest(new { message = "Valid cancellationRequestId is required." });

            var decisionUpper = request.Decision.Trim().ToUpperInvariant();
            if (decisionUpper == "APPROVE") decisionUpper = "APPROVED";
            if (decisionUpper == "REJECT")  decisionUpper = "REJECTED";

            if (decisionUpper != "APPROVED" && decisionUpper != "REJECTED")
                return BadRequest(new { message = "Invalid decision. Allowed values are APPROVED or REJECTED." });

            if (decisionUpper == "REJECTED" && string.IsNullOrWhiteSpace(request.ReviewerRemarks))
                return BadRequest(new { message = "Reviewer remarks are mandatory when rejecting a cancellation request." });

            var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
            var sessionUserId = APIHelper.GetActingUserId(httpCtx);
            var ipAddress = httpCtx.Connection.RemoteIpAddress?.ToString();
            var userAgent = httpCtx.Request.Headers["User-Agent"].ToString();

            var sp = "[dbo].[ProcessLeaveCancellationDecision]";
            var parameters = new[]
            {
                new SqlParameter("@CancellationRequestID", SqlDbType.BigInt) { Value = request.CancellationRequestId },
                new SqlParameter("@Decision", SqlDbType.NVarChar, 50) { Value = decisionUpper },
                new SqlParameter("@ReviewerRemarks", SqlDbType.NVarChar, 1000)
                    { Value = string.IsNullOrWhiteSpace(request.ReviewerRemarks) ? DBNull.Value : (object)request.ReviewerRemarks.Trim() },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress },
                new SqlParameter("@UserAgent", SqlDbType.NVarChar, 255)
                    { Value = string.IsNullOrWhiteSpace(userAgent) ? DBNull.Value : (object)userAgent }
            };

            var dt = _dba.GetData(sp, parameters);

            if (_notificationService != null && decisionUpper == "APPROVED")
            {
                try
                {
                    var detailsDt = _dba.GetDataByQuery(@"
                        SELECT TOP 1 r.EmployeeID, e.DisplayName, e.FirstName, e.LastName, r.StartDate, r.EndDate, lt.LeaveTypeName
                        FROM [dbo].[GP_LeaveCancellationRequests] c
                        JOIN [dbo].[GP_LeaveRequests] r ON c.LeaveRequestID = r.LeaveRequestID
                        JOIN [dbo].[GP_Employees] e ON r.EmployeeID = e.EmployeeID
                        JOIN [dbo].[GP_LeaveTypes] lt ON r.LeaveTypeID = lt.LeaveTypeID
                        WHERE c.CancellationRequestID = @CID",
                        new[] { new SqlParameter("@CID", SqlDbType.BigInt) { Value = request.CancellationRequestId } });

                    if (detailsDt != null && detailsDt.Rows.Count > 0)
                    {
                        var dRow = detailsDt.Rows[0];
                        var empId = Convert.ToInt32(dRow["EmployeeID"]);

                        _ = _notificationService.QueueOutboxEventAsync(
                            "LEAVE_CANCELLED",
                            "Leave",
                            request.CancellationRequestId.ToString(),
                            new Dictionary<string, object?>
                            {
                                ["EmployeeID"] = empId,
                                ["LeaveType"] = dRow["LeaveTypeName"]?.ToString() ?? "Leave",
                                ["StartDate"] = Convert.ToDateTime(dRow["StartDate"]).ToString("yyyy-MM-dd"),
                                ["EndDate"] = Convert.ToDateTime(dRow["EndDate"]).ToString("yyyy-MM-dd")
                            },
                            $"LEAVE_CANCELLED:{request.CancellationRequestId}:{DateTime.UtcNow:yyyyMMddHHmmss}");
                    }
                }
                catch
                {
                }
            }

            if (dt != null && dt.Rows.Count > 0)
            {
                var list = APIHelper.ConvertAnonymousType(dt);
                return Ok(list[0]);
            }

            return Ok(new { success = true, message = "Cancellation decision processed successfully." });
        }
        catch (SqlException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (Exception)
        {
            return StatusCode(500, new { message = "An error occurred while processing the cancellation decision." });
        }
    }

    /// <summary>
    /// GET LeaveCancellation/GetCancellationHistory
    /// Chronological decision history for a leave request's cancellations.
    /// AccessID: 5005 (Approvals) or 5001 (Owner)
    /// </summary>
    [HttpGet("GetCancellationHistory")]
    [HttpPost("GetCancellationHistory")]
    public IActionResult GetCancellationHistory(
        [FromQuery] long? leaveRequestId,
        [FromQuery] long? cancellationRequestId,
        [FromQuery] long? id)
    {
        var hasApproverAccess = _apiHelper.AccessValidate(new[] { 5005 }, _httpContextAccessor.HttpContext ?? HttpContext);
        var hasEmployeeAccess = _apiHelper.AccessValidate(new[] { 5001 }, _httpContextAccessor.HttpContext ?? HttpContext);

        if (!hasApproverAccess && !hasEmployeeAccess)
            return Unauthorized(new { message = "Access denied." });

        try
        {
            var resolvedLeaveId = leaveRequestId;
            var resolvedCancId = cancellationRequestId ?? (id.HasValue && id.Value >= 0 ? id : null);

            if ((!resolvedLeaveId.HasValue || resolvedLeaveId.Value < 0) && (!resolvedCancId.HasValue || resolvedCancId.Value < 0))
                return BadRequest(new { message = "Valid leaveRequestId or cancellationRequestId is required." });

            var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
            var sessionUserId = APIHelper.GetActingUserId(httpCtx);

            var sp = "[dbo].[GetLeaveCancellationHistory]";
            var parameters = new[]
            {
                new SqlParameter("@LeaveRequestID", SqlDbType.BigInt)
                    { Value = resolvedLeaveId.HasValue ? (object)resolvedLeaveId.Value : DBNull.Value },
                new SqlParameter("@CancellationRequestID", SqlDbType.BigInt)
                    { Value = resolvedCancId.HasValue ? (object)resolvedCancId.Value : DBNull.Value },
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
            return StatusCode(500, new { message = "An error occurred while loading cancellation history." });
        }
    }

    /// <summary>
    /// GET LeaveCancellation/GetDashboardSummary
    /// Retrieves count of pending, approved, and rejected cancellation requests.
    /// AccessID: 5005 (Leave Cancellation Approvals)
    /// </summary>
    [HttpGet("GetDashboardSummary")]
    public IActionResult GetDashboardSummary()
    {
        var accessList = new[] { 5005 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Leave Cancellation Approvals (AccessID: 5005)." });try
        {
            var query = @"
                SELECT
                    ISNULL(SUM(CASE WHEN [CancellationStatus] = N'PENDING' THEN 1 ELSE 0 END), 0) AS [PendingCount],
                    ISNULL(SUM(CASE WHEN [CancellationStatus] = N'APPROVED' AND CAST(ISNULL([ReviewedDate], [UpdatedDate]) AS DATE) = CAST(GETDATE() AS DATE) THEN 1 ELSE 0 END), 0) AS [ApprovedTodayCount],
                    ISNULL(SUM(CASE WHEN [CancellationStatus] = N'APPROVED' THEN 1 ELSE 0 END), 0) AS [ApprovedCount],
                    ISNULL(SUM(CASE WHEN [CancellationStatus] = N'REJECTED' AND CAST(ISNULL([ReviewedDate], [UpdatedDate]) AS DATE) = CAST(GETDATE() AS DATE) THEN 1 ELSE 0 END), 0) AS [RejectedTodayCount],
                    ISNULL(SUM(CASE WHEN [CancellationStatus] = N'REJECTED' THEN 1 ELSE 0 END), 0) AS [RejectedCount],
                    ISNULL(SUM(CASE WHEN [CancellationStatus] IN (N'APPROVED', N'REJECTED') THEN 1 ELSE 0 END), 0) AS [TotalReviewedCount],
                    COUNT([CancellationRequestID]) AS [TotalCount]
                FROM [dbo].[GP_LeaveCancellationRequests]
                WHERE [IsActive] = 1;";

            var dt = _dba.GetDataByQuery(query);
            if (dt != null && dt.Rows.Count > 0)
            {
                var row = dt.Rows[0];
                return Ok(new LeaveCancellationDashboardSummary
                {
                    PendingCount = Convert.ToInt32(row["PendingCount"]),
                    ApprovedTodayCount = Convert.ToInt32(row["ApprovedTodayCount"]),
                    ApprovedCount = Convert.ToInt32(row["ApprovedCount"]),
                    RejectedTodayCount = Convert.ToInt32(row["RejectedTodayCount"]),
                    RejectedCount = Convert.ToInt32(row["RejectedCount"]),
                    TotalReviewedCount = Convert.ToInt32(row["TotalReviewedCount"]),
                    TotalCount = Convert.ToInt32(row["TotalCount"])
                });
            }

            return Ok(new LeaveCancellationDashboardSummary());
        }
        catch (Exception)
        {
            return StatusCode(500, new { message = "An error occurred while loading cancellation dashboard summary." });
        }
    }
}

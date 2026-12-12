using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using backend.HelperClasses;
using backend.Model;
using backend.Services.Audit;
using backend.Services.Notification;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace backend.Controllers;

[ApiController]
[Route("api/[controller]")]
// Handles notification API requests, validation, and responses.
public class NotificationController : ControllerBase
{
    private readonly INotificationService _notificationService;
    private readonly APIHelper _apiHelper;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuditTrailService _auditTrailService;
    private readonly ILogger<NotificationController> _logger;

    public NotificationController(
        INotificationService notificationService,
        APIHelper apiHelper,
        IHttpContextAccessor httpContextAccessor,
        IAuditTrailService auditTrailService,
        ILogger<NotificationController> logger)
    {
        _notificationService = notificationService;
        _apiHelper = apiHelper;
        _httpContextAccessor = httpContextAccessor;
        _auditTrailService = auditTrailService;
        _logger = logger;
    }

    // Attempts try authenticate and reports whether it succeeds.
    private bool TryAuthenticate(out string userId, out IActionResult? failureResult)
    {
        userId = string.Empty;
        failureResult = null;
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;

        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out userId))
        {
            failureResult = StatusCode(401, new { success = false, message = "Authentication required. Please log in." });
            return false;
        }

        return true;
    }

    [HttpGet]
    // Returns the result produced by get notifications.
    public async Task<IActionResult> GetNotifications(
        [FromQuery] string? status,
        [FromQuery] string? module,
        [FromQuery] string? priority,
        [FromQuery] string? search,
        [FromQuery] string? searchTerm,
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        [FromQuery] int? pageIndex,
        [FromQuery] int? pageNumber,
        [FromQuery] int pageSize = 20)
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        try
        {
            var effectiveSearch = !string.IsNullOrWhiteSpace(searchTerm) ? searchTerm : search;
            var effectivePage = pageNumber.HasValue && pageNumber.Value > 0
                ? pageNumber.Value
                : (pageIndex.HasValue && pageIndex.Value > 0 ? pageIndex.Value : 1);

            var filter = new NotificationFilterDTO
            {
                Status = string.IsNullOrWhiteSpace(status) ? "ALL" : status.Trim().ToUpperInvariant(),
                Module = module?.Trim(),
                Priority = priority?.Trim().ToUpperInvariant(),
                Search = effectiveSearch?.Trim(),
                FromDate = fromDate,
                ToDate = toDate,
                PageIndex = Math.Max(1, effectivePage),
                PageSize = Math.Clamp(pageSize, 1, 100)
            };

            var result = await _notificationService.GetUserNotificationsPagedAsync(userId, filter);
            return Ok(new { success = true, data = result });
        }
        catch (Exception ex)
        {
            var correlationId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
            _logger.LogError(ex, "Error getting notifications for user {UserId}. CorrelationId: {CorrelationId}", userId, correlationId);
            return StatusCode(500, new { success = false, message = "Failed to retrieve notifications.", correlationId });
        }
    }

    [HttpGet("unread-count")]
    // Returns the result produced by get unread count.
    public async Task<IActionResult> GetUnreadCount()
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        try
        {
            var count = await _notificationService.GetUnreadCountAsync(userId);
            return Ok(new { success = true, unreadCount = count });
        }
        catch (Exception ex)
        {
            var correlationId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
            _logger.LogError(ex, "Error fetching unread count for user {UserId}. CorrelationId: {CorrelationId}", userId, correlationId);
            return StatusCode(500, new { success = false, message = "Failed to retrieve unread notification count.", correlationId });
        }
    }

    [HttpGet("{id:long}")]
    // Returns the result produced by get notification by id.
    public async Task<IActionResult> GetNotificationById(long id)
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        try
        {
            var filter = new NotificationFilterDTO { PageIndex = 1, PageSize = 100 };
            var paged = await _notificationService.GetUserNotificationsPagedAsync(userId, filter);
            var item = paged.Items.FirstOrDefault(n => n.NotificationID == id);

            if (item == null)
            {
                return NotFound(new { success = false, message = "Notification not found." });
            }

            return Ok(new { success = true, data = item });
        }
        catch (Exception ex)
        {
            var correlationId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
            _logger.LogError(ex, "Error fetching notification {Id} for user {UserId}. CorrelationId: {CorrelationId}", id, userId, correlationId);
            return StatusCode(500, new { success = false, message = "Failed to retrieve notification.", correlationId });
        }
    }

    [HttpPost("{id:long}/read")]
    [HttpPost("{id:long}/mark-read")]
    // Updates the requested state through mark as read.
    public async Task<IActionResult> MarkAsRead(long id)
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        try
        {
            var ok = await _notificationService.MarkAsReadAsync(id, userId);
            if (!ok)
            {
                return NotFound(new { success = false, message = "Notification not found or access denied." });
            }

            return Ok(new { success = true, message = "Notification marked as read." });
        }
        catch (Exception ex)
        {
            var correlationId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
            _logger.LogError(ex, "Error marking notification {Id} as read by user {UserId}. CorrelationId: {CorrelationId}", id, userId, correlationId);
            return StatusCode(500, new { success = false, message = "Failed to mark notification as read.", correlationId });
        }
    }

    [HttpPost("read-all")]
    [HttpPost("mark-all-read")]
    // Updates the requested state through mark all as read.
    public async Task<IActionResult> MarkAllAsRead()
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        try
        {
            var affected = await _notificationService.MarkAllAsReadAsync(userId);
            return Ok(new { success = true, count = affected, message = "All notifications marked as read." });
        }
        catch (Exception ex)
        {
            var correlationId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
            _logger.LogError(ex, "Error marking all notifications as read by user {UserId}. CorrelationId: {CorrelationId}", userId, correlationId);
            return StatusCode(500, new { success = false, message = "Failed to mark all notifications as read.", correlationId });
        }
    }

    [HttpPost("{id:long}/dismiss")]
    // Safely completes the dismiss notification operation.
    public async Task<IActionResult> DismissNotification(long id)
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        try
        {
            var ok = await _notificationService.DismissNotificationAsync(id, userId);
            if (!ok)
            {
                return NotFound(new { success = false, message = "Notification not found or access denied." });
            }

            return Ok(new { success = true, message = "Notification dismissed." });
        }
        catch (Exception ex) when (ex.Message.Contains("Mandatory", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
        catch (Exception ex)
        {
            var correlationId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
            _logger.LogError(ex, "Error dismissing notification {Id} by user {UserId}. CorrelationId: {CorrelationId}", id, userId, correlationId);
            return StatusCode(500, new { success = false, message = "Failed to dismiss notification.", correlationId });
        }
    }

    [HttpGet("preferences")]
    // Returns the result produced by get preferences.
    public async Task<IActionResult> GetPreferences()
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        try
        {
            var prefs = await _notificationService.GetUserPreferencesAsync(userId);
            return Ok(new { success = true, data = prefs });
        }
        catch (Exception ex)
        {
            var correlationId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
            _logger.LogError(ex, "Error getting preferences for user {UserId}. CorrelationId: {CorrelationId}", userId, correlationId);
            return StatusCode(500, new { success = false, message = "Failed to retrieve notification preferences.", correlationId });
        }
    }

    [HttpPut("preferences")]
    // Updates data through update preference and keeps the state consistent.
    public async Task<IActionResult> UpdatePreference([FromBody] UpdatePreferenceRequestDTO request)
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        if (request == null || request.NotificationTypeID <= 0 || string.IsNullOrWhiteSpace(request.Channel))
        {
            return BadRequest(new { success = false, message = "Valid NotificationTypeID and Channel are required." });
        }

        try
        {
            var ok = await _notificationService.UpdateUserPreferenceAsync(
                userId, request.NotificationTypeID, request.Channel, request.IsEnabled);

            return Ok(new { success = true, message = "Notification preference updated successfully." });
        }
        catch (Exception ex) when (ex.Message.Contains("mandatory", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
        catch (Exception ex)
        {
            var correlationId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
            _logger.LogError(ex, "Error updating preference for user {UserId}. CorrelationId: {CorrelationId}", userId, correlationId);
            return StatusCode(500, new { success = false, message = "Failed to update notification preference.", correlationId });
        }
    }

    [HttpPost("outbox/{id:long}/retry")]
    // Retries the dead letter after a previous failure.
    public async Task<IActionResult> RetryDeadLetter(long id)
    {
        if (!TryAuthenticate(out var userId, out var fail)) return fail!;

        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        // Operational endpoint: Requires System Settings (3001) or Security Audit (2001)
        if (!_apiHelper.AccessValidate(new[] { 3001, 2001 }, httpCtx))
        {
            return StatusCode(403, new { success = false, message = "Access Denied: Only authorized administrators can retry outbox events." });
        }

        try
        {
            await _notificationService.RetryDeadLetterAsync(id, userId);
            return Ok(new { success = true, message = $"Notification outbox record {id} reset for retry." });
        }
        catch (Exception ex)
        {
            var correlationId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
            _logger.LogError(ex, "Error retrying outbox {Id} by admin {UserId}. CorrelationId: {CorrelationId}", id, userId, correlationId);
            return StatusCode(500, new { success = false, message = "Failed to retry outbox event.", correlationId });
        }
    }
}

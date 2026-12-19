using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using backend.HelperClasses;
using backend.Model;
using backend.Services.Audit;
using backend.Services.Notification;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace backend.Controllers;

[ApiController]
[Route("api/[controller]")]
public class NotificationAdminController : ControllerBase
{
    public const int ACCESS_ID_MANAGE_NOTIFICATIONS = 3204;

    private readonly string _connectionString;
    private readonly APIHelper _apiHelper;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuditTrailService _auditTrailService;
    private readonly INotificationTemplateRenderer _templateRenderer;
    private readonly INotificationService _notificationService;
    private readonly IConfiguration _configuration;
    private readonly ILogger<NotificationAdminController> _logger;

    public NotificationAdminController(
        IConfiguration configuration,
        APIHelper apiHelper,
        IHttpContextAccessor httpContextAccessor,
        IAuditTrailService auditTrailService,
        INotificationTemplateRenderer templateRenderer,
        INotificationService notificationService,
        ILogger<NotificationAdminController> logger)
    {
        _configuration = configuration;
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection string is not configured.");
        _apiHelper = apiHelper;
        _httpContextAccessor = httpContextAccessor;
        _auditTrailService = auditTrailService;
        _templateRenderer = templateRenderer;
        _notificationService = notificationService;
        _logger = logger;
    }

    private IActionResult? ValidateAccess(out string userId)
    {
        userId = string.Empty;
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;

        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out userId))
        {
            return StatusCode(StatusCodes.Status401Unauthorized, new { success = false, message = "Authentication required. Please log in." });
        }

        if (!_apiHelper.AccessValidate(new[] { ACCESS_ID_MANAGE_NOTIFICATIONS }, httpCtx))
        {
            // Security hardening: Never expose raw Access ID or internal permission code to client
            return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "You do not have permission to manage notification settings." });
        }

        return null;
    }

    private bool IsEmailDeliveryConfigured()
    {
        var host = _configuration["Smtp:Host"] ?? _configuration["Email:Host"] ?? _configuration["EmailSettings:Host"];
        return !string.IsNullOrWhiteSpace(host);
    }

    private ObjectResult HandleSqlException(SqlException ex, string defaultMessage)
    {
        _logger.LogError(ex, "SQL error in notification admin: Code {Code}, Message {Msg}", ex.Number, ex.Message);

        return ex.Number switch
        {
            59001 => BadRequest(new { success = false, message = "MaxRetryAttempts must be between 1 and 10." }),
            59002 => BadRequest(new { success = false, message = "RetentionDays must be between 7 and 365 days." }),
            59003 => BadRequest(new { success = false, message = "RetryDelaySeconds must be between 10 and 3600 seconds." }),
            59004 or 59005 or 59006 => BadRequest(new { success = false, message = "The supplied quiet-hours period is invalid." }),
            59010 or 59011 => BadRequest(new { success = false, message = "Mandatory notifications cannot be deactivated." }),
            59020 => BadRequest(new { success = false, message = "Valid NotificationTypeID is required." }),
            59021 => NotFound(new { success = false, message = "Notification type not found." }),
            59022 => BadRequest(new { success = false, message = "The in-app channel for mandatory notifications cannot be disabled." }),
            59030 => BadRequest(new { success = false, message = "Valid NotificationTypeID is required." }),
            59031 => BadRequest(new { success = false, message = "Invalid channel specified." }),
            59032 => BadRequest(new { success = false, message = "Title template cannot be empty." }),
            59033 => BadRequest(new { success = false, message = "Message template cannot be empty." }),
            59034 => BadRequest(new { success = false, message = "Action URL must be a safe relative path starting with '/'." }),
            59099 => StatusCode(StatusCodes.Status409Conflict, new { success = false, message = "Another administrator updated these settings. Refresh the page and try again." }),
            _ => StatusCode(StatusCodes.Status500InternalServerError, new { success = false, message = defaultMessage })
        };
    }

    // ========================================================================
    // Level 1: Global Subsystem Controls
    // ========================================================================

    // Gets the global notification subsystem settings (in-app/email toggles, retry counts, quiet hours, and sender info).
    [HttpGet("GetSettings")]
    [HttpGet("settings")]
    public async Task<IActionResult> GetSettings()
    {
        var authCheck = ValidateAccess(out _);
        if (authCheck != null) return authCheck;

        try
        {
            using var con = new SqlConnection(_connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("[dbo].[usp_GetAdminNotificationSettings]", con)
            {
                CommandType = CommandType.StoredProcedure
            };

            using var rdr = await cmd.ExecuteReaderAsync();
            if (await rdr.ReadAsync())
            {
                var dto = new AdminNotificationSettingsDTO
                {
                    NotificationSettingID = Convert.ToInt32(rdr["NotificationSettingID"]),
                    EnableNotificationSystem = Convert.ToBoolean(rdr["EnableNotificationSystem"]),
                    EnableInAppNotifications = Convert.ToBoolean(rdr["EnableInAppNotifications"]),
                    EnableRealTimeNotifications = Convert.ToBoolean(rdr["EnableRealTimeNotifications"]),
                    EnableEmailNotifications = Convert.ToBoolean(rdr["EnableEmailNotifications"]),
                    EnableRetry = Convert.ToBoolean(rdr["EnableRetry"]),
                    MaxRetryAttempts = Convert.ToInt32(rdr["MaxRetryAttempts"]),
                    RetryDelaySeconds = Convert.ToInt32(rdr["RetryDelaySeconds"]),
                    RetentionDays = Convert.ToInt32(rdr["RetentionDays"]),
                    EnableQuietHours = Convert.ToBoolean(rdr["EnableQuietHours"]),
                    QuietHoursStart = rdr["QuietHoursStart"]?.ToString() ?? "22:00",
                    QuietHoursEnd = rdr["QuietHoursEnd"]?.ToString() ?? "06:00",
                    EmailSenderName = rdr["EmailSenderName"]?.ToString() ?? "SE HR System",
                    EmailSenderAddress = rdr["EmailSenderAddress"]?.ToString() ?? "noreply@seproject.local",
                    ReminderIntervalHours = Convert.ToInt32(rdr["ReminderIntervalHours"]),
                    EmailAvailable = IsEmailDeliveryConfigured(),
                    UpdatedDate = rdr["UpdatedDate"] != DBNull.Value
                        ? new DateTimeOffset(DateTime.SpecifyKind(Convert.ToDateTime(rdr["UpdatedDate"]), DateTimeKind.Utc))
                        : null,
                    UpdatedBy = APIHelper.ResolveActorDisplayName(rdr["UpdatedBy"]?.ToString())
                };

                return Ok(new { success = true, data = dto });
            }

            return Ok(new { success = true, data = new AdminNotificationSettingsDTO { EmailAvailable = IsEmailDeliveryConfigured() } });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "Failed to retrieve notification settings.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve admin notification settings.");
            return StatusCode(StatusCodes.Status500InternalServerError, new { success = false, message = "Failed to retrieve notification settings." });
        }
    }

    // Updates global notification delivery settings (retry policy, retention days, quiet hours, and email sender configuration).
    [HttpPost("UpdateSettings")]
    [HttpPost("settings")]
    public async Task<IActionResult> UpdateSettings([FromBody] UpdateAdminNotificationSettingsRequestDTO req)
    {
        var authCheck = ValidateAccess(out var userId);
        if (authCheck != null) return authCheck;

        if (!APIHelper.ValidateRecentAuthentication(HttpContext, 15, out var reauthErr))
        {
            return StatusCode(StatusCodes.Status401Unauthorized, new {
                success = false,
                code = "REAUTHENTICATION_REQUIRED",
                message = reauthErr,
                reauthRequired = true
            });
        }

        if (!ModelState.IsValid)
        {
            return BadRequest(new { success = false, message = "Invalid settings data.", errors = ModelState });
        }

        // Validate ranges
        if (req.MaxRetryAttempts < 1 || req.MaxRetryAttempts > 10)
            return BadRequest(new { success = false, message = "MaxRetryAttempts must be between 1 and 10." });

        if (req.RetentionDays < 7 || req.RetentionDays > 365)
            return BadRequest(new { success = false, message = "RetentionDays must be between 7 and 365 days." });

        if (req.RetryDelaySeconds < 10 || req.RetryDelaySeconds > 3600)
            return BadRequest(new { success = false, message = "RetryDelaySeconds must be between 10 and 3600 seconds." });

        // Capability validation: Email cannot be enabled if email provider is not configured
        if (req.EnableEmailNotifications && !IsEmailDeliveryConfigured())
        {
            return BadRequest(new { success = false, message = "The selected notification channel is not currently available." });
        }

        // Strict quiet-hours validation (hours 00-23, minutes 00-59, start != end)
        if (req.EnableQuietHours)
        {
            if (string.IsNullOrWhiteSpace(req.QuietHoursStart) || string.IsNullOrWhiteSpace(req.QuietHoursEnd))
                return BadRequest(new { success = false, message = "The supplied quiet-hours period is invalid." });

            if (!Regex.IsMatch(req.QuietHoursStart, @"^(?:[01]\d|2[0-3]):[0-5]\d$"))
                return BadRequest(new { success = false, message = "The supplied quiet-hours period is invalid." });

            if (!Regex.IsMatch(req.QuietHoursEnd, @"^(?:[01]\d|2[0-3]):[0-5]\d$"))
                return BadRequest(new { success = false, message = "The supplied quiet-hours period is invalid." });

            if (req.QuietHoursStart == req.QuietHoursEnd)
                return BadRequest(new { success = false, message = "The supplied quiet-hours period is invalid." });
        }

        try
        {
            using var con = new SqlConnection(_connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("[dbo].[usp_UpdateAdminNotificationSettings]", con)
            {
                CommandType = CommandType.StoredProcedure
            };

            cmd.Parameters.AddWithValue("@EnableNotificationSystem", req.EnableNotificationSystem);
            cmd.Parameters.AddWithValue("@EnableInAppNotifications", req.EnableInAppNotifications);
            cmd.Parameters.AddWithValue("@EnableRealTimeNotifications", req.EnableRealTimeNotifications);
            cmd.Parameters.AddWithValue("@EnableEmailNotifications", req.EnableEmailNotifications);
            cmd.Parameters.AddWithValue("@EnableRetry", req.EnableRetry);
            cmd.Parameters.AddWithValue("@MaxRetryAttempts", req.MaxRetryAttempts);
            cmd.Parameters.AddWithValue("@RetryDelaySeconds", req.RetryDelaySeconds);
            cmd.Parameters.AddWithValue("@RetentionDays", req.RetentionDays);
            cmd.Parameters.AddWithValue("@EnableQuietHours", req.EnableQuietHours);
            cmd.Parameters.AddWithValue("@QuietHoursStart", req.QuietHoursStart);
            cmd.Parameters.AddWithValue("@QuietHoursEnd", req.QuietHoursEnd);
            cmd.Parameters.AddWithValue("@EmailSenderName", req.EmailSenderName ?? "SE HR System");
            cmd.Parameters.AddWithValue("@EmailSenderAddress", req.EmailSenderAddress ?? "noreply@seproject.local");
            cmd.Parameters.AddWithValue("@ReminderIntervalHours", req.ReminderIntervalHours);
            cmd.Parameters.AddWithValue("@ExpectedUpdatedDate", (object?)req.ExpectedUpdatedDate?.UtcDateTime ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@RequestedBy", userId);

            await cmd.ExecuteNonQueryAsync();

            // Audit
            try
            {
                var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
                var ip = httpCtx.Connection.RemoteIpAddress?.ToString() ?? "local";
                await _auditTrailService.RecordSecurityEventAsync(
                    "UPDATE_NOTIFICATION_SETTINGS",
                    $"User '{userId}' updated organization-wide notification settings (System={req.EnableNotificationSystem}, InApp={req.EnableInAppNotifications}, RealTime={req.EnableRealTimeNotifications}, Email={req.EnableEmailNotifications}, QuietHours={req.EnableQuietHours}). Remote IP: {ip}.",
                    "NOTIFICATION_SETTINGS",
                    userId);
            }
            catch (Exception auditEx)
            {
                _logger.LogWarning(auditEx, "Audit logging failed for UpdateNotificationSettings.");
            }

            return Ok(new { success = true, message = "Notification settings updated successfully." });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "The notification settings could not be saved.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update notification settings.");
            return StatusCode(StatusCodes.Status500InternalServerError, new { success = false, message = "The notification settings could not be saved." });
        }
    }

    // ========================================================================
    // Level 2: Notification Types & Channel Configuration
    // ========================================================================

    // Lists all configurable notification event types with their module, priority, mandatory flag, and enabled channels.
    [HttpGet("GetNotificationTypes")]
    [HttpGet("types")]
    public async Task<IActionResult> GetNotificationTypes()
    {
        var authCheck = ValidateAccess(out _);
        if (authCheck != null) return authCheck;

        try
        {
            var list = new List<AdminNotificationTypeItemDTO>();

            using var con = new SqlConnection(_connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("[dbo].[usp_GetAdminNotificationTypes]", con)
            {
                CommandType = CommandType.StoredProcedure
            };

            using var rdr = await cmd.ExecuteReaderAsync();
            while (await rdr.ReadAsync())
            {
                list.Add(new AdminNotificationTypeItemDTO
                {
                    NotificationTypeID = Convert.ToInt32(rdr["NotificationTypeID"]),
                    NotificationCode = rdr["NotificationCode"]?.ToString() ?? string.Empty,
                    NotificationName = rdr["NotificationName"]?.ToString() ?? string.Empty,
                    Module = rdr["Module"]?.ToString() ?? string.Empty,
                    DefaultPriority = rdr["DefaultPriority"]?.ToString() ?? "NORMAL",
                    IsMandatory = Convert.ToBoolean(rdr["IsMandatory"]),
                    IsActive = Convert.ToBoolean(rdr["IsActive"]),
                    InAppEnabled = Convert.ToBoolean(rdr["InAppEnabled"]),
                    EmailEnabled = Convert.ToBoolean(rdr["EmailEnabled"]),
                    UpdatedDate = rdr["UpdatedDate"] != DBNull.Value
                        ? new DateTimeOffset(DateTime.SpecifyKind(Convert.ToDateTime(rdr["UpdatedDate"]), DateTimeKind.Utc))
                        : null,
                    UpdatedBy = APIHelper.ResolveActorDisplayName(rdr["UpdatedBy"]?.ToString())
                });
            }

            return Ok(new { success = true, data = list });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "Failed to retrieve notification types.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve notification types.");
            return StatusCode(StatusCodes.Status500InternalServerError, new { success = false, message = "Failed to retrieve notification types." });
        }
    }

    // Enables or disables a specific notification event type (mandatory system notifications cannot be deactivated).
    [HttpPost("UpdateNotificationTypeStatus")]
    [HttpPost("types/status")]
    public async Task<IActionResult> UpdateNotificationTypeStatus([FromBody] UpdateNotificationTypeStatusRequestDTO req)
    {
        var authCheck = ValidateAccess(out var userId);
        if (authCheck != null) return authCheck;

        if (!APIHelper.ValidateRecentAuthentication(HttpContext, 15, out var reauthErr))
        {
            return StatusCode(StatusCodes.Status401Unauthorized, new {
                success = false,
                code = "REAUTHENTICATION_REQUIRED",
                message = reauthErr,
                reauthRequired = true
            });
        }

        if (req == null || req.NotificationTypeID <= 0)
        {
            return BadRequest(new { success = false, message = "Valid NotificationTypeID is required." });
        }

        try
        {
            using var con = new SqlConnection(_connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("[dbo].[usp_UpdateNotificationTypeStatus]", con)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@NotificationTypeID", req.NotificationTypeID);
            cmd.Parameters.AddWithValue("@IsActive", req.IsActive);
            cmd.Parameters.AddWithValue("@RequestedBy", userId);

            await cmd.ExecuteNonQueryAsync();

            // Audit
            try
            {
                await _auditTrailService.RecordSecurityEventAsync(
                    "UPDATE_NOTIFICATION_TYPE_STATUS",
                    $"User '{userId}' changed status of NotificationType {req.NotificationTypeID} to {(req.IsActive ? "Active" : "Inactive")}.",
                    $"NOTIFICATION_TYPE:{req.NotificationTypeID}",
                    userId);
            }
            catch (Exception auditEx)
            {
                _logger.LogWarning(auditEx, "Audit logging failed for UpdateNotificationTypeStatus.");
            }

            return Ok(new { success = true, message = "Notification type status updated successfully." });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "Failed to update notification type status.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update notification type status.");
            return StatusCode(StatusCodes.Status500InternalServerError, new { success = false, message = "Failed to update notification type status." });
        }
    }

    // ------------------------------------------------------------------------
    // 4b. Update Notification Type Priority
    // ------------------------------------------------------------------------
    [HttpPost("UpdateNotificationTypePriority")]
    [HttpPost("types/priority")]
    public async Task<IActionResult> UpdateNotificationTypePriority([FromBody] UpdateNotificationTypePriorityRequestDTO req)
    {
        var authCheck = ValidateAccess(out var userId);
        if (authCheck != null) return authCheck;

        if (!APIHelper.ValidateRecentAuthentication(HttpContext, 15, out var reauthErr))
        {
            return StatusCode(StatusCodes.Status401Unauthorized, new {
                success = false,
                code = "REAUTHENTICATION_REQUIRED",
                message = reauthErr,
                reauthRequired = true
            });
        }

        if (req == null || req.NotificationTypeID <= 0)
        {
            return BadRequest(new { success = false, message = "Valid NotificationTypeID is required." });
        }

        var normalizedPriority = (req.DefaultPriority ?? string.Empty).Trim().ToUpperInvariant();
        if (normalizedPriority is not ("LOW" or "NORMAL" or "HIGH" or "CRITICAL"))
        {
            return BadRequest(new { success = false, message = "Invalid priority. Allowed values: LOW, NORMAL, HIGH, CRITICAL." });
        }

        try
        {
            using var con = new SqlConnection(_connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("[dbo].[usp_UpdateNotificationTypePriority]", con)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@NotificationTypeID", req.NotificationTypeID);
            cmd.Parameters.AddWithValue("@DefaultPriority", normalizedPriority);
            cmd.Parameters.AddWithValue("@RequestedBy", userId);

            await cmd.ExecuteNonQueryAsync();

            try
            {
                await _auditTrailService.RecordSecurityEventAsync(
                    "UPDATE_NOTIFICATION_TYPE_PRIORITY",
                    $"User '{userId}' changed priority of NotificationType {req.NotificationTypeID} to {normalizedPriority}.",
                    $"NOTIFICATION_TYPE:{req.NotificationTypeID}",
                    userId);
            }
            catch (Exception auditEx)
            {
                _logger.LogWarning(auditEx, "Audit logging failed for UpdateNotificationTypePriority.");
            }

            return Ok(new
            {
                success = true,
                notificationTypeId = req.NotificationTypeID,
                defaultPriority = normalizedPriority,
                message = "Notification type priority updated successfully."
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "Failed to update notification type priority.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update notification type priority.");
            return StatusCode(StatusCodes.Status500InternalServerError, new { success = false, message = "Failed to update notification type priority." });
        }
    }

    // Enables or disables in-app and email delivery channels for a specific notification event type.
    [HttpPost("UpdateNotificationChannels")]
    [HttpPost("types/channels")]
    public async Task<IActionResult> UpdateNotificationChannels([FromBody] UpdateNotificationTypeChannelsRequestDTO req)
    {
        var authCheck = ValidateAccess(out var userId);
        if (authCheck != null) return authCheck;

        if (!APIHelper.ValidateRecentAuthentication(HttpContext, 15, out var reauthErr))
        {
            return StatusCode(StatusCodes.Status401Unauthorized, new {
                success = false,
                code = "REAUTHENTICATION_REQUIRED",
                message = reauthErr,
                reauthRequired = true
            });
        }

        if (req == null || req.NotificationTypeID <= 0)
        {
            return BadRequest(new { success = false, message = "Valid NotificationTypeID is required." });
        }

        try
        {
            using var con = new SqlConnection(_connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("[dbo].[usp_UpdateNotificationTypeChannels]", con)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@NotificationTypeID", req.NotificationTypeID);
            cmd.Parameters.AddWithValue("@InAppEnabled", req.InAppEnabled);
            cmd.Parameters.AddWithValue("@EmailEnabled", req.EmailEnabled);
            cmd.Parameters.AddWithValue("@RequestedBy", userId);

            await cmd.ExecuteNonQueryAsync();

            // Audit
            try
            {
                await _auditTrailService.RecordSecurityEventAsync(
                    "UPDATE_NOTIFICATION_CHANNELS",
                    $"User '{userId}' updated channels for NotificationType {req.NotificationTypeID} (InApp={req.InAppEnabled}, Email={req.EmailEnabled}).",
                    $"NOTIFICATION_TYPE:{req.NotificationTypeID}",
                    userId);
            }
            catch (Exception auditEx)
            {
                _logger.LogWarning(auditEx, "Audit logging failed for UpdateNotificationChannels.");
            }

            return Ok(new { success = true, message = "Notification channels updated successfully." });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "Failed to update notification channels.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update notification channels.");
            return StatusCode(StatusCodes.Status500InternalServerError, new { success = false, message = "Failed to update notification channels." });
        }
    }

    // ========================================================================
    // Level 2: Template Management
    // ========================================================================

    // Retrieves the title, body, and action URL template for a notification type and delivery channel.
    [HttpGet("GetTemplate")]
    [HttpGet("template")]
    public async Task<IActionResult> GetTemplate([FromQuery] int notificationTypeId, [FromQuery] string channel = "IN_APP")
    {
        var authCheck = ValidateAccess(out _);
        if (authCheck != null) return authCheck;

        if (notificationTypeId <= 0)
        {
            return BadRequest(new { success = false, message = "Valid notificationTypeId is required." });
        }

        try
        {
            using var con = new SqlConnection(_connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("[dbo].[usp_GetNotificationTemplateDetails]", con)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@NotificationTypeID", notificationTypeId);
            cmd.Parameters.AddWithValue("@Channel", channel.Trim().ToUpperInvariant());

            using var rdr = await cmd.ExecuteReaderAsync();
            if (await rdr.ReadAsync())
            {
                var dto = new NotificationTemplateDetailsDTO
                {
                    TemplateID = Convert.ToInt32(rdr["TemplateID"]),
                    NotificationTypeID = Convert.ToInt32(rdr["NotificationTypeID"]),
                    NotificationCode = rdr["NotificationCode"]?.ToString() ?? string.Empty,
                    NotificationName = rdr["NotificationName"]?.ToString() ?? string.Empty,
                    Module = rdr["Module"]?.ToString() ?? string.Empty,
                    IsMandatory = Convert.ToBoolean(rdr["IsMandatory"]),
                    Channel = rdr["Channel"]?.ToString() ?? "IN_APP",
                    TitleTemplate = rdr["TitleTemplate"]?.ToString() ?? string.Empty,
                    MessageTemplate = rdr["MessageTemplate"]?.ToString() ?? string.Empty,
                    ActionURLTemplate = rdr["ActionURLTemplate"] != DBNull.Value ? rdr["ActionURLTemplate"]?.ToString() : null,
                    IsActive = Convert.ToBoolean(rdr["IsActive"]),
                    AvailablePlaceholders = new List<string>
                    {
                        "{EmployeeName}", "{EmployeeID}", "{RequestNumber}", "{StartDate}",
                        "{EndDate}", "{LeaveType}", "{Status}", "{ApproverName}", "{Reason}", "{Module}"
                    },
                    UpdatedDate = rdr["UpdatedDate"] != DBNull.Value
                        ? new DateTimeOffset(DateTime.SpecifyKind(Convert.ToDateTime(rdr["UpdatedDate"]), DateTimeKind.Utc))
                        : null,
                    UpdatedBy = APIHelper.ResolveActorDisplayName(rdr["UpdatedBy"]?.ToString())
                };

                return Ok(new { success = true, data = dto });
            }

            return NotFound(new { success = false, message = "Template not found for the requested notification type and channel." });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "Failed to retrieve notification template.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve notification template.");
            return StatusCode(StatusCodes.Status500InternalServerError, new { success = false, message = "Failed to retrieve notification template." });
        }
    }

    // Saves updated title, message body, and relative action URL templates for a notification type and channel.
    [HttpPost("UpdateTemplate")]
    [HttpPost("template")]
    public async Task<IActionResult> UpdateTemplate([FromBody] UpdateNotificationTemplateRequestDTO req)
    {
        var authCheck = ValidateAccess(out var userId);
        if (authCheck != null) return authCheck;

        if (!APIHelper.ValidateRecentAuthentication(HttpContext, 15, out var reauthErr))
        {
            return StatusCode(StatusCodes.Status401Unauthorized, new {
                success = false,
                code = "REAUTHENTICATION_REQUIRED",
                message = reauthErr,
                reauthRequired = true
            });
        }

        if (req == null || req.NotificationTypeID <= 0)
        {
            return BadRequest(new { success = false, message = "Valid NotificationTypeID is required." });
        }

        if (string.IsNullOrWhiteSpace(req.TitleTemplate))
        {
            return BadRequest(new { success = false, message = "Title template cannot be empty." });
        }

        if (string.IsNullOrWhiteSpace(req.MessageTemplate))
        {
            return BadRequest(new { success = false, message = "Message template cannot be empty." });
        }

        // Action URL relative path validation
        if (!string.IsNullOrWhiteSpace(req.ActionURLTemplate))
        {
            var trimmedUrl = req.ActionURLTemplate.Trim();
            if (trimmedUrl.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) ||
                trimmedUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                trimmedUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                !trimmedUrl.StartsWith("/"))
            {
                return BadRequest(new { success = false, message = "Action URL must be a safe relative path starting with '/'. External and script URLs are strictly prohibited." });
            }
        }

        try
        {
            using var con = new SqlConnection(_connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("[dbo].[usp_UpdateNotificationTemplate]", con)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@NotificationTypeID", req.NotificationTypeID);
            cmd.Parameters.AddWithValue("@Channel", req.Channel.Trim().ToUpperInvariant());
            cmd.Parameters.AddWithValue("@TitleTemplate", req.TitleTemplate.Trim());
            cmd.Parameters.AddWithValue("@MessageTemplate", req.MessageTemplate.Trim());
            cmd.Parameters.AddWithValue("@ActionURLTemplate", (object?)req.ActionURLTemplate?.Trim() ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@IsActive", req.IsActive);
            cmd.Parameters.AddWithValue("@RequestedBy", userId);

            await cmd.ExecuteNonQueryAsync();

            // Audit
            try
            {
                await _auditTrailService.RecordSecurityEventAsync(
                    "UPDATE_NOTIFICATION_TEMPLATE",
                    $"User '{userId}' updated template for NotificationType {req.NotificationTypeID} Channel {req.Channel}.",
                    $"NOTIFICATION_TEMPLATE:{req.NotificationTypeID}:{req.Channel}",
                    userId);
            }
            catch (Exception auditEx)
            {
                _logger.LogWarning(auditEx, "Audit logging failed for UpdateTemplate.");
            }

            return Ok(new { success = true, message = "Notification template updated successfully." });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "Failed to update notification template.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update notification template.");
            return StatusCode(StatusCodes.Status500InternalServerError, new { success = false, message = "Failed to update notification template." });
        }
    }

    // Renders a live preview of a notification template using sample placeholder values before saving.
    [HttpPost("PreviewTemplate")]
    [HttpPost("template/preview")]
    public IActionResult PreviewTemplate([FromBody] PreviewNotificationTemplateRequestDTO req)
    {
        var authCheck = ValidateAccess(out _);
        if (authCheck != null) return authCheck;

        if (req == null)
        {
            return BadRequest(new { success = false, message = "Preview request payload is required." });
        }

        var payload = req.SamplePayload ?? new Dictionary<string, object?>
        {
            ["EmployeeName"] = "Kasun Perera",
            ["EmployeeID"] = "EMP-0042",
            ["RequestNumber"] = "LV-2026-0089",
            ["StartDate"] = "2026-11-20",
            ["EndDate"] = "2026-11-22",
            ["LeaveType"] = "Annual Leave",
            ["Status"] = "Approved",
            ["ApproverName"] = "Nimal Silva",
            ["Reason"] = "Family event",
            ["Module"] = "Leave"
        };

        var renderedTitle = _templateRenderer.Render(req.TitleTemplate ?? string.Empty, payload);
        var renderedMsg = _templateRenderer.Render(req.MessageTemplate ?? string.Empty, payload);
        var renderedUrl = !string.IsNullOrWhiteSpace(req.ActionURLTemplate)
            ? _templateRenderer.SanitizeActionUrl(_templateRenderer.Render(req.ActionURLTemplate, payload))
            : null;

        // Detect any remaining unresolved placeholders in the rendered text
        var unresolved = new HashSet<string>();
        var pattern = new Regex(@"\{{1,2}([a-zA-Z0-9_]+)\}{1,2}");
        foreach (Match m in pattern.Matches(req.TitleTemplate ?? ""))
        {
            if (!payload.ContainsKey(m.Groups[1].Value)) unresolved.Add(m.Value);
        }
        foreach (Match m in pattern.Matches(req.MessageTemplate ?? ""))
        {
            if (!payload.ContainsKey(m.Groups[1].Value)) unresolved.Add(m.Value);
        }
        if (!string.IsNullOrEmpty(req.ActionURLTemplate))
        {
            foreach (Match m in pattern.Matches(req.ActionURLTemplate))
            {
                if (!payload.ContainsKey(m.Groups[1].Value)) unresolved.Add(m.Value);
            }
        }

        var response = new PreviewNotificationTemplateResponseDTO
        {
            RenderedTitle = renderedTitle,
            RenderedMessage = renderedMsg,
            RenderedActionURL = renderedUrl,
            UnresolvedPlaceholders = new List<string>(unresolved)
        };

        return Ok(new { success = true, data = response });
    }

    // ========================================================================
    // Level 3: Retention Maintenance
    // ========================================================================

    // Runs the notification retention cleanup job to archive or purge old notification records based on configured retention days.
    [HttpPost("RunRetention")]
    [HttpPost("retention/run")]
    public async Task<IActionResult> RunRetention([FromBody] RunNotificationRetentionRequestDTO? req)
    {
        var authCheck = ValidateAccess(out var userId);
        if (authCheck != null) return authCheck;

        if (!APIHelper.ValidateRecentAuthentication(HttpContext, 15, out var reauthErr))
        {
            return StatusCode(StatusCodes.Status401Unauthorized, new {
                success = false,
                code = "REAUTHENTICATION_REQUIRED",
                message = reauthErr,
                reauthRequired = true
            });
        }

        try
        {
            var result = await _notificationService.RunRetentionMaintenanceAsync(req?.RetentionDays, userId);
            return Ok(new { success = true, data = result, message = $"Purged {result.TotalPurgedRecords} expired notification records successfully." });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, "Failed to run notification retention maintenance.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to run notification retention maintenance.");
            return StatusCode(StatusCodes.Status500InternalServerError, new { success = false, message = "Failed to run notification retention maintenance." });
        }
    }
}

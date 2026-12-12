using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using backend.Hubs;
using backend.Model;
using backend.Services.Audit;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace backend.Services.Notification;

// Provides the notification business operations used by the application.
public interface INotificationService
{
    Task<long> QueueOutboxEventAsync(
        SqlConnection? con,
        SqlTransaction? tx,
        string eventCode,
        string module,
        string? relatedRecordId,
        Dictionary<string, object?> payload,
        string idempotencyKey,
        string? correlationId = null);

    Task<long> QueueOutboxEventAsync(
        string eventCode,
        string module,
        string? relatedRecordId,
        Dictionary<string, object?> payload,
        string idempotencyKey,
        string? correlationId = null);

    Task<NotificationPagedResultDTO> GetUserNotificationsPagedAsync(string loginId, NotificationFilterDTO filter);
    Task<int> GetUnreadCountAsync(string loginId);
    Task<bool> MarkAsReadAsync(long notificationId, string loginId);
    Task<int> MarkAllAsReadAsync(string loginId);
    Task<bool> DismissNotificationAsync(long notificationId, string loginId);
    Task<List<NotificationPreferenceItemDTO>> GetUserPreferencesAsync(string loginId);
    Task<bool> UpdateUserPreferenceAsync(string loginId, int notificationTypeId, string channel, bool isEnabled);
    Task<bool> RetryDeadLetterAsync(long outboxId, string requestedBy);
    Task<int> ProcessOutboxBatchAsync(int batchSize = 20, CancellationToken ct = default);
    Task<long> CreateInAppNotificationAsync(
        string loginId,
        string eventCode,
        string title,
        string message,
        string module,
        string priority,
        string? navUrl,
        bool isMandatory,
        string? correlationId);

    Task<NotificationRetentionResultDTO> RunRetentionMaintenanceAsync(int? retentionDays = null, string requestedBy = "System");
}

// Provides the notification business operations used by the application.
public class NotificationService : INotificationService
{
    private readonly string _connectionString;
    private readonly INotificationRecipientResolver _recipientResolver;
    private readonly INotificationTemplateRenderer _templateRenderer;
    private readonly INotificationPolicyService _policyService;
    private readonly IHubContext<NotificationHub>? _hubContext;
    private readonly IAuditTrailService _auditTrailService;
    private readonly ILogger<NotificationService> _logger;
    private readonly IServiceProvider? _serviceProvider;

    public NotificationService(
        IConfiguration configuration,
        INotificationRecipientResolver recipientResolver,
        INotificationTemplateRenderer templateRenderer,
        INotificationPolicyService policyService,
        IHubContext<NotificationHub>? hubContext,
        IAuditTrailService auditTrailService,
        ILogger<NotificationService> logger,
        IServiceProvider? serviceProvider = null)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection string is not configured.");
        _recipientResolver = recipientResolver;
        _templateRenderer = templateRenderer;
        _policyService = policyService;
        _hubContext = hubContext;
        _auditTrailService = auditTrailService;
        _logger = logger;
        _serviceProvider = serviceProvider;
    }

    // ------------------------------------------------------------------------
    // 1. Transactional Outbox Queueing
    // ------------------------------------------------------------------------
    public async Task<long> QueueOutboxEventAsync(
        SqlConnection? con,
        SqlTransaction? tx,
        string eventCode,
        string module,
        string? relatedRecordId,
        Dictionary<string, object?> payload,
        string idempotencyKey,
        string? correlationId = null)
    {
        if (string.IsNullOrWhiteSpace(eventCode)) throw new ArgumentException("EventCode is required.", nameof(eventCode));
        if (string.IsNullOrWhiteSpace(idempotencyKey)) throw new ArgumentException("IdempotencyKey is required.", nameof(idempotencyKey));

        var json = JsonSerializer.Serialize(payload ?? new());

        bool disposeCon = false;
        if (con == null)
        {
            con = new SqlConnection(_connectionString);
            await con.OpenAsync();
            disposeCon = true;
        }

        try
        {
            using var cmd = new SqlCommand("[dbo].[usp_InsertNotificationOutbox]", con, tx)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@EventCode", eventCode.Trim());
            cmd.Parameters.AddWithValue("@Module", module.Trim());
            cmd.Parameters.AddWithValue("@RelatedRecordID", (object?)relatedRecordId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@PayloadJson", json);
            cmd.Parameters.AddWithValue("@IdempotencyKey", idempotencyKey.Trim());
            cmd.Parameters.AddWithValue("@CorrelationID", (object?)correlationId ?? DBNull.Value);

            using var rdr = await cmd.ExecuteReaderAsync();
            if (await rdr.ReadAsync())
            {
                var outboxId = Convert.ToInt64(rdr["OutboxID"]);
                try
                {
                    _serviceProvider?.GetService<NotificationBackgroundWorker>()?.TriggerImmediateProcessing();
                }
                catch { }
                return outboxId;
            }
            return 0;
        }
        finally
        {
            if (disposeCon) await con.DisposeAsync();
        }
    }

    // Creates the outbox event after applying the required checks.
    public Task<long> QueueOutboxEventAsync(
        string eventCode,
        string module,
        string? relatedRecordId,
        Dictionary<string, object?> payload,
        string idempotencyKey,
        string? correlationId = null)
    {
        return QueueOutboxEventAsync(null, null, eventCode, module, relatedRecordId, payload, idempotencyKey, correlationId);
    }

    // ------------------------------------------------------------------------
    // 2. Querying Notifications
    // ------------------------------------------------------------------------
    public async Task<NotificationPagedResultDTO> GetUserNotificationsPagedAsync(string loginId, NotificationFilterDTO filter)
    {
        var result = new NotificationPagedResultDTO
        {
            PageIndex = filter.PageIndex,
            PageSize = filter.PageSize
        };

        using var con = new SqlConnection(_connectionString);
        await con.OpenAsync();

        using var cmd = new SqlCommand("[dbo].[usp_GetUserNotificationsPaged]", con)
        {
            CommandType = CommandType.StoredProcedure
        };
        cmd.Parameters.AddWithValue("@LoginID", loginId.Trim());
        cmd.Parameters.AddWithValue("@StatusFilter", filter.Status ?? "ALL");
        cmd.Parameters.AddWithValue("@ModuleFilter", (object?)filter.Module ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@PriorityFilter", (object?)filter.Priority ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@SearchTerm", (object?)filter.Search ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@FromDate", (object?)filter.FromDate ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@ToDate", (object?)filter.ToDate ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@PageIndex", filter.PageIndex);
        cmd.Parameters.AddWithValue("@PageSize", filter.PageSize);

        using var rdr = await cmd.ExecuteReaderAsync();
        while (await rdr.ReadAsync())
        {
            bool isMandatory = false;
            try
            {
                var ord = rdr.GetOrdinal("IsMandatory");
                if (!rdr.IsDBNull(ord)) isMandatory = Convert.ToBoolean(rdr.GetValue(ord));
            }
            catch { }

            string rowUserId = loginId;
            try
            {
                var ord = rdr.GetOrdinal("UserID");
                if (!rdr.IsDBNull(ord)) rowUserId = rdr.GetString(ord);
            }
            catch { }

            DateTime rawCreated = Convert.ToDateTime(rdr["CreatedDate"]);
            var createdDate = new DateTimeOffset(DateTime.SpecifyKind(rawCreated, DateTimeKind.Utc));

            DateTimeOffset? readDate = null;
            if (rdr["ReadDate"] != DBNull.Value)
            {
                var rawRead = Convert.ToDateTime(rdr["ReadDate"]);
                readDate = new DateTimeOffset(DateTime.SpecifyKind(rawRead, DateTimeKind.Utc));
            }

            DateTimeOffset? eventOccurredAtUtc = null;
            try
            {
                var ordEvent = rdr.GetOrdinal("EventOccurredAtUtc");
                if (!rdr.IsDBNull(ordEvent))
                {
                    var rawEvent = Convert.ToDateTime(rdr.GetValue(ordEvent));
                    eventOccurredAtUtc = new DateTimeOffset(DateTime.SpecifyKind(rawEvent, DateTimeKind.Utc));
                }
            }
            catch { }

            DateTimeOffset? deliveredAtUtc = null;
            try
            {
                var ordDeliv = rdr.GetOrdinal("DeliveredAtUtc");
                if (!rdr.IsDBNull(ordDeliv))
                {
                    var rawDeliv = Convert.ToDateTime(rdr.GetValue(ordDeliv));
                    deliveredAtUtc = new DateTimeOffset(DateTime.SpecifyKind(rawDeliv, DateTimeKind.Utc));
                }
            }
            catch { }

            result.Items.Add(new NotificationItemDTO
            {
                NotificationID = Convert.ToInt64(rdr["NotificationID"]),
                UserId = rowUserId,
                NotificationTypeID = rdr["NotificationTypeID"] != DBNull.Value ? Convert.ToInt32(rdr["NotificationTypeID"]) : null,
                NotificationType = rdr["NotificationType"]?.ToString() ?? "General",
                Title = rdr["Title"]?.ToString() ?? string.Empty,
                Message = rdr["Message"]?.ToString() ?? string.Empty,
                Module = rdr["Module"]?.ToString() ?? "General",
                ReferenceType = rdr["ReferenceType"] != DBNull.Value ? rdr["ReferenceType"]?.ToString() : null,
                ReferenceID = rdr["ReferenceID"] != DBNull.Value ? rdr["ReferenceID"]?.ToString() : null,
                NavigationURL = rdr["NavigationURL"] != DBNull.Value ? rdr["NavigationURL"]?.ToString() : null,
                Priority = rdr["Priority"]?.ToString() ?? "NORMAL",
                IsRead = Convert.ToBoolean(rdr["IsRead"]),
                ReadDate = readDate,
                IsDismissed = Convert.ToBoolean(rdr["IsDismissed"]),
                IsMandatory = isMandatory,
                CreatedDate = createdDate,
                EventOccurredAtUtc = eventOccurredAtUtc ?? createdDate,
                DeliveredAtUtc = deliveredAtUtc
            });

            if (result.TotalRecords == 0 && rdr["TotalRecords"] != DBNull.Value)
            {
                result.TotalRecords = Convert.ToInt32(rdr["TotalRecords"]);
            }
        }

        rdr.Close();

        // Get unread count
        result.UnreadCount = await GetUnreadCountAsync(loginId);

        return result;
    }

    // Returns the result produced by get unread count.
    public async Task<int> GetUnreadCountAsync(string loginId)
    {
        using var con = new SqlConnection(_connectionString);
        await con.OpenAsync();

        using var cmd = new SqlCommand("[dbo].[usp_GetNotificationUnreadCount]", con)
        {
            CommandType = CommandType.StoredProcedure
        };
        cmd.Parameters.AddWithValue("@LoginID", loginId.Trim());
        var res = await cmd.ExecuteScalarAsync();
        return res != null && res != DBNull.Value ? Convert.ToInt32(res) : 0;
    }

    // Marks one notification as read and pushes the new unread count to the user's live connection.
    public async Task<bool> MarkAsReadAsync(long notificationId, string loginId)
    {
        using var con = new SqlConnection(_connectionString);
        await con.OpenAsync();

        using var cmd = new SqlCommand("[dbo].[usp_MarkNotificationAsRead]", con)
        {
            CommandType = CommandType.StoredProcedure
        };
        cmd.Parameters.AddWithValue("@NotificationID", notificationId);
        cmd.Parameters.AddWithValue("@LoginID", loginId.Trim());

        var affected = Convert.ToInt32(await cmd.ExecuteScalarAsync());
        if (affected > 0)
        {
            if (_hubContext != null)
            {
                // Push updated unread count to user via SignalR
                var unread = await GetUnreadCountAsync(loginId);
                await _hubContext.Clients.Group(NotificationHub.GetUserGroup(loginId))
                    .SendAsync("UpdateUnreadCount", unread);
            }
            return true;
        }
        return false;
    }

    // Marks all notifications as read and immediately resets the user's live unread count.
    public async Task<int> MarkAllAsReadAsync(string loginId)
    {
        using var con = new SqlConnection(_connectionString);
        await con.OpenAsync();

        using var cmd = new SqlCommand("[dbo].[usp_MarkAllNotificationsAsRead]", con)
        {
            CommandType = CommandType.StoredProcedure
        };
        cmd.Parameters.AddWithValue("@LoginID", loginId.Trim());

        var affected = Convert.ToInt32(await cmd.ExecuteScalarAsync());

        if (_hubContext != null)
        {
            // Push 0 unread count via SignalR
            await _hubContext.Clients.Group(NotificationHub.GetUserGroup(loginId))
                .SendAsync("UpdateUnreadCount", 0);
        }

        return affected;
    }

    // Safely completes the dismiss notification operation.
    public async Task<bool> DismissNotificationAsync(long notificationId, string loginId)
    {
        using var con = new SqlConnection(_connectionString);
        await con.OpenAsync();

        using var cmd = new SqlCommand("[dbo].[usp_DismissNotification]", con)
        {
            CommandType = CommandType.StoredProcedure
        };
        cmd.Parameters.AddWithValue("@NotificationID", notificationId);
        cmd.Parameters.AddWithValue("@LoginID", loginId.Trim());

        var affected = Convert.ToInt32(await cmd.ExecuteScalarAsync());
        if (affected > 0)
        {
            if (_hubContext != null)
            {
                var unread = await GetUnreadCountAsync(loginId);
                await _hubContext.Clients.Group(NotificationHub.GetUserGroup(loginId))
                    .SendAsync("UpdateUnreadCount", unread);
            }
            return true;
        }
        return false;
    }

    // Returns the result produced by get user preferences.
    public async Task<List<NotificationPreferenceItemDTO>> GetUserPreferencesAsync(string loginId)
    {
        var list = new List<NotificationPreferenceItemDTO>();

        using var con = new SqlConnection(_connectionString);
        await con.OpenAsync();

        using var cmd = new SqlCommand("[dbo].[usp_GetNotificationPreferences]", con)
        {
            CommandType = CommandType.StoredProcedure
        };
        cmd.Parameters.AddWithValue("@LoginID", loginId.Trim());

        using var rdr = await cmd.ExecuteReaderAsync();
        while (await rdr.ReadAsync())
        {
            list.Add(new NotificationPreferenceItemDTO
            {
                NotificationTypeID = Convert.ToInt32(rdr["NotificationTypeID"]),
                NotificationCode = rdr["NotificationCode"]?.ToString() ?? string.Empty,
                NotificationName = rdr["NotificationName"]?.ToString() ?? string.Empty,
                Module = rdr["Module"]?.ToString() ?? string.Empty,
                DefaultPriority = rdr["DefaultPriority"]?.ToString() ?? "NORMAL",
                IsMandatory = Convert.ToBoolean(rdr["IsMandatory"]),
                InAppEnabled = Convert.ToBoolean(rdr["InAppEnabled"]),
                EmailEnabled = Convert.ToBoolean(rdr["EmailEnabled"]),
                RealTimeEnabled = Convert.ToBoolean(rdr["RealTimeEnabled"])
            });
        }

        return list;
    }

    // Updates data through update user preference and keeps the state consistent.
    public async Task<bool> UpdateUserPreferenceAsync(string loginId, int notificationTypeId, string channel, bool isEnabled)
    {
        using var con = new SqlConnection(_connectionString);
        await con.OpenAsync();

        using var cmd = new SqlCommand("[dbo].[usp_UpdateNotificationPreference]", con)
        {
            CommandType = CommandType.StoredProcedure
        };
        cmd.Parameters.AddWithValue("@LoginID", loginId.Trim());
        cmd.Parameters.AddWithValue("@NotificationTypeID", notificationTypeId);
        cmd.Parameters.AddWithValue("@Channel", channel.Trim().ToUpperInvariant());
        cmd.Parameters.AddWithValue("@IsEnabled", isEnabled);
        cmd.Parameters.AddWithValue("@UpdatedBy", loginId.Trim());

        await cmd.ExecuteNonQueryAsync();

        // Audit preference change
        try
        {
            await _auditTrailService.RecordSecurityEventAsync(
                "UPDATE_PREFERENCE",
                $"User '{loginId}' updated notification channel '{channel}' preference for type {notificationTypeId} to {isEnabled}.",
                $"{loginId}:{notificationTypeId}:{channel}",
                loginId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to write audit trail for preference update");
        }

        return true;
    }

    // Retries the dead letter after a previous failure.
    public async Task<bool> RetryDeadLetterAsync(long outboxId, string requestedBy)
    {
        using var con = new SqlConnection(_connectionString);
        await con.OpenAsync();

        using var cmd = new SqlCommand("[dbo].[usp_RetryDeadLetterOutbox]", con)
        {
            CommandType = CommandType.StoredProcedure
        };
        cmd.Parameters.AddWithValue("@OutboxID", outboxId);
        cmd.Parameters.AddWithValue("@RequestedBy", requestedBy.Trim());

        await cmd.ExecuteNonQueryAsync();
        return true;
    }

    // ------------------------------------------------------------------------
    // 3. Worker Outbox Batch Processing
    // ------------------------------------------------------------------------
    public async Task<int> ProcessOutboxBatchAsync(int batchSize = 20, CancellationToken ct = default)
    {
        int processedCount = 0;

        using var con = new SqlConnection(_connectionString);
        await con.OpenAsync(ct);

        // Claim batch atomically
        var events = new List<OutboxClaimRecord>();
        using (var claimCmd = new SqlCommand("[dbo].[usp_ClaimNotificationOutboxBatch]", con)
        {
            CommandType = CommandType.StoredProcedure
        })
        {
            claimCmd.Parameters.AddWithValue("@BatchSize", batchSize);
            using var rdr = await claimCmd.ExecuteReaderAsync(ct);
            while (await rdr.ReadAsync(ct))
            {
                DateTime rawCreated = Convert.ToDateTime(rdr["CreatedDate"]);
                var outboxCreatedDate = new DateTimeOffset(DateTime.SpecifyKind(rawCreated, DateTimeKind.Utc));

                events.Add(new OutboxClaimRecord
                {
                    OutboxID = Convert.ToInt64(rdr["OutboxID"]),
                    EventCode = rdr["EventCode"]?.ToString() ?? string.Empty,
                    Module = rdr["Module"]?.ToString() ?? "General",
                    RelatedRecordID = rdr["RelatedRecordID"] != DBNull.Value ? rdr["RelatedRecordID"]?.ToString() : null,
                    PayloadJson = rdr["PayloadJson"]?.ToString() ?? "{}",
                    RetryCount = Convert.ToInt32(rdr["RetryCount"]),
                    CreatedDate = outboxCreatedDate,
                    CorrelationID = rdr["CorrelationID"] != DBNull.Value ? rdr["CorrelationID"]?.ToString() : null
                });
            }
        }

        if (events.Count == 0) return 0;

        var settings = await _policyService.GetAdminSettingsAsync(con);

        foreach (var ev in events)
        {
            if (ct.IsCancellationRequested) break;

            try
            {
                var payload = JsonSerializer.Deserialize<Dictionary<string, object?>>(ev.PayloadJson) ?? new();

                // 1. Centralized policy evaluation (Level 1 Global + Level 2 Types & Channels + Quiet Hours)
                var policy = await _policyService.EvaluateOutboxEventAsync(con, ev.EventCode);

                if (policy.Outcome == NotificationPolicyOutcome.Deferred)
                {
                    _logger.LogInformation("Outbox event {OutboxID} ({EventCode}) deferred by policy: {Reason}. DeferredUntilUtc: {DeferredUntilUtc}",
                        ev.OutboxID, ev.EventCode, policy.SuppressedReason, policy.DeferredUntilUtc);

                    await UpdateOutboxStatusAsync(con, ev.OutboxID, "DEFERRED", policy.SuppressedReason, false, policy.DeferredUntilUtc?.UtcDateTime);
                    processedCount++;
                    continue;
                }

                if (policy.Outcome == NotificationPolicyOutcome.Suppressed)
                {
                    _logger.LogInformation("Outbox event {OutboxID} ({EventCode}) suppressed by policy: {Reason}",
                        ev.OutboxID, ev.EventCode, policy.SuppressedReason);

                    await UpdateOutboxStatusAsync(con, ev.OutboxID, "SUPPRESSED", policy.SuppressedReason, false);
                    processedCount++;
                    continue;
                }

                var typeId = policy.NotificationTypeID;
                var priority = policy.Priority;
                var isMandatory = policy.IsMandatory;
                var titleTmpl = policy.TitleTemplate;
                var msgTmpl = policy.MessageTemplate;
                var urlTmpl = policy.ActionURLTemplate;

                // 2. Resolve Recipients
                var recipients = await _recipientResolver.ResolveRecipientsAsync(
                    ev.EventCode, ev.Module, ev.RelatedRecordID, payload);

                if (recipients.Count == 0)
                {
                    _logger.LogWarning("No recipients resolved for outbox event {OutboxID} (EventCode: {EventCode})",
                        ev.OutboxID, ev.EventCode);

                    // Mark completed with note
                    await UpdateOutboxStatusAsync(con, ev.OutboxID, "COMPLETED", "No recipients resolved.", false);
                    processedCount++;
                    continue;
                }

                // 3. Render templates
                var title = _templateRenderer.Render(titleTmpl, payload);
                if (string.IsNullOrWhiteSpace(title)) title = ev.EventCode;

                var message = _templateRenderer.Render(msgTmpl, payload);
                if (string.IsNullOrWhiteSpace(message)) message = $"Notification for {ev.EventCode}";

                var actionUrl = _templateRenderer.SanitizeActionUrl(_templateRenderer.Render(urlTmpl, payload));

                // 4. Create in-app notifications and trigger delivery according to policy
                foreach (var recipient in recipients)
                {
                    long notifId = 0;
                    if (policy.DeliverInApp)
                    {
                        notifId = await InsertInAppNotificationAsync(
                            con,
                            typeId,
                            ev.EventCode,
                            recipient.LoginID,
                            recipient.EmployeeID,
                            title,
                            message,
                            ev.Module,
                            ev.Module,
                            ev.RelatedRecordID,
                            actionUrl,
                            priority,
                            ev.CorrelationID,
                            ev.OutboxID,
                            ev.CreatedDate,
                            DateTimeOffset.UtcNow);

                        // Push via SignalR (Real-time channel) if enabled
                        if (policy.DeliverRealTime)
                        {
                            try
                            {
                                var unread = await GetUnreadCountAsync(recipient.LoginID);
                                var notifItem = new NotificationItemDTO
                                {
                                    NotificationID = notifId,
                                    UserId = recipient.LoginID,
                                    NotificationTypeID = typeId,
                                    NotificationType = ev.EventCode,
                                    Title = title,
                                    Message = message,
                                    Module = ev.Module,
                                    ReferenceType = ev.Module,
                                    ReferenceID = ev.RelatedRecordID,
                                    NavigationURL = actionUrl,
                                    Priority = priority,
                                    IsRead = false,
                                    IsDismissed = false,
                                    IsMandatory = isMandatory,
                                    CreatedDate = DateTimeOffset.UtcNow,
                                    EventOccurredAtUtc = ev.CreatedDate,
                                    DeliveredAtUtc = DateTimeOffset.UtcNow
                                };

                                if (_hubContext != null)
                                {
                                    var group = NotificationHub.GetUserGroup(recipient.LoginID);
                                    await _hubContext.Clients.Group(group).SendAsync("ReceiveNotification", notifItem, ct);
                                    await _hubContext.Clients.Group(group).SendAsync("UpdateUnreadCount", unread, ct);
                                }

                                // Log real-time delivery
                                await LogDeliveryAttemptAsync(con, notifId, ev.OutboxID, "REAL_TIME", 1, "DELIVERED", null);
                            }
                            catch (Exception hubEx)
                            {
                                _logger.LogDebug(hubEx, "SignalR push to {Login} recorded as offline", recipient.LoginID);
                                await LogDeliveryAttemptAsync(con, notifId, ev.OutboxID, "REAL_TIME", 1, "SKIPPED_NOT_CONFIGURED", hubEx.Message);
                            }
                        }
                    }

                    // Optional Email delivery if enabled by policy
                    if (policy.DeliverEmail)
                    {
                        await AttemptEmailDeliveryAsync(con, notifId, ev.OutboxID, recipient, title, message);
                    }
                }

                // 5. Mark Outbox event COMPLETED
                await UpdateOutboxStatusAsync(con, ev.OutboxID, "COMPLETED", null, false);
                processedCount++;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing outbox event {OutboxID} (EventCode: {EventCode})",
                    ev.OutboxID, ev.EventCode);

                int retryDelay = settings?.RetryDelaySeconds ?? 60;
                bool enableRetry = settings?.EnableRetry ?? true;

                if (!enableRetry)
                {
                    await UpdateOutboxStatusAsync(con, ev.OutboxID, "DEAD_LETTER", ex.Message, false);
                }
                else
                {
                    await UpdateOutboxStatusAsync(con, ev.OutboxID, "FAILED", ex.Message, true, null, retryDelay);
                }
            }
        }

        return processedCount;
    }

    private static async Task<(int? TypeID, string Priority, bool IsMandatory, string Title, string Msg, string Url)>
        GetTemplateInfoAsync(SqlConnection con, string eventCode)
    {
        const string sql = @"
            SELECT TOP 1
                t.[NotificationTypeID],
                t.[DefaultPriority],
                t.[IsMandatory],
                tmpl.[TitleTemplate],
                tmpl.[MessageTemplate],
                tmpl.[ActionURLTemplate]
            FROM [dbo].[GP_NotificationTypes] t
            LEFT JOIN [dbo].[GP_NotificationTemplates] tmpl
                ON t.[NotificationTypeID] = tmpl.[NotificationTypeID] AND tmpl.[Channel] = 'IN_APP' AND tmpl.[IsActive] = 1
            WHERE t.[NotificationCode] = @Code AND t.[IsActive] = 1;";

        using var cmd = new SqlCommand(sql, con);
        cmd.Parameters.AddWithValue("@Code", eventCode.Trim());
        using var rdr = await cmd.ExecuteReaderAsync();
        if (await rdr.ReadAsync())
        {
            return (
                rdr["NotificationTypeID"] != DBNull.Value ? Convert.ToInt32(rdr["NotificationTypeID"]) : null,
                rdr["DefaultPriority"]?.ToString() ?? "NORMAL",
                rdr["IsMandatory"] != DBNull.Value && Convert.ToBoolean(rdr["IsMandatory"]),
                rdr["TitleTemplate"]?.ToString() ?? eventCode,
                rdr["MessageTemplate"]?.ToString() ?? eventCode,
                rdr["ActionURLTemplate"]?.ToString() ?? "/main/dashboard"
            );
        }

        return (null, "NORMAL", false, eventCode, eventCode, "/main/dashboard");
    }

    // Creates the in app notification after applying the required checks.
    public async Task<long> CreateInAppNotificationAsync(
        string loginId,
        string eventCode,
        string title,
        string message,
        string module,
        string priority,
        string? navUrl,
        bool isMandatory,
        string? correlationId)
    {
        using var con = new SqlConnection(_connectionString);
        await con.OpenAsync();

        return await InsertInAppNotificationAsync(
            con,
            null,
            eventCode,
            loginId,
            null,
            title,
            message,
            module,
            null,
            null,
            navUrl,
            priority,
            correlationId,
            0);
    }

    // Creates the in app notification after applying the required checks.
    private static async Task<long> InsertInAppNotificationAsync(
        SqlConnection con,
        int? typeId,
        string eventCode,
        string loginId,
        int? employeeId,
        string title,
        string message,
        string module,
        string? refType,
        string? refId,
        string? navUrl,
        string priority,
        string? correlationId,
        long outboxId,
        DateTimeOffset? eventOccurredAtUtc = null,
        DateTimeOffset? deliveredAtUtc = null)
    {
        using var cmd = new SqlCommand("[dbo].[usp_InsertNotification]", con)
        {
            CommandType = CommandType.StoredProcedure
        };
        cmd.Parameters.AddWithValue("@NotificationTypeID", (object?)typeId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@NotificationCode", eventCode);
        cmd.Parameters.AddWithValue("@LoginID", (object?)loginId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@EmployeeID", (object?)employeeId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Title", title);
        cmd.Parameters.AddWithValue("@Message", message);
        cmd.Parameters.AddWithValue("@Module", module);
        cmd.Parameters.AddWithValue("@ReferenceType", (object?)refType ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@ReferenceID", (object?)refId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@NavigationURL", (object?)navUrl ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@Priority", priority);
        cmd.Parameters.AddWithValue("@CreatedBy", "NotificationWorker");
        cmd.Parameters.AddWithValue("@CorrelationID", (object?)correlationId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@OutboxID", outboxId <= 0 ? DBNull.Value : (object)outboxId);
        cmd.Parameters.AddWithValue("@EventOccurredAtUtc", (object?)eventOccurredAtUtc?.UtcDateTime ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@DeliveredAtUtc", (object?)deliveredAtUtc?.UtcDateTime ?? DBNull.Value);

        using var rdr = await cmd.ExecuteReaderAsync();
        if (await rdr.ReadAsync())
        {
            return Convert.ToInt64(rdr["NotificationID"]);
        }
        return 0;
    }

    // Updates data through update outbox status and keeps the state consistent.
    private static async Task UpdateOutboxStatusAsync(
        SqlConnection con,
        long outboxId,
        string status,
        string? lastError,
        bool incrementRetry,
        DateTime? nextRetryDate = null,
        int retryDelaySeconds = 30)
    {
        using var cmd = new SqlCommand("[dbo].[usp_UpdateNotificationOutboxStatus]", con)
        {
            CommandType = CommandType.StoredProcedure
        };
        cmd.Parameters.AddWithValue("@OutboxID", outboxId);
        cmd.Parameters.AddWithValue("@Status", status);
        cmd.Parameters.AddWithValue("@LastError", (object?)lastError ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@IncrementRetry", incrementRetry);
        cmd.Parameters.AddWithValue("@RetryDelaySeconds", retryDelaySeconds);
        cmd.Parameters.AddWithValue("@NextRetryDate", (object?)nextRetryDate ?? DBNull.Value);

        await cmd.ExecuteNonQueryAsync();
    }

    // Executes retention maintenance to clean up expired notification and outbox records
    public async Task<NotificationRetentionResultDTO> RunRetentionMaintenanceAsync(int? retentionDays = null, string requestedBy = "System")
    {
        using var con = new SqlConnection(_connectionString);
        await con.OpenAsync();

        using var cmd = new SqlCommand("[dbo].[usp_RunNotificationRetentionMaintenance]", con)
        {
            CommandType = CommandType.StoredProcedure
        };
        cmd.Parameters.AddWithValue("@RetentionDays", (object?)retentionDays ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@RequestedBy", requestedBy);

        using var rdr = await cmd.ExecuteReaderAsync();
        if (await rdr.ReadAsync())
        {
            var result = new NotificationRetentionResultDTO
            {
                RetentionDaysApplied = Convert.ToInt32(rdr["RetentionDaysApplied"]),
                CutoffDateUtc = new DateTimeOffset(DateTime.SpecifyKind(Convert.ToDateTime(rdr["CutoffDateUtc"]), DateTimeKind.Utc)),
                DeletedNotificationsCount = Convert.ToInt32(rdr["DeletedNotificationsCount"]),
                DeletedOutboxCount = Convert.ToInt32(rdr["DeletedOutboxCount"]),
                DeletedDeliveryLogsCount = Convert.ToInt32(rdr["DeletedDeliveryLogsCount"]),
                TotalPurgedRecords = Convert.ToInt32(rdr["TotalPurgedRecords"])
            };

            try
            {
                await _auditTrailService.RecordSecurityEventAsync(
                    "NOTIFICATION_RETENTION_MAINTENANCE",
                    $"Retention maintenance executed by '{requestedBy}'. Purged {result.TotalPurgedRecords} records older than {result.RetentionDaysApplied} days (Cutoff: {result.CutoffDateUtc:yyyy-MM-dd}). Notifications: {result.DeletedNotificationsCount}, Outbox: {result.DeletedOutboxCount}, DeliveryLogs: {result.DeletedDeliveryLogsCount}.",
                    "NOTIFICATION_MAINTENANCE",
                    requestedBy);
            }
            catch (Exception auditEx)
            {
                _logger.LogWarning(auditEx, "Audit logging failed for RunRetentionMaintenance.");
            }

            return result;
        }

        return new NotificationRetentionResultDTO();
    }

    // Performs log delivery attempt for this feature.
    private static async Task LogDeliveryAttemptAsync(
        SqlConnection con,
        long notifId,
        long outboxId,
        string channel,
        int attemptNumber,
        string deliveryStatus,
        string? failureReason)
    {
        using var cmd = new SqlCommand("[dbo].[usp_LogNotificationDeliveryAttempt]", con)
        {
            CommandType = CommandType.StoredProcedure
        };
        cmd.Parameters.AddWithValue("@NotificationID", notifId);
        cmd.Parameters.AddWithValue("@OutboxID", outboxId <= 0 ? DBNull.Value : (object)outboxId);
        cmd.Parameters.AddWithValue("@Channel", channel);
        cmd.Parameters.AddWithValue("@AttemptNumber", attemptNumber);
        cmd.Parameters.AddWithValue("@DeliveryStatus", deliveryStatus);
        cmd.Parameters.AddWithValue("@FailureReason", (object?)failureReason ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@ProviderReference", DBNull.Value);

        await cmd.ExecuteNonQueryAsync();
    }

    // Performs attempt email delivery for this feature.
    private async Task AttemptEmailDeliveryAsync(
        SqlConnection con,
        long notifId,
        long outboxId,
        RecipientInfo recipient,
        string title,
        string message)
    {
        // Email Delivery: Check if email notifications are enabled in system settings or config
        // If not configured, record SKIPPED_NOT_CONFIGURED safely without error
        try
        {
            if (string.IsNullOrWhiteSpace(recipient.Email))
            {
                await LogDeliveryAttemptAsync(con, notifId, outboxId, "EMAIL", 1, "SKIPPED_NOT_CONFIGURED", "Recipient has no email address configured.");
                return;
            }

            // In production, would check SmtpClient or SendGrid API. Since email provider is optional/unconfigured:
            await LogDeliveryAttemptAsync(con, notifId, outboxId, "EMAIL", 1, "SKIPPED_NOT_CONFIGURED", "SMTP server not configured in environment.");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed recording email delivery attempt for notification {NotificationID}", notifId);
        }
    }

    private class OutboxClaimRecord
    {
        public long OutboxID { get; set; }
        public string EventCode { get; set; } = string.Empty;
        public string Module { get; set; } = "General";
        public string? RelatedRecordID { get; set; }
        public string PayloadJson { get; set; } = "{}";
        public int RetryCount { get; set; }
        public DateTimeOffset CreatedDate { get; set; }
        public string? CorrelationID { get; set; }
    }
}

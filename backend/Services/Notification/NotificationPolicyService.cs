using System;
using System.Data;
using System.Data.SqlClient;
using System.Threading.Tasks;
using backend.Model;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace backend.Services.Notification;

public class NotificationPolicyService : INotificationPolicyService
{
    private readonly string _connectionString;
    private readonly ILogger<NotificationPolicyService> _logger;

    public NotificationPolicyService(
        IConfiguration configuration,
        ILogger<NotificationPolicyService> logger)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection string is not configured.");
        _logger = logger;
    }

    public async Task<AdminNotificationSettingsDTO> GetAdminSettingsAsync(SqlConnection? con = null)
    {
        bool disposeCon = false;
        if (con == null)
        {
            con = new SqlConnection(_connectionString);
            await con.OpenAsync();
            disposeCon = true;
        }

        try
        {
            using var cmd = new SqlCommand("[dbo].[usp_GetAdminNotificationSettings]", con)
            {
                CommandType = CommandType.StoredProcedure
            };

            using var rdr = await cmd.ExecuteReaderAsync();
            if (await rdr.ReadAsync())
            {
                return new AdminNotificationSettingsDTO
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
                    UpdatedDate = rdr["UpdatedDate"] != DBNull.Value
                        ? new DateTimeOffset(DateTime.SpecifyKind(Convert.ToDateTime(rdr["UpdatedDate"]), DateTimeKind.Utc))
                        : null,
                    UpdatedBy = rdr["UpdatedBy"]?.ToString()
                };
            }

            return new AdminNotificationSettingsDTO();
        }
        finally
        {
            if (disposeCon) await con.DisposeAsync();
        }
    }

    public async Task<NotificationPolicyEvaluationResult> EvaluateOutboxEventAsync(SqlConnection con, string eventCode)
    {
        var result = new NotificationPolicyEvaluationResult();

        // 1. Fetch Global Level 1 Settings
        var settings = await GetAdminSettingsAsync(con);

        // 2. Fetch Notification Type & Templates
        const string query = @"
            SELECT TOP 1
                t.[NotificationTypeID],
                t.[DefaultPriority],
                t.[IsMandatory],
                t.[IsActive] AS [TypeIsActive],
                tmplInApp.[TitleTemplate] AS [InAppTitle],
                tmplInApp.[MessageTemplate] AS [InAppMessage],
                tmplInApp.[ActionURLTemplate] AS [InAppUrl],
                ISNULL(tmplInApp.[IsActive], 1) AS [InAppActive],
                ISNULL(tmplEmail.[IsActive], 0) AS [EmailActive]
            FROM [dbo].[GP_NotificationTypes] t
            LEFT JOIN [dbo].[GP_NotificationTemplates] tmplInApp
                ON t.[NotificationTypeID] = tmplInApp.[NotificationTypeID] AND tmplInApp.[Channel] = 'IN_APP'
            LEFT JOIN [dbo].[GP_NotificationTemplates] tmplEmail
                ON t.[NotificationTypeID] = tmplEmail.[NotificationTypeID] AND tmplEmail.[Channel] = 'EMAIL'
            WHERE t.[NotificationCode] = @Code;";

        int? typeId = null;
        string priority = "NORMAL";
        bool isMandatory = false;
        bool typeIsActive = true;
        string inAppTitle = eventCode;
        string inAppMsg = eventCode;
        string inAppUrl = "/main/dashboard";
        bool inAppActive = true;
        bool emailActive = false;

        using (var cmd = new SqlCommand(query, con))
        {
            cmd.Parameters.AddWithValue("@Code", eventCode.Trim());
            using var rdr = await cmd.ExecuteReaderAsync();
            if (await rdr.ReadAsync())
            {
                typeId = rdr["NotificationTypeID"] != DBNull.Value ? Convert.ToInt32(rdr["NotificationTypeID"]) : null;
                priority = rdr["DefaultPriority"]?.ToString() ?? "NORMAL";
                isMandatory = rdr["IsMandatory"] != DBNull.Value && Convert.ToBoolean(rdr["IsMandatory"]);
                typeIsActive = rdr["TypeIsActive"] != DBNull.Value && Convert.ToBoolean(rdr["TypeIsActive"]);
                inAppTitle = rdr["InAppTitle"]?.ToString() ?? eventCode;
                inAppMsg = rdr["InAppMessage"]?.ToString() ?? eventCode;
                inAppUrl = rdr["InAppUrl"]?.ToString() ?? "/main/dashboard";
                inAppActive = Convert.ToBoolean(rdr["InAppActive"]);
                emailActive = Convert.ToBoolean(rdr["EmailActive"]);
            }
        }

        result.NotificationTypeID = typeId;
        result.Priority = priority;
        result.IsMandatory = isMandatory;
        result.TitleTemplate = inAppTitle;
        result.MessageTemplate = inAppMsg;
        result.ActionURLTemplate = inAppUrl;

        // 3. Mandatory Policy:
        // Mandatory notifications CANNOT be silenced by global system disable, type toggle, or quiet hours.
        // In-app channel is ALWAYS guaranteed for mandatory events.
        if (isMandatory)
        {
            result.Outcome = NotificationPolicyOutcome.Allowed;
            result.DeliverInApp = true;
            result.DeliverRealTime = settings.EnableRealTimeNotifications;
            result.DeliverEmail = settings.EnableEmailNotifications && emailActive;
            return result;
        }

        // 4. Non-Mandatory Policy:
        // A. Global system status check
        if (!settings.EnableNotificationSystem)
        {
            result.Outcome = NotificationPolicyOutcome.Suppressed;
            result.SuppressedReason = "Global notification system is disabled.";
            return result;
        }

        // B. Notification type status check
        if (!typeIsActive)
        {
            result.Outcome = NotificationPolicyOutcome.Suppressed;
            result.SuppressedReason = $"Notification type '{eventCode}' is disabled.";
            return result;
        }

        // C. Channel active checks
        bool canDeliverInApp = settings.EnableInAppNotifications && inAppActive;
        bool canDeliverEmail = settings.EnableEmailNotifications && emailActive;

        if (!canDeliverInApp && !canDeliverEmail)
        {
            result.Outcome = NotificationPolicyOutcome.Suppressed;
            result.SuppressedReason = $"All configured delivery channels are disabled for notification type '{eventCode}'.";
            return result;
        }

        // D. Quiet hours check (Asia/Colombo UTC+05:30)
        // Valid optional notifications are DEFERRED during quiet hours, NOT permanently suppressed.
        if (settings.EnableQuietHours)
        {
            var sriLankaTime = GetCurrentSriLankaTime();
            if (IsInQuietHours(settings.QuietHoursStart, settings.QuietHoursEnd, sriLankaTime))
            {
                var deferredUntilUtc = CalculateQuietHoursEndUtc(settings.QuietHoursEnd, sriLankaTime);
                result.Outcome = NotificationPolicyOutcome.Deferred;
                result.DeferredUntilUtc = deferredUntilUtc;
                result.SuppressedReason = $"Deferred during quiet hours ({settings.QuietHoursStart} - {settings.QuietHoursEnd} Asia/Colombo) until {deferredUntilUtc:yyyy-MM-dd HH:mm:ss} UTC.";
                return result;
            }
        }

        result.Outcome = NotificationPolicyOutcome.Allowed;
        result.DeliverInApp = canDeliverInApp;
        result.DeliverRealTime = canDeliverInApp && settings.EnableRealTimeNotifications;
        result.DeliverEmail = canDeliverEmail;
        return result;
    }

    private static TimeZoneInfo GetSriLankaTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Colombo");
        }
        catch
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById("Sri Lanka Standard Time");
            }
            catch
            {
                return TimeZoneInfo.CreateCustomTimeZone("LK_CUSTOM", TimeSpan.FromHours(5.5), "Sri Lanka Time", "Sri Lanka Time");
            }
        }
    }

    private static DateTime GetCurrentSriLankaTime()
    {
        try
        {
            var tz = GetSriLankaTimeZone();
            return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz);
        }
        catch
        {
            return DateTime.UtcNow.AddHours(5.5);
        }
    }

    private static DateTimeOffset CalculateQuietHoursEndUtc(string endStr, DateTime localNow)
    {
        if (!TimeSpan.TryParse(endStr, out var endTime))
        {
            endTime = new TimeSpan(6, 0, 0);
        }

        DateTime localEnd;
        if (localNow.TimeOfDay < endTime)
        {
            // Local current time is earlier in the morning than the end time (e.g., 03:00 < 06:00)
            localEnd = localNow.Date.Add(endTime);
        }
        else
        {
            // Local current time is in the evening before midnight (e.g., 23:00 > 06:00) -> ends next morning
            localEnd = localNow.Date.AddDays(1).Add(endTime);
        }

        try
        {
            var tz = GetSriLankaTimeZone();
            var utc = TimeZoneInfo.ConvertTimeToUtc(localEnd, tz);
            return new DateTimeOffset(utc, TimeSpan.Zero);
        }
        catch
        {
            return new DateTimeOffset(localEnd.AddHours(-5.5), TimeSpan.Zero);
        }
    }

    private static bool IsInQuietHours(string startStr, string endStr, DateTime localNow)
    {
        if (!TimeSpan.TryParse(startStr, out var startTime) || !TimeSpan.TryParse(endStr, out var endTime))
        {
            return false;
        }

        var nowTime = localNow.TimeOfDay;

        if (startTime > endTime)
        {
            // Crosses midnight, e.g. 22:00 to 06:00
            return nowTime >= startTime || nowTime < endTime;
        }
        else if (startTime < endTime)
        {
            // Same day, e.g. 01:00 to 05:00
            return nowTime >= startTime && nowTime < endTime;
        }

        return false;
    }
}

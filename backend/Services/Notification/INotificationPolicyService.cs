using System;
using System.Data.SqlClient;
using System.Threading.Tasks;
using backend.Model;

namespace backend.Services.Notification;

public enum NotificationPolicyOutcome
{
    Allowed,
    Suppressed,
    Deferred
}

public class NotificationPolicyEvaluationResult
{
    public NotificationPolicyOutcome Outcome { get; set; } = NotificationPolicyOutcome.Allowed;
    public bool IsAllowed => Outcome == NotificationPolicyOutcome.Allowed;
    public DateTimeOffset? DeferredUntilUtc { get; set; }
    public string? SuppressedReason { get; set; }
    public bool DeliverInApp { get; set; } = true;
    public bool DeliverRealTime { get; set; } = true;
    public bool DeliverEmail { get; set; } = false;
    public bool IsMandatory { get; set; }
    public int? NotificationTypeID { get; set; }
    public string Priority { get; set; } = "NORMAL";
    public string TitleTemplate { get; set; } = string.Empty;
    public string MessageTemplate { get; set; } = string.Empty;
    public string ActionURLTemplate { get; set; } = "/main/dashboard";
}

public interface INotificationPolicyService
{
    Task<NotificationPolicyEvaluationResult> EvaluateOutboxEventAsync(SqlConnection con, string eventCode);
    Task<AdminNotificationSettingsDTO> GetAdminSettingsAsync(SqlConnection? con = null);
}

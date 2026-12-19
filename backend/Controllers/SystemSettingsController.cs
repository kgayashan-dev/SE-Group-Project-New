using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using backend.HelperClasses;
using backend.Model;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles system settings API requests, validation, and responses.
public class SystemSettingsController : ControllerBase
{
    public const int ACCESS_ID_VIEW_SETTINGS = 3001;
    public const int ACCESS_ID_MANAGE_COMPANY = 3201;
    public const int ACCESS_ID_MANAGE_GENERAL = 3202;
    public const int ACCESS_ID_MANAGE_SECURITY = 3203;
    public const int ACCESS_ID_MANAGE_NOTIFICATIONS = 3204;
    public const int ACCESS_ID_MANAGE_INTEGRATIONS = 3205;
    public const int ACCESS_ID_MANAGE_DOCUMENTS = 3206;
    public const int ACCESS_ID_MANAGE_SEQUENCES = 3207;
    public const int ACCESS_ID_VIEW_AUDIT = 3208;
    public const int ACCESS_ID_RUN_HEALTH_CHECK = 3209;

    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;
    private readonly ILogger<SystemSettingsController> _logger;

    public SystemSettingsController(
        DBAccess dba,
        IHttpContextAccessor httpContextAccessor,
        APIHelper apiHelper,
        ILogger<SystemSettingsController> logger)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
        _logger = logger;
    }

    // Checks whether the access meets the required conditions.
    private IActionResult? ValidateAccess(int requiredAccessId, out string userId)
    {
        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        if (!APIHelper.TryGetAuthenticatedUserId(httpCtx, out userId))
        {
            return StatusCode(401, new { success = false, message = "Authentication required. Please log in." });
        }

        if (!_apiHelper.AccessValidate(new[] { requiredAccessId }, httpCtx))
        {
            return StatusCode(403, new { success = false, message = $"Access Denied: You do not have permission for action (AccessID {requiredAccessId})." });
        }

        return null;
    }

    // Handles the sql exception workflow.
    private IActionResult HandleSqlException(SqlException ex, string operationName)
    {
        if (ex.Number >= 58000 && ex.Number <= 58099)
        {
            _logger.LogWarning("Validation rejection in SystemSettingsController.{Operation}: Code {Number}, Message: {Message}", operationName, ex.Number, ex.Message);
            return BadRequest(new { success = false, message = ex.Message });
        }

        _logger.LogError(ex, "SQL error in SystemSettingsController.{Operation}: Code {Number}, Message: {Message}", operationName, ex.Number, ex.Message);
        return StatusCode(500, new { success = false, message = "A database error occurred while processing system settings." });
    }

    // ========================================================================
    // 1. Overview & Health
    // ========================================================================

    // Loads the System Settings overview summary (company profile, security posture, integration status, and latest configuration audit).
    [HttpGet("overview")]
    public IActionResult GetOverview()
    {
        var authCheck = ValidateAccess(ACCESS_ID_VIEW_SETTINGS, out _);
        if (authCheck != null) return authCheck;

        try
        {
            var dt = _dba.GetData("[dbo].[GetSystemSettingsOverview]", Array.Empty<SqlParameter>());
            if (dt.Rows.Count > 0)
            {
                var row = dt.Rows[0];
                var dto = new SystemSettingsOverviewDTO
                {
                    IsCompanyConfigured = Convert.ToBoolean(row["IsCompanyConfigured"]),
                    CompanyName = row["CompanyName"] == DBNull.Value ? null : Convert.ToString(row["CompanyName"]),
                    CompanyCode = row["CompanyCode"] == DBNull.Value ? null : Convert.ToString(row["CompanyCode"]),
                    CurrencyCode = Convert.ToString(row["CurrencyCode"]) ?? "LKR",
                    TimeZone = Convert.ToString(row["TimeZone"]) ?? "Asia/Colombo",
                    PasswordExpiryDays = Convert.ToInt32(row["PasswordExpiryDays"]),
                    MaximumFailedLoginAttempts = Convert.ToInt32(row["MaximumFailedLoginAttempts"]),
                    EnableInAppNotifications = Convert.ToBoolean(row["EnableInAppNotifications"]),
                    EnableEmailNotifications = Convert.ToBoolean(row["EnableEmailNotifications"]),
                    ActiveIntegrationsCount = Convert.ToInt32(row["ActiveIntegrationsCount"]),
                    TotalIntegrationsCount = Convert.ToInt32(row["TotalIntegrationsCount"]),
                    MaximumUploadSizeMB = Convert.ToInt32(row["MaximumUploadSizeMB"]),
                    ActiveSequencesCount = Convert.ToInt32(row["ActiveSequencesCount"]),
                    LastSettingsChangeDate = row["LastSettingsChangeDate"] == DBNull.Value ? null : Convert.ToDateTime(row["LastSettingsChangeDate"]),
                    LastSettingsChangeBy = APIHelper.ResolveActorDisplayName(row["LastSettingsChangeBy"] == DBNull.Value ? null : Convert.ToString(row["LastSettingsChangeBy"])),
                    LastSettingsChangeSection = row["LastSettingsChangeSection"] == DBNull.Value ? null : Convert.ToString(row["LastSettingsChangeSection"])
                };
                return Ok(new { success = true, data = dto });
            }

            return Ok(new { success = true, data = new SystemSettingsOverviewDTO() });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetOverview));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in GetOverview");
            return StatusCode(500, new { success = false, message = "Failed to retrieve system settings overview." });
        }
    }

    [HttpGet("health")]
    // Returns the result produced by get health summary.
    public IActionResult GetHealthSummary()
    {
        var authCheck = ValidateAccess(ACCESS_ID_VIEW_SETTINGS, out _);
        if (authCheck != null) return authCheck;

        try
        {
            var dt = _dba.GetData("[dbo].[GetSystemHealthSummary]", Array.Empty<SqlParameter>());
            if (dt.Rows.Count > 0)
            {
                var row = dt.Rows[0];
                var dto = new SystemHealthSummaryDTO
                {
                    DatabaseConnected = Convert.ToBoolean(row["DatabaseConnected"]),
                    ApiStatus = Convert.ToString(row["ApiStatus"]) ?? "HEALTHY",
                    CompanyProfileConfigured = Convert.ToBoolean(row["CompanyProfileConfigured"]),
                    ActiveSecurityPolicyFound = Convert.ToBoolean(row["ActiveSecurityPolicyFound"]),
                    ActiveGeneralSettingsFound = Convert.ToBoolean(row["ActiveGeneralSettingsFound"]),
                    ActiveNotificationSettingsFound = Convert.ToBoolean(row["ActiveNotificationSettingsFound"]),
                    ActiveDocumentPolicyFound = Convert.ToBoolean(row["ActiveDocumentPolicyFound"]),
                    TotalIntegrationsCount = Convert.ToInt32(row["TotalIntegrationsCount"]),
                    EnabledIntegrationsCount = Convert.ToInt32(row["EnabledIntegrationsCount"]),
                    BiometricIntegrationEnabled = Convert.ToBoolean(row["BiometricIntegrationEnabled"]),
                    BiometricLastSyncDate = row["BiometricLastSyncDate"] == DBNull.Value ? null : Convert.ToDateTime(row["BiometricLastSyncDate"]),
                    CbslIntegrationEnabled = Convert.ToBoolean(row["CbslIntegrationEnabled"]),
                    CbslLastSyncDate = row["CbslLastSyncDate"] == DBNull.Value ? null : Convert.ToDateTime(row["CbslLastSyncDate"]),
                    EmailIntegrationEnabled = Convert.ToBoolean(row["EmailIntegrationEnabled"]),
                    ReportStorageEnabled = Convert.ToBoolean(row["ReportStorageEnabled"]),
                    TotalNumberSequences = Convert.ToInt32(row["TotalNumberSequences"])
                };
                return Ok(new { success = true, data = dto });
            }

            return Ok(new { success = true, data = new SystemHealthSummaryDTO() });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetHealthSummary));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in GetHealthSummary");
            return StatusCode(500, new { success = false, message = "Failed to retrieve system health summary." });
        }
    }

    // ========================================================================
    // 2. Company Profile
    // ========================================================================

    // Retrieves the organization's company profile settings (name, registration code, currency, timezone, and report footer details).
    [HttpGet("company")]
    public IActionResult GetCompanySettings([FromQuery] int? id)
    {
        var authCheck = ValidateAccess(ACCESS_ID_VIEW_SETTINGS, out _);
        if (authCheck != null) return authCheck;

        try
        {
            var pList = new[]
            {
                new SqlParameter("@CompanySettingID", SqlDbType.Int) { Value = (object?)id ?? DBNull.Value }
            };

            var dt = _dba.GetData("[dbo].[GetCompanySettings]", pList);
            if (dt.Rows.Count > 0)
            {
                var dto = MapCompanySettings(dt.Rows[0]);
                return Ok(new { success = true, data = dto });
            }

            return Ok(new { success = true, data = (CompanySettingsDTO?)null, message = "No company settings found." });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetCompanySettings));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in GetCompanySettings");
            return StatusCode(500, new { success = false, message = "Failed to retrieve company settings." });
        }
    }

    [HttpPost("company")]
    // Updates data through save company settings and keeps the state consistent.
    public IActionResult SaveCompanySettings([FromBody] SaveCompanySettingsRequest req)
    {
        var authCheck = ValidateAccess(ACCESS_ID_MANAGE_COMPANY, out var userId);
        if (authCheck != null) return authCheck;

        if (!ModelState.IsValid)
        {
            return BadRequest(new { success = false, message = "Validation failed for company settings payload.", errors = ModelState });
        }

        try
        {
            var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
            var ua = Request.Headers.UserAgent.ToString();
            var action = (req.CompanySettingID.HasValue && req.CompanySettingID.Value > 0) ? "U" : "I";

            var pList = new[]
            {
                new SqlParameter("@Action", SqlDbType.Char, 1) { Value = action },
                new SqlParameter("@CompanySettingID", SqlDbType.Int) { Value = (object?)req.CompanySettingID ?? DBNull.Value },
                new SqlParameter("@CompanyCode", SqlDbType.NVarChar, 50) { Value = req.CompanyCode },
                new SqlParameter("@CompanyName", SqlDbType.NVarChar, 200) { Value = req.CompanyName },
                new SqlParameter("@RegistrationNumber", SqlDbType.NVarChar, 100) { Value = (object?)req.RegistrationNumber ?? DBNull.Value },
                new SqlParameter("@TaxIdentificationNumber", SqlDbType.NVarChar, 100) { Value = (object?)req.TaxIdentificationNumber ?? DBNull.Value },
                new SqlParameter("@AddressLine1", SqlDbType.NVarChar, 200) { Value = (object?)req.AddressLine1 ?? DBNull.Value },
                new SqlParameter("@AddressLine2", SqlDbType.NVarChar, 200) { Value = (object?)req.AddressLine2 ?? DBNull.Value },
                new SqlParameter("@City", SqlDbType.NVarChar, 100) { Value = (object?)req.City ?? DBNull.Value },
                new SqlParameter("@District", SqlDbType.NVarChar, 100) { Value = (object?)req.District ?? DBNull.Value },
                new SqlParameter("@Country", SqlDbType.NVarChar, 100) { Value = (object?)req.Country ?? DBNull.Value },
                new SqlParameter("@PostalCode", SqlDbType.NVarChar, 20) { Value = (object?)req.PostalCode ?? DBNull.Value },
                new SqlParameter("@Phone", SqlDbType.NVarChar, 50) { Value = (object?)req.Phone ?? DBNull.Value },
                new SqlParameter("@Email", SqlDbType.NVarChar, 100) { Value = (object?)req.Email ?? DBNull.Value },
                new SqlParameter("@Website", SqlDbType.NVarChar, 150) { Value = (object?)req.Website ?? DBNull.Value },
                new SqlParameter("@LogoPath", SqlDbType.NVarChar, 255) { Value = (object?)req.LogoPath ?? DBNull.Value },
                new SqlParameter("@ReportFooterText", SqlDbType.NVarChar, 500) { Value = (object?)req.ReportFooterText ?? DBNull.Value },
                new SqlParameter("@PayslipFooterText", SqlDbType.NVarChar, 500) { Value = (object?)req.PayslipFooterText ?? DBNull.Value },
                new SqlParameter("@CurrencyCode", SqlDbType.VarChar, 10) { Value = req.CurrencyCode },
                new SqlParameter("@CurrencySymbol", SqlDbType.NVarChar, 10) { Value = req.CurrencySymbol },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = req.IsActive },
                new SqlParameter("@RequestedBy", SqlDbType.VarChar, 100) { Value = userId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50) { Value = ip },
                new SqlParameter("@UserAgent", SqlDbType.NVarChar, 500) { Value = ua }
            };

            var dt = _dba.GetData("[dbo].[InsertOrUpdateCompanySettings]", pList);
            int settingId = 0;
            string msg = "Company settings saved successfully.";
            if (dt.Rows.Count > 0)
            {
                settingId = Convert.ToInt32(dt.Rows[0]["CompanySettingID"]);
                msg = Convert.ToString(dt.Rows[0]["Message"]) ?? msg;
            }

            return Ok(new { success = true, companySettingId = settingId, message = msg });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(SaveCompanySettings));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in SaveCompanySettings");
            return StatusCode(500, new { success = false, message = "Failed to save company settings." });
        }
    }

    // ========================================================================
    // 3. General Settings
    // ========================================================================

    // Retrieves general application settings (date/time format, pagination defaults, and localization preferences).
    [HttpGet("general")]
    public IActionResult GetGeneralSettings([FromQuery] int? id)
    {
        var authCheck = ValidateAccess(ACCESS_ID_VIEW_SETTINGS, out _);
        if (authCheck != null) return authCheck;

        try
        {
            var pList = new[]
            {
                new SqlParameter("@GeneralSettingID", SqlDbType.Int) { Value = (object?)id ?? DBNull.Value }
            };

            var dt = _dba.GetData("[dbo].[GetGeneralSystemSettings]", pList);
            if (dt.Rows.Count > 0)
            {
                var dto = MapGeneralSettings(dt.Rows[0]);
                return Ok(new { success = true, data = dto });
            }

            return Ok(new { success = true, data = (GeneralSystemSettingsDTO?)null, message = "No general settings found." });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetGeneralSettings));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in GetGeneralSettings");
            return StatusCode(500, new { success = false, message = "Failed to retrieve general system settings." });
        }
    }

    [HttpPost("general")]
    // Updates data through save general settings and keeps the state consistent.
    public IActionResult SaveGeneralSettings([FromBody] SaveGeneralSettingsRequest req)
    {
        var authCheck = ValidateAccess(ACCESS_ID_MANAGE_GENERAL, out var userId);
        if (authCheck != null) return authCheck;

        if (!ModelState.IsValid)
        {
            return BadRequest(new { success = false, message = "Validation failed for general settings payload.", errors = ModelState });
        }

        try
        {
            var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
            var ua = Request.Headers.UserAgent.ToString();
            var action = (req.GeneralSettingID.HasValue && req.GeneralSettingID.Value > 0) ? "U" : "I";

            var pList = new[]
            {
                new SqlParameter("@Action", SqlDbType.Char, 1) { Value = action },
                new SqlParameter("@GeneralSettingID", SqlDbType.Int) { Value = (object?)req.GeneralSettingID ?? DBNull.Value },
                new SqlParameter("@TimeZone", SqlDbType.NVarChar, 100) { Value = req.TimeZone },
                new SqlParameter("@CurrencyCode", SqlDbType.VarChar, 10) { Value = req.CurrencyCode },
                new SqlParameter("@CurrencySymbol", SqlDbType.NVarChar, 10) { Value = req.CurrencySymbol },
                new SqlParameter("@LocaleCode", SqlDbType.VarChar, 20) { Value = req.LocaleCode },
                new SqlParameter("@DateFormat", SqlDbType.VarChar, 30) { Value = req.DateFormat },
                new SqlParameter("@TimeFormat", SqlDbType.VarChar, 20) { Value = req.TimeFormat },
                new SqlParameter("@FirstDayOfWeek", SqlDbType.VarChar, 20) { Value = req.FirstDayOfWeek },
                new SqlParameter("@FinancialYearStartMonth", SqlDbType.TinyInt) { Value = req.FinancialYearStartMonth },
                new SqlParameter("@DefaultPageSize", SqlDbType.Int) { Value = req.DefaultPageSize },
                new SqlParameter("@DefaultExportRowLimit", SqlDbType.Int) { Value = req.DefaultExportRowLimit },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = req.IsActive },
                new SqlParameter("@RequestedBy", SqlDbType.VarChar, 100) { Value = userId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50) { Value = ip },
                new SqlParameter("@UserAgent", SqlDbType.NVarChar, 500) { Value = ua }
            };

            var dt = _dba.GetData("[dbo].[InsertOrUpdateGeneralSystemSettings]", pList);
            int settingId = 0;
            string msg = "General settings saved successfully.";
            if (dt.Rows.Count > 0)
            {
                settingId = Convert.ToInt32(dt.Rows[0]["GeneralSettingID"]);
                msg = Convert.ToString(dt.Rows[0]["Message"]) ?? msg;
            }

            return Ok(new { success = true, generalSettingId = settingId, message = msg });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(SaveGeneralSettings));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in SaveGeneralSettings");
            return StatusCode(500, new { success = false, message = "Failed to save general settings." });
        }
    }

    // ========================================================================
    // 4. Security Settings
    // ========================================================================

    // Retrieves password complexity, lockout thresholds, session timeout, and step-up re-authentication policies.
    [HttpGet("security")]
    public IActionResult GetSecuritySettings([FromQuery] int? id)
    {
        var authCheck = ValidateAccess(ACCESS_ID_VIEW_SETTINGS, out _);
        if (authCheck != null) return authCheck;

        try
        {
            var pList = new[]
            {
                new SqlParameter("@SecuritySettingID", SqlDbType.Int) { Value = (object?)id ?? DBNull.Value }
            };

            var dt = _dba.GetData("[dbo].[GetSecuritySettings]", pList);
            if (dt.Rows.Count > 0)
            {
                var dto = MapSecuritySettings(dt.Rows[0]);
                return Ok(new { success = true, data = dto });
            }

            return Ok(new { success = true, data = (SecuritySettingsDTO?)null, message = "No security settings found." });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetSecuritySettings));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in GetSecuritySettings");
            return StatusCode(500, new { success = false, message = "Failed to retrieve security settings." });
        }
    }

    [HttpPost("security")]
    // Updates data through save security settings and keeps the state consistent.
    public IActionResult SaveSecuritySettings([FromBody] SaveSecuritySettingsRequest req)
    {
        var authCheck = ValidateAccess(ACCESS_ID_MANAGE_SECURITY, out var userId);
        if (authCheck != null) return authCheck;

        if (!APIHelper.ValidateRecentAuthentication(HttpContext, 15, out var reauthErr, allowPolicyBypass: false))
        {
            return StatusCode(401, new { success = false, code = "REAUTHENTICATION_REQUIRED", message = reauthErr, reauthRequired = true });
        }

        if (!ModelState.IsValid)
        {
            return BadRequest(new { success = false, message = "Validation failed for security settings payload.", errors = ModelState });
        }

        try
        {
            var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
            var ua = Request.Headers.UserAgent.ToString();
            var action = (req.SecuritySettingID.HasValue && req.SecuritySettingID.Value > 0) ? "U" : "I";

            var pList = new[]
            {
                new SqlParameter("@Action", SqlDbType.Char, 1) { Value = action },
                new SqlParameter("@SecuritySettingID", SqlDbType.Int) { Value = (object?)req.SecuritySettingID ?? DBNull.Value },
                new SqlParameter("@MaximumFailedLoginAttempts", SqlDbType.Int) { Value = req.MaximumFailedLoginAttempts },
                new SqlParameter("@SessionTimeoutMinutes", SqlDbType.Int) { Value = req.SessionTimeoutMinutes },
                new SqlParameter("@PasswordExpiryDays", SqlDbType.Int) { Value = req.PasswordExpiryDays },
                new SqlParameter("@PasswordChangeReminderDays", SqlDbType.Int) { Value = req.PasswordChangeReminderDays },
                new SqlParameter("@MinimumPasswordLength", SqlDbType.Int) { Value = req.MinimumPasswordLength },
                new SqlParameter("@RequireUppercase", SqlDbType.Bit) { Value = req.RequireUppercase },
                new SqlParameter("@RequireLowercase", SqlDbType.Bit) { Value = req.RequireLowercase },
                new SqlParameter("@RequireNumber", SqlDbType.Bit) { Value = req.RequireNumber },
                new SqlParameter("@RequireSpecialCharacter", SqlDbType.Bit) { Value = req.RequireSpecialCharacter },
                new SqlParameter("@PasswordHistoryCount", SqlDbType.Int) { Value = req.PasswordHistoryCount },
                new SqlParameter("@TemporaryLockoutMinutes", SqlDbType.Int) { Value = req.TemporaryLockoutMinutes },
                new SqlParameter("@AllowPermanentLockout", SqlDbType.Bit) { Value = req.AllowPermanentLockout },
                new SqlParameter("@RequireRecentAuthForSensitiveOps", SqlDbType.Bit) { Value = req.RequireRecentAuthForSensitiveOps },
                new SqlParameter("@RecentAuthWindowMinutes", SqlDbType.Int) { Value = req.RecentAuthWindowMinutes },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = req.IsActive },
                new SqlParameter("@RequestedBy", SqlDbType.VarChar, 100) { Value = userId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50) { Value = ip },
                new SqlParameter("@UserAgent", SqlDbType.NVarChar, 500) { Value = ua }
            };

            var dt = _dba.GetData("[dbo].[InsertOrUpdateSecuritySettings]", pList);
            APIHelper.InvalidateSecurityPolicyCache();
            int settingId = 0;
            string msg = "Security settings saved successfully.";
            if (dt.Rows.Count > 0)
            {
                settingId = Convert.ToInt32(dt.Rows[0]["SecuritySettingID"]);
                msg = Convert.ToString(dt.Rows[0]["Message"]) ?? msg;
            }

            return Ok(new { success = true, securitySettingId = settingId, message = msg });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(SaveSecuritySettings));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in SaveSecuritySettings");
            return StatusCode(500, new { success = false, message = "Failed to save security settings." });
        }
    }

    // ========================================================================
    // 5. Notification Settings
    // ========================================================================

    // Retrieves global notification delivery settings from the System Settings module.
    [HttpGet("notifications")]
    public IActionResult GetNotificationSettings([FromQuery] int? id)
    {
        var authCheck = ValidateAccess(ACCESS_ID_VIEW_SETTINGS, out _);
        if (authCheck != null) return authCheck;

        try
        {
            var pList = new[]
            {
                new SqlParameter("@NotificationSettingID", SqlDbType.Int) { Value = (object?)id ?? DBNull.Value }
            };

            var dt = _dba.GetData("[dbo].[GetNotificationSettings]", pList);
            if (dt.Rows.Count > 0)
            {
                var dto = MapNotificationSettings(dt.Rows[0]);
                return Ok(new { success = true, data = dto });
            }

            return Ok(new { success = true, data = (NotificationSettingsDTO?)null, message = "No notification settings found." });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetNotificationSettings));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in GetNotificationSettings");
            return StatusCode(500, new { success = false, message = "Failed to retrieve notification settings." });
        }
    }

    [HttpPost("notifications")]
    // Updates data through save notification settings and keeps the state consistent.
    public IActionResult SaveNotificationSettings([FromBody] SaveNotificationSettingsRequest req)
    {
        var authCheck = ValidateAccess(ACCESS_ID_MANAGE_NOTIFICATIONS, out var userId);
        if (authCheck != null) return authCheck;

        if (!ModelState.IsValid)
        {
            return BadRequest(new { success = false, message = "Validation failed for notification settings payload.", errors = ModelState });
        }

        try
        {
            var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
            var ua = Request.Headers.UserAgent.ToString();
            var action = (req.NotificationSettingID.HasValue && req.NotificationSettingID.Value > 0) ? "U" : "I";

            var pList = new[]
            {
                new SqlParameter("@Action", SqlDbType.Char, 1) { Value = action },
                new SqlParameter("@NotificationSettingID", SqlDbType.Int) { Value = (object?)req.NotificationSettingID ?? DBNull.Value },
                new SqlParameter("@EnableInAppNotifications", SqlDbType.Bit) { Value = req.EnableInAppNotifications },
                new SqlParameter("@EnableEmailNotifications", SqlDbType.Bit) { Value = req.EnableEmailNotifications },
                new SqlParameter("@LeaveApplicationNotification", SqlDbType.Bit) { Value = req.LeaveApplicationNotification },
                new SqlParameter("@LeaveApprovalReminder", SqlDbType.Bit) { Value = req.LeaveApprovalReminder },
                new SqlParameter("@AttendanceExceptionNotification", SqlDbType.Bit) { Value = req.AttendanceExceptionNotification },
                new SqlParameter("@PayrollCompletionNotification", SqlDbType.Bit) { Value = req.PayrollCompletionNotification },
                new SqlParameter("@EmailSenderName", SqlDbType.NVarChar, 100) { Value = req.EmailSenderName },
                new SqlParameter("@EmailSenderAddress", SqlDbType.NVarChar, 200) { Value = req.EmailSenderAddress },
                new SqlParameter("@ReminderIntervalHours", SqlDbType.Int) { Value = req.ReminderIntervalHours },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = req.IsActive },
                new SqlParameter("@RequestedBy", SqlDbType.VarChar, 100) { Value = userId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50) { Value = ip },
                new SqlParameter("@UserAgent", SqlDbType.NVarChar, 500) { Value = ua }
            };

            var dt = _dba.GetData("[dbo].[InsertOrUpdateNotificationSettings]", pList);
            int settingId = 0;
            string msg = "Notification settings saved successfully.";
            if (dt.Rows.Count > 0)
            {
                settingId = Convert.ToInt32(dt.Rows[0]["NotificationSettingID"]);
                msg = Convert.ToString(dt.Rows[0]["Message"]) ?? msg;
            }

            return Ok(new { success = true, notificationSettingId = settingId, message = msg });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(SaveNotificationSettings));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in SaveNotificationSettings");
            return StatusCode(500, new { success = false, message = "Failed to save notification settings." });
        }
    }

    // ========================================================================
    // 6. Integrations & Health-Check
    // ========================================================================

    // Lists configured external and local integrations (such as biometric attendance table, CBSL holiday sync, and mail service).
    [HttpGet("integrations")]
    public IActionResult GetIntegrations([FromQuery] string? code)
    {
        var authCheck = ValidateAccess(ACCESS_ID_VIEW_SETTINGS, out _);
        if (authCheck != null) return authCheck;

        try
        {
            var pList = new[]
            {
                new SqlParameter("@IntegrationCode", SqlDbType.VarChar, 50) { Value = (object?)code ?? DBNull.Value }
            };

            var dt = _dba.GetData("[dbo].[GetIntegrationSettings]", pList);
            var list = new List<IntegrationSettingDTO>();
            foreach (DataRow row in dt.Rows)
            {
                list.Add(new IntegrationSettingDTO
                {
                    IntegrationSettingID = Convert.ToInt32(row["IntegrationSettingID"]),
                    IntegrationCode = Convert.ToString(row["IntegrationCode"]) ?? string.Empty,
                    IntegrationName = Convert.ToString(row["IntegrationName"]) ?? string.Empty,
                    IntegrationType = Convert.ToString(row["IntegrationType"]) ?? string.Empty,
                    IsEnabled = Convert.ToBoolean(row["IsEnabled"]),
                    EndpointUrl = row["EndpointUrl"] == DBNull.Value ? null : Convert.ToString(row["EndpointUrl"]),
                    SynchronizationIntervalMinutes = Convert.ToInt32(row["SynchronizationIntervalMinutes"]),
                    LastSuccessfulSyncDate = row["LastSuccessfulSyncDate"] == DBNull.Value ? null : Convert.ToDateTime(row["LastSuccessfulSyncDate"]),
                    LastFailedSyncDate = row["LastFailedSyncDate"] == DBNull.Value ? null : Convert.ToDateTime(row["LastFailedSyncDate"]),
                    LastFailureSummary = row["LastFailureSummary"] == DBNull.Value ? null : Convert.ToString(row["LastFailureSummary"]),
                    ConfigurationStatus = Convert.ToString(row["ConfigurationStatus"]) ?? "CONFIGURED",
                    IsActive = Convert.ToBoolean(row["IsActive"]),
                    UpdatedDate = row["UpdatedDate"] == DBNull.Value ? null : Convert.ToDateTime(row["UpdatedDate"]),
                    UpdatedBy = APIHelper.ResolveActorDisplayName(row["UpdatedBy"] == DBNull.Value ? null : Convert.ToString(row["UpdatedBy"]))
                });
            }

            return Ok(new { success = true, data = list });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetIntegrations));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in GetIntegrations");
            return StatusCode(500, new { success = false, message = "Failed to retrieve integrations." });
        }
    }

    [HttpPost("integrations")]
    // Updates data through save integration and keeps the state consistent.
    public IActionResult SaveIntegration([FromBody] SaveIntegrationSettingRequest req)
    {
        var authCheck = ValidateAccess(ACCESS_ID_MANAGE_INTEGRATIONS, out var userId);
        if (authCheck != null) return authCheck;

        if (!ModelState.IsValid)
        {
            return BadRequest(new { success = false, message = "Validation failed for integration payload.", errors = ModelState });
        }

        try
        {
            var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
            var ua = Request.Headers.UserAgent.ToString();

            var pList = new[]
            {
                new SqlParameter("@IntegrationCode", SqlDbType.VarChar, 50) { Value = req.IntegrationCode },
                new SqlParameter("@IntegrationName", SqlDbType.NVarChar, 100) { Value = (object?)req.IntegrationName ?? DBNull.Value },
                new SqlParameter("@IsEnabled", SqlDbType.Bit) { Value = req.IsEnabled },
                new SqlParameter("@EndpointUrl", SqlDbType.NVarChar, 500) { Value = (object?)req.EndpointUrl ?? DBNull.Value },
                new SqlParameter("@SynchronizationIntervalMinutes", SqlDbType.Int) { Value = req.SynchronizationIntervalMinutes },
                new SqlParameter("@ConfigurationStatus", SqlDbType.VarChar, 50) { Value = (object?)req.ConfigurationStatus ?? "CONFIGURED" },
                new SqlParameter("@RequestedBy", SqlDbType.VarChar, 100) { Value = userId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50) { Value = ip },
                new SqlParameter("@UserAgent", SqlDbType.NVarChar, 500) { Value = ua }
            };

            var dt = _dba.GetData("[dbo].[InsertOrUpdateIntegrationSettings]", pList);
            string msg = "Integration settings updated successfully.";
            if (dt.Rows.Count > 0)
            {
                msg = Convert.ToString(dt.Rows[0]["Message"]) ?? msg;
            }

            return Ok(new { success = true, integrationCode = req.IntegrationCode, message = msg });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(SaveIntegration));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in SaveIntegration");
            return StatusCode(500, new { success = false, message = "Failed to update integration settings." });
        }
    }

    [HttpPost("integrations/{code}/health-check")]
    // Handles the integration health check workflow.
    public IActionResult RunIntegrationHealthCheck(string code)
    {
        var authCheck = ValidateAccess(ACCESS_ID_RUN_HEALTH_CHECK, out _);
        if (authCheck != null) return authCheck;

        if (string.IsNullOrWhiteSpace(code))
        {
            return BadRequest(new { success = false, message = "Integration code is required." });
        }

        try
        {
            var checkDt = _dba.GetDataByQuery("SELECT [IntegrationType], [IsEnabled], [EndpointUrl] FROM [dbo].[GP_IntegrationSettings] WHERE [IntegrationCode] = @Code;", new[]
            {
                new SqlParameter("@Code", SqlDbType.VarChar, 50) { Value = code }
            });

            if (checkDt.Rows.Count == 0)
            {
                return NotFound(new { success = false, message = $"Integration code '{code}' not found." });
            }

            string integrationType = checkDt.Rows[0]["IntegrationType"] == DBNull.Value ? string.Empty : Convert.ToString(checkDt.Rows[0]["IntegrationType"]) ?? string.Empty;
            bool isEnabled = Convert.ToBoolean(checkDt.Rows[0]["IsEnabled"]);
            string? url = checkDt.Rows[0]["EndpointUrl"] == DBNull.Value ? null : Convert.ToString(checkDt.Rows[0]["EndpointUrl"])?.Trim();
            bool isLocalTable = string.Equals(integrationType, "LOCAL_DB_TABLE", StringComparison.OrdinalIgnoreCase)
                || string.Equals(code.Trim(), "BIOMETRIC_ATTENDANCE", StringComparison.OrdinalIgnoreCase);

            bool isSuccess = true;
            string? failureMessage = null;
            string successMessage = "Integration health check succeeded. Endpoint is responsive.";

            if (!isEnabled)
            {
                isSuccess = false;
                failureMessage = "Integration is disabled in configuration.";
            }
            else if (string.IsNullOrWhiteSpace(url))
            {
                isSuccess = false;
                failureMessage = isLocalTable
                    ? "Local biometric table name is not configured."
                    : "Integration endpoint URL is not configured.";
            }
            else if (isLocalTable)
            {
                // Validate 1-, 2-, or 3-part SQL identifier (e.g. dbo.GP_BiometricLogs or OtherDb.dbo.Logs)
                var parts = url.Split('.');
                bool validIdentifier = parts.Length >= 1 && parts.Length <= 3 && parts.All(p =>
                {
                    var trimmed = p.Trim();
                    if (trimmed.StartsWith("[") && trimmed.EndsWith("]") && trimmed.Length >= 3)
                        trimmed = trimmed.Substring(1, trimmed.Length - 2);
                    return System.Text.RegularExpressions.Regex.IsMatch(trimmed, @"^[A-Za-z_][A-Za-z0-9_]*$");
                });

                if (!validIdentifier)
                {
                    isSuccess = false;
                    failureMessage = $"Invalid local/datacenter SQL table name '{url}'. Use format like dbo.GP_BiometricLogs.";
                }
                else
                {
                    var normalizedTable = string.Join(".", parts.Select(p =>
                    {
                        var trimmed = p.Trim();
                        if (trimmed.StartsWith("[") && trimmed.EndsWith("]"))
                            trimmed = trimmed.Substring(1, trimmed.Length - 2);
                        return $"[{trimmed}]";
                    }));

                    var objDt = _dba.GetDataByQuery("SELECT OBJECT_ID(@TableName, 'U') AS [ObjId];", new[]
                    {
                        new SqlParameter("@TableName", SqlDbType.NVarChar, 300) { Value = normalizedTable }
                    });

                    if (objDt.Rows.Count == 0 || objDt.Rows[0]["ObjId"] == DBNull.Value)
                    {
                        isSuccess = false;
                        failureMessage = $"Local biometric table '{url}' was not found or is not accessible.";
                    }
                    else
                    {
                        var countDt = _dba.GetDataByQuery($"SELECT COUNT_BIG(1) AS [RowCount] FROM {normalizedTable};");
                        long rowCount = countDt.Rows.Count > 0 && countDt.Rows[0]["RowCount"] != DBNull.Value
                            ? Convert.ToInt64(countDt.Rows[0]["RowCount"])
                            : 0;
                        successMessage = $"Local biometric table '{url}' is accessible ({rowCount:N0} records).";
                    }
                }
            }

            var updateParams = new[]
            {
                new SqlParameter("@IntegrationCode", SqlDbType.VarChar, 50) { Value = code },
                new SqlParameter("@IsSuccess", SqlDbType.Bit) { Value = isSuccess },
                new SqlParameter("@FailureSummary", SqlDbType.NVarChar, 1000) { Value = (object?)failureMessage ?? DBNull.Value },
                new SqlParameter("@SyncDate", SqlDbType.DateTime2) { Value = DateTime.UtcNow }
            };

            _dba.GetData("[dbo].[UpdateIntegrationSyncStatus]", updateParams);

            return Ok(new
            {
                success = true,
                integrationCode = code,
                isHealthy = isSuccess,
                status = isSuccess ? "HEALTHY" : "ERROR",
                message = isSuccess ? successMessage : failureMessage
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(RunIntegrationHealthCheck));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in RunIntegrationHealthCheck");
            return StatusCode(500, new { success = false, message = "Failed to run integration health check." });
        }
    }

    // ========================================================================
    // 7. Document Policies
    // ========================================================================

    // Retrieves document upload policies (allowed file extensions, max file size, and retention rules).
    [HttpGet("documents")]
    public IActionResult GetDocumentPolicies([FromQuery] int? id)
    {
        var authCheck = ValidateAccess(ACCESS_ID_VIEW_SETTINGS, out _);
        if (authCheck != null) return authCheck;

        try
        {
            var pList = new[]
            {
                new SqlParameter("@DocumentPolicyID", SqlDbType.Int) { Value = (object?)id ?? DBNull.Value }
            };

            var dt = _dba.GetData("[dbo].[GetDocumentPolicySettings]", pList);
            if (dt.Rows.Count > 0)
            {
                var dto = MapDocumentPolicies(dt.Rows[0]);
                return Ok(new { success = true, data = dto });
            }

            return Ok(new { success = true, data = (DocumentPolicySettingsDTO?)null, message = "No document policies found." });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetDocumentPolicies));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in GetDocumentPolicies");
            return StatusCode(500, new { success = false, message = "Failed to retrieve document policies." });
        }
    }

    [HttpPost("documents")]
    // Updates data through save document policies and keeps the state consistent.
    public IActionResult SaveDocumentPolicies([FromBody] SaveDocumentPolicyRequest req)
    {
        var authCheck = ValidateAccess(ACCESS_ID_MANAGE_DOCUMENTS, out var userId);
        if (authCheck != null) return authCheck;

        if (!ModelState.IsValid)
        {
            return BadRequest(new { success = false, message = "Validation failed for document policy payload.", errors = ModelState });
        }

        try
        {
            var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
            var ua = Request.Headers.UserAgent.ToString();
            var action = (req.DocumentPolicyID.HasValue && req.DocumentPolicyID.Value > 0) ? "U" : "I";

            var pList = new[]
            {
                new SqlParameter("@Action", SqlDbType.Char, 1) { Value = action },
                new SqlParameter("@DocumentPolicyID", SqlDbType.Int) { Value = (object?)req.DocumentPolicyID ?? DBNull.Value },
                new SqlParameter("@MaximumUploadSizeMB", SqlDbType.Int) { Value = req.MaximumUploadSizeMB },
                new SqlParameter("@AllowedLeaveDocumentExtensions", SqlDbType.VarChar, 200) { Value = req.AllowedLeaveDocumentExtensions },
                new SqlParameter("@AllowedAttendanceDocumentExtensions", SqlDbType.VarChar, 200) { Value = req.AllowedAttendanceDocumentExtensions },
                new SqlParameter("@DocumentRetentionDays", SqlDbType.Int) { Value = req.DocumentRetentionDays },
                new SqlParameter("@ReportMaximumExportRows", SqlDbType.Int) { Value = req.ReportMaximumExportRows },
                new SqlParameter("@StorageProvider", SqlDbType.VarChar, 50) { Value = req.StorageProvider },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = req.IsActive },
                new SqlParameter("@RequestedBy", SqlDbType.VarChar, 100) { Value = userId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50) { Value = ip },
                new SqlParameter("@UserAgent", SqlDbType.NVarChar, 500) { Value = ua }
            };

            var dt = _dba.GetData("[dbo].[InsertOrUpdateDocumentPolicySettings]", pList);
            int policyId = 0;
            string msg = "Document policies saved successfully.";
            if (dt.Rows.Count > 0)
            {
                policyId = Convert.ToInt32(dt.Rows[0]["DocumentPolicyID"]);
                msg = Convert.ToString(dt.Rows[0]["Message"]) ?? msg;
            }

            return Ok(new { success = true, documentPolicyId = policyId, message = msg });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(SaveDocumentPolicies));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in SaveDocumentPolicies");
            return StatusCode(500, new { success = false, message = "Failed to save document policies." });
        }
    }

    // ========================================================================
    // 8. Number Sequences
    // ========================================================================

    // Lists auto-numbering sequence rules for generated codes (such as employee numbers, leave requests, and payroll batches).
    [HttpGet("sequences")]
    public IActionResult GetNumberSequences([FromQuery] string? code)
    {
        var authCheck = ValidateAccess(ACCESS_ID_VIEW_SETTINGS, out _);
        if (authCheck != null) return authCheck;

        try
        {
            var pList = new[]
            {
                new SqlParameter("@SequenceCode", SqlDbType.VarChar, 50) { Value = (object?)code ?? DBNull.Value }
            };

            var dt = _dba.GetData("[dbo].[GetNumberSequenceList]", pList);
            var list = new List<NumberSequenceDTO>();
            foreach (DataRow row in dt.Rows)
            {
                list.Add(new NumberSequenceDTO
                {
                    SequenceID = Convert.ToInt32(row["SequenceID"]),
                    SequenceCode = Convert.ToString(row["SequenceCode"]) ?? string.Empty,
                    SequenceName = Convert.ToString(row["SequenceName"]) ?? string.Empty,
                    PrefixFormat = Convert.ToString(row["PrefixFormat"]) ?? string.Empty,
                    CurrentNumber = Convert.ToInt64(row["CurrentNumber"]),
                    NumberPadding = Convert.ToInt32(row["NumberPadding"]),
                    ResetFrequency = Convert.ToString(row["ResetFrequency"]) ?? "NEVER",
                    LastResetYear = row["LastResetYear"] == DBNull.Value ? null : Convert.ToInt32(row["LastResetYear"]),
                    LastResetMonth = row["LastResetMonth"] == DBNull.Value ? null : Convert.ToInt32(row["LastResetMonth"]),
                    IsActive = Convert.ToBoolean(row["IsActive"]),
                    UpdatedDate = row["UpdatedDate"] == DBNull.Value ? null : Convert.ToDateTime(row["UpdatedDate"]),
                    UpdatedBy = APIHelper.ResolveActorDisplayName(row["UpdatedBy"] == DBNull.Value ? null : Convert.ToString(row["UpdatedBy"]))
                });
            }

            return Ok(new { success = true, data = list });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetNumberSequences));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in GetNumberSequences");
            return StatusCode(500, new { success = false, message = "Failed to retrieve number sequences." });
        }
    }

    [HttpGet("sequences/{code}/preview")]
    // Performs preview next number for this feature.
    public IActionResult PreviewNextNumber(string code)
    {
        var authCheck = ValidateAccess(ACCESS_ID_VIEW_SETTINGS, out _);
        if (authCheck != null) return authCheck;

        if (string.IsNullOrWhiteSpace(code))
        {
            return BadRequest(new { success = false, message = "Sequence code is required." });
        }

        try
        {
            var pList = new[]
            {
                new SqlParameter("@SequenceCode", SqlDbType.VarChar, 50) { Value = code },
                new SqlParameter("@PreviewOnly", SqlDbType.Bit) { Value = true }
            };

            var dt = _dba.GetData("[dbo].[GetNextNumberSequence]", pList);
            if (dt.Rows.Count > 0)
            {
                var row = dt.Rows[0];
                var dto = new NumberSequencePreviewDTO
                {
                    SequenceCode = Convert.ToString(row["SequenceCode"]) ?? code,
                    GeneratedNumber = Convert.ToString(row["GeneratedNumber"]) ?? string.Empty,
                    NextValue = Convert.ToInt64(row["NextValue"]),
                    IsPreview = Convert.ToBoolean(row["IsPreview"])
                };
                return Ok(new { success = true, data = dto });
            }

            return NotFound(new { success = false, message = $"Sequence '{code}' not found." });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(PreviewNextNumber));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in PreviewNextNumber");
            return StatusCode(500, new { success = false, message = "Failed to preview number sequence." });
        }
    }

    [HttpPost("sequences")]
    // Updates data through save number sequence and keeps the state consistent.
    public IActionResult SaveNumberSequence([FromBody] SaveNumberSequenceRequest req)
    {
        var authCheck = ValidateAccess(ACCESS_ID_MANAGE_SEQUENCES, out var userId);
        if (authCheck != null) return authCheck;

        if (!ModelState.IsValid)
        {
            return BadRequest(new { success = false, message = "Validation failed for number sequence payload.", errors = ModelState });
        }

        try
        {
            var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
            var ua = Request.Headers.UserAgent.ToString();
            var action = (req.SequenceID.HasValue && req.SequenceID.Value > 0) ? "U" : "I";

            var pList = new[]
            {
                new SqlParameter("@Action", SqlDbType.Char, 1) { Value = action },
                new SqlParameter("@SequenceID", SqlDbType.Int) { Value = (object?)req.SequenceID ?? DBNull.Value },
                new SqlParameter("@SequenceCode", SqlDbType.VarChar, 50) { Value = req.SequenceCode },
                new SqlParameter("@SequenceName", SqlDbType.NVarChar, 100) { Value = req.SequenceName },
                new SqlParameter("@PrefixFormat", SqlDbType.VarChar, 50) { Value = req.PrefixFormat },
                new SqlParameter("@CurrentNumber", SqlDbType.BigInt) { Value = req.CurrentNumber },
                new SqlParameter("@NumberPadding", SqlDbType.Int) { Value = req.NumberPadding },
                new SqlParameter("@ResetFrequency", SqlDbType.VarChar, 20) { Value = req.ResetFrequency },
                new SqlParameter("@IsActive", SqlDbType.Bit) { Value = req.IsActive },
                new SqlParameter("@RequestedBy", SqlDbType.VarChar, 100) { Value = userId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50) { Value = ip },
                new SqlParameter("@UserAgent", SqlDbType.NVarChar, 500) { Value = ua }
            };

            var dt = _dba.GetData("[dbo].[InsertOrUpdateNumberSequence]", pList);
            int seqId = 0;
            string msg = "Number sequence saved successfully.";
            if (dt.Rows.Count > 0)
            {
                seqId = Convert.ToInt32(dt.Rows[0]["SequenceID"]);
                msg = Convert.ToString(dt.Rows[0]["Message"]) ?? msg;
            }

            return Ok(new { success = true, sequenceId = seqId, message = msg });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(SaveNumberSequence));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in SaveNumberSequence");
            return StatusCode(500, new { success = false, message = "Failed to save number sequence." });
        }
    }

    // ========================================================================
    // 9. Audit History
    // ========================================================================

    // Returns paginated configuration change history for System Settings, optionally filtered by section or actor.
    [HttpGet("audit")]
    public IActionResult GetAuditHistory(
        [FromQuery] string? section,
        [FromQuery] string? search,
        [FromQuery] DateTime? fromDate,
        [FromQuery] DateTime? toDate,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var authCheck = ValidateAccess(ACCESS_ID_VIEW_AUDIT, out _);
        if (authCheck != null) return authCheck;

        try
        {
            var pList = new[]
            {
                new SqlParameter("@SettingSection", SqlDbType.VarChar, 50) { Value = (object?)section ?? DBNull.Value },
                new SqlParameter("@SearchTerm", SqlDbType.NVarChar, 100) { Value = (object?)search ?? DBNull.Value },
                new SqlParameter("@FromDate", SqlDbType.DateTime2) { Value = (object?)fromDate ?? DBNull.Value },
                new SqlParameter("@ToDate", SqlDbType.DateTime2) { Value = (object?)toDate ?? DBNull.Value },
                new SqlParameter("@PageNumber", SqlDbType.Int) { Value = page },
                new SqlParameter("@PageSize", SqlDbType.Int) { Value = pageSize }
            };

            var dt = _dba.GetData("[dbo].[GetSystemSettingsAuditHistory]", pList);
            var response = new SettingsAuditHistoryResponse();
            var actorMap = APIHelper.ResolveActorDisplayNames(
                dt.Rows.Cast<DataRow>().Select(r => r["ChangedBy"] == DBNull.Value ? null : Convert.ToString(r["ChangedBy"]))
            );

            foreach (DataRow row in dt.Rows)
            {
                if (response.TotalCount == 0 && row["TotalCount"] != DBNull.Value)
                {
                    response.TotalCount = Convert.ToInt32(row["TotalCount"]);
                }

                var rawChangedBy = row["ChangedBy"] == DBNull.Value ? null : Convert.ToString(row["ChangedBy"]);
                response.Items.Add(new SettingsAuditRecordDTO
                {
                    SettingAuditID = Convert.ToInt64(row["SettingAuditID"]),
                    SettingSection = Convert.ToString(row["SettingSection"]) ?? string.Empty,
                    SettingRecordID = row["SettingRecordID"] == DBNull.Value ? null : Convert.ToInt32(row["SettingRecordID"]),
                    ActionType = Convert.ToString(row["ActionType"]) ?? string.Empty,
                    NewValues = row["NewValues"] == DBNull.Value ? null : Convert.ToString(row["NewValues"]),
                    ChangedColumns = row["ChangedColumns"] == DBNull.Value ? null : Convert.ToString(row["ChangedColumns"]),
                    ChangedBy = APIHelper.ResolveActorDisplayName(rawChangedBy, actorMap) ?? "System",
                    ChangedDate = Convert.ToDateTime(row["ChangedDate"]),
                    IPAddress = row["IPAddress"] == DBNull.Value ? null : Convert.ToString(row["IPAddress"]),
                    UserAgent = row["UserAgent"] == DBNull.Value ? null : Convert.ToString(row["UserAgent"])
                });
            }

            return Ok(new { success = true, data = response });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetAuditHistory));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in GetAuditHistory");
            return StatusCode(500, new { success = false, message = "Failed to retrieve settings audit history." });
        }
    }

    // ========================================================================
    // Helpers
    // ========================================================================

    private static CompanySettingsDTO MapCompanySettings(DataRow row)
    {
        return new CompanySettingsDTO
        {
            CompanySettingID = Convert.ToInt32(row["CompanySettingID"]),
            CompanyCode = Convert.ToString(row["CompanyCode"]) ?? string.Empty,
            CompanyName = Convert.ToString(row["CompanyName"]) ?? string.Empty,
            RegistrationNumber = row["RegistrationNumber"] == DBNull.Value ? null : Convert.ToString(row["RegistrationNumber"]),
            TaxIdentificationNumber = row["TaxIdentificationNumber"] == DBNull.Value ? null : Convert.ToString(row["TaxIdentificationNumber"]),
            AddressLine1 = row["AddressLine1"] == DBNull.Value ? null : Convert.ToString(row["AddressLine1"]),
            AddressLine2 = row["AddressLine2"] == DBNull.Value ? null : Convert.ToString(row["AddressLine2"]),
            City = row["City"] == DBNull.Value ? null : Convert.ToString(row["City"]),
            District = row["District"] == DBNull.Value ? null : Convert.ToString(row["District"]),
            Country = row["Country"] == DBNull.Value ? null : Convert.ToString(row["Country"]),
            PostalCode = row["PostalCode"] == DBNull.Value ? null : Convert.ToString(row["PostalCode"]),
            Phone = row["Phone"] == DBNull.Value ? null : Convert.ToString(row["Phone"]),
            Email = row["Email"] == DBNull.Value ? null : Convert.ToString(row["Email"]),
            Website = row["Website"] == DBNull.Value ? null : Convert.ToString(row["Website"]),
            LogoPath = row["LogoPath"] == DBNull.Value ? null : Convert.ToString(row["LogoPath"]),
            ReportFooterText = row["ReportFooterText"] == DBNull.Value ? null : Convert.ToString(row["ReportFooterText"]),
            PayslipFooterText = row["PayslipFooterText"] == DBNull.Value ? null : Convert.ToString(row["PayslipFooterText"]),
            CurrencyCode = Convert.ToString(row["CurrencyCode"]) ?? "LKR",
            CurrencySymbol = Convert.ToString(row["CurrencySymbol"]) ?? "Rs.",
            IsActive = Convert.ToBoolean(row["IsActive"]),
            UpdatedDate = row["UpdatedDate"] == DBNull.Value ? null : Convert.ToDateTime(row["UpdatedDate"]),
            UpdatedBy = APIHelper.ResolveActorDisplayName(row["UpdatedBy"] == DBNull.Value ? null : Convert.ToString(row["UpdatedBy"]))
        };
    }

    // Converts data through map general settings into the expected format.
    private static GeneralSystemSettingsDTO MapGeneralSettings(DataRow row)
    {
        return new GeneralSystemSettingsDTO
        {
            GeneralSettingID = Convert.ToInt32(row["GeneralSettingID"]),
            TimeZone = Convert.ToString(row["TimeZone"]) ?? "Asia/Colombo",
            CurrencyCode = Convert.ToString(row["CurrencyCode"]) ?? "LKR",
            CurrencySymbol = Convert.ToString(row["CurrencySymbol"]) ?? "Rs.",
            LocaleCode = Convert.ToString(row["LocaleCode"]) ?? "en-LK",
            DateFormat = Convert.ToString(row["DateFormat"]) ?? "dd-MMM-yyyy",
            TimeFormat = Convert.ToString(row["TimeFormat"]) ?? "HH:mm",
            FirstDayOfWeek = Convert.ToString(row["FirstDayOfWeek"]) ?? "MONDAY",
            FinancialYearStartMonth = Convert.ToByte(row["FinancialYearStartMonth"]),
            DefaultPageSize = Convert.ToInt32(row["DefaultPageSize"]),
            DefaultExportRowLimit = Convert.ToInt32(row["DefaultExportRowLimit"]),
            IsActive = Convert.ToBoolean(row["IsActive"]),
            UpdatedDate = row["UpdatedDate"] == DBNull.Value ? null : Convert.ToDateTime(row["UpdatedDate"]),
            UpdatedBy = APIHelper.ResolveActorDisplayName(row["UpdatedBy"] == DBNull.Value ? null : Convert.ToString(row["UpdatedBy"]))
        };
    }

    // Converts data through map security settings into the expected format.
    private static SecuritySettingsDTO MapSecuritySettings(DataRow row)
    {
        return new SecuritySettingsDTO
        {
            SecuritySettingID = Convert.ToInt32(row["SecuritySettingID"]),
            MaximumFailedLoginAttempts = Convert.ToInt32(row["MaximumFailedLoginAttempts"]),
            SessionTimeoutMinutes = Convert.ToInt32(row["SessionTimeoutMinutes"]),
            PasswordExpiryDays = Convert.ToInt32(row["PasswordExpiryDays"]),
            PasswordChangeReminderDays = Convert.ToInt32(row["PasswordChangeReminderDays"]),
            MinimumPasswordLength = Convert.ToInt32(row["MinimumPasswordLength"]),
            RequireUppercase = Convert.ToBoolean(row["RequireUppercase"]),
            RequireLowercase = Convert.ToBoolean(row["RequireLowercase"]),
            RequireNumber = Convert.ToBoolean(row["RequireNumber"]),
            RequireSpecialCharacter = Convert.ToBoolean(row["RequireSpecialCharacter"]),
            PasswordHistoryCount = Convert.ToInt32(row["PasswordHistoryCount"]),
            TemporaryLockoutMinutes = Convert.ToInt32(row["TemporaryLockoutMinutes"]),
            AllowPermanentLockout = Convert.ToBoolean(row["AllowPermanentLockout"]),
            RequireRecentAuthForSensitiveOps = row.Table.Columns.Contains("RequireRecentAuthForSensitiveOps") && row["RequireRecentAuthForSensitiveOps"] != DBNull.Value
                ? Convert.ToBoolean(row["RequireRecentAuthForSensitiveOps"])
                : true,
            RecentAuthWindowMinutes = row.Table.Columns.Contains("RecentAuthWindowMinutes") && row["RecentAuthWindowMinutes"] != DBNull.Value
                ? Convert.ToInt32(row["RecentAuthWindowMinutes"])
                : 15,
            IsActive = Convert.ToBoolean(row["IsActive"]),
            UpdatedDate = row["UpdatedDate"] == DBNull.Value ? null : Convert.ToDateTime(row["UpdatedDate"]),
            UpdatedBy = APIHelper.ResolveActorDisplayName(row["UpdatedBy"] == DBNull.Value ? null : Convert.ToString(row["UpdatedBy"]))
        };
    }

    // Converts data through map notification settings into the expected format.
    private static NotificationSettingsDTO MapNotificationSettings(DataRow row)
    {
        return new NotificationSettingsDTO
        {
            NotificationSettingID = Convert.ToInt32(row["NotificationSettingID"]),
            EnableInAppNotifications = Convert.ToBoolean(row["EnableInAppNotifications"]),
            EnableEmailNotifications = Convert.ToBoolean(row["EnableEmailNotifications"]),
            LeaveApplicationNotification = Convert.ToBoolean(row["LeaveApplicationNotification"]),
            LeaveApprovalReminder = Convert.ToBoolean(row["LeaveApprovalReminder"]),
            AttendanceExceptionNotification = Convert.ToBoolean(row["AttendanceExceptionNotification"]),
            PayrollCompletionNotification = Convert.ToBoolean(row["PayrollCompletionNotification"]),
            EmailSenderName = Convert.ToString(row["EmailSenderName"]) ?? "SE HR System",
            EmailSenderAddress = Convert.ToString(row["EmailSenderAddress"]) ?? "noreply@seproject.local",
            ReminderIntervalHours = Convert.ToInt32(row["ReminderIntervalHours"]),
            IsActive = Convert.ToBoolean(row["IsActive"]),
            UpdatedDate = row["UpdatedDate"] == DBNull.Value ? null : Convert.ToDateTime(row["UpdatedDate"]),
            UpdatedBy = APIHelper.ResolveActorDisplayName(row["UpdatedBy"] == DBNull.Value ? null : Convert.ToString(row["UpdatedBy"]))
        };
    }

    // Converts data through map document policies into the expected format.
    private static DocumentPolicySettingsDTO MapDocumentPolicies(DataRow row)
    {
        return new DocumentPolicySettingsDTO
        {
            DocumentPolicyID = Convert.ToInt32(row["DocumentPolicyID"]),
            MaximumUploadSizeMB = Convert.ToInt32(row["MaximumUploadSizeMB"]),
            AllowedLeaveDocumentExtensions = Convert.ToString(row["AllowedLeaveDocumentExtensions"]) ?? string.Empty,
            AllowedAttendanceDocumentExtensions = Convert.ToString(row["AllowedAttendanceDocumentExtensions"]) ?? string.Empty,
            DocumentRetentionDays = Convert.ToInt32(row["DocumentRetentionDays"]),
            ReportMaximumExportRows = Convert.ToInt32(row["ReportMaximumExportRows"]),
            StorageProvider = Convert.ToString(row["StorageProvider"]) ?? "LOCAL_SECURE",
            IsActive = Convert.ToBoolean(row["IsActive"]),
            UpdatedDate = row["UpdatedDate"] == DBNull.Value ? null : Convert.ToDateTime(row["UpdatedDate"]),
            UpdatedBy = APIHelper.ResolveActorDisplayName(row["UpdatedBy"] == DBNull.Value ? null : Convert.ToString(row["UpdatedBy"]))
        };
    }
}

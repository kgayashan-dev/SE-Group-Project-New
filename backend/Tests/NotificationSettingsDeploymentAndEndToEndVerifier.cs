using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Threading.Tasks;
using backend.Controllers;
using backend.HelperClasses;
using backend.Model;
using backend.Services.Audit;
using backend.Services.Notification;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace backend.Tests;

public static class NotificationSettingsDeploymentAndEndToEndVerifier
{
    private static int _passCount;
    private static int _failCount;
    private static readonly List<string> _failures = new();

    public static async Task<int> RunAsync(IConfiguration configuration, string connectionString)
    {
        _passCount = 0;
        _failCount = 0;
        _failures.Clear();

        Console.WriteLine("==================================================================");
        Console.WriteLine("Notification Settings Administration Verification Suite (28 Scenarios)");
        Console.WriteLine("==================================================================");

        var dba = new DBAccess(configuration);
        var httpContextAccessor = new HttpContextAccessor();
        var auditService = new AuditTrailService(configuration, httpContextAccessor, NullLogger<AuditTrailService>.Instance);
        var renderer = new NotificationTemplateRenderer();
        var resolver = new NotificationRecipientResolver(configuration, NullLogger<NotificationRecipientResolver>.Instance);
        var policyService = new NotificationPolicyService(configuration, NullLogger<NotificationPolicyService>.Instance);
        var notificationService = new NotificationService(
            configuration,
            resolver,
            renderer,
            policyService,
            null,
            auditService,
            NullLogger<NotificationService>.Instance);

        var apiHelper = new APIHelper(dba);
        APIHelper.SetTestingMode(true);

        var adminController = new NotificationAdminController(
            configuration,
            apiHelper,
            httpContextAccessor,
            auditService,
            renderer,
            notificationService,
            NullLogger<NotificationAdminController>.Instance);

        // Deploy Reconciliation, Outbox Stored Procedures & Admin Stored Procedures
        await DeploySqlFileAsync(connectionString, "Notification_Settings_Reconciliation.sql");
        await DeploySqlFileAsync(connectionString, "Notification_StoredProcedures.sql");
        await DeploySqlFileAsync(connectionString, "Notification_Admin_StoredProcedures.sql");

        using (var con = new SqlConnection(connectionString))
        {
            await con.OpenAsync();

            // S1: SchemaReconciliation_ColumnsPresent
            await RunTestAsync("S01: SchemaReconciliation_ColumnsPresent", async () =>
            {
                var cols = new[] {
                    "EnableRealTimeNotifications", "EnableRetry", "MaxRetryAttempts",
                    "RetryDelaySeconds", "RetentionDays", "EnableQuietHours", "QuietHoursStart", "QuietHoursEnd"
                };
                foreach (var col in cols)
                {
                    using var cmd = new SqlCommand(
                        "SELECT COUNT(*) FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[GP_NotificationSettings]') AND name = @Col;", con);
                    cmd.Parameters.AddWithValue("@Col", col);
                    int count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    if (count != 1) throw new Exception($"Column '{col}' not found on dbo.GP_NotificationSettings.");
                }
            });

            // S2: SchemaReconciliation_Idempotent
            await RunTestAsync("S02: SchemaReconciliation_Idempotent", async () =>
            {
                await DeploySqlFileAsync(connectionString, "Notification_Settings_Reconciliation.sql");
            });

            // S3: StoredProcedures_Deployment
            await RunTestAsync("S03: StoredProcedures_Deployment", async () =>
            {
                var procs = new[] {
                    "usp_GetAdminNotificationSettings", "usp_UpdateAdminNotificationSettings",
                    "usp_GetAdminNotificationTypes", "usp_UpdateNotificationTypeStatus",
                    "usp_UpdateNotificationTypeChannels", "usp_GetNotificationTemplateDetails",
                    "usp_UpdateNotificationTemplate"
                };
                foreach (var p in procs)
                {
                    using var cmd = new SqlCommand("SELECT COUNT(*) FROM sys.procedures WHERE name = @P;", con);
                    cmd.Parameters.AddWithValue("@P", p);
                    int count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    if (count != 1) throw new Exception($"Stored procedure '{p}' does not exist in sys.procedures.");
                }
            });

            // S4: GetSettings_ReturnsLevel1Defaults
            await RunTestAsync("S04: GetSettings_ReturnsLevel1Defaults", async () =>
            {
                using var cmd = new SqlCommand("[dbo].[usp_GetAdminNotificationSettings]", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                using var rdr = await cmd.ExecuteReaderAsync();
                if (!await rdr.ReadAsync()) throw new Exception("usp_GetAdminNotificationSettings returned no rows.");
                bool enableSystem = Convert.ToBoolean(rdr["EnableNotificationSystem"]);
                int maxRetries = Convert.ToInt32(rdr["MaxRetryAttempts"]);
                if (maxRetries < 1 || maxRetries > 10) throw new Exception($"Unexpected default MaxRetryAttempts: {maxRetries}");
            });

            // S5: UpdateSettings_ValidRanges
            await RunTestAsync("S05: UpdateSettings_ValidRanges", async () =>
            {
                using var cmd = new SqlCommand("[dbo].[usp_UpdateAdminNotificationSettings]", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@EnableNotificationSystem", 1);
                cmd.Parameters.AddWithValue("@EnableInAppNotifications", 1);
                cmd.Parameters.AddWithValue("@EnableRealTimeNotifications", 1);
                cmd.Parameters.AddWithValue("@EnableEmailNotifications", 0);
                cmd.Parameters.AddWithValue("@EnableRetry", 1);
                cmd.Parameters.AddWithValue("@MaxRetryAttempts", 5);
                cmd.Parameters.AddWithValue("@RetryDelaySeconds", 120);
                cmd.Parameters.AddWithValue("@RetentionDays", 60);
                cmd.Parameters.AddWithValue("@EnableQuietHours", 1);
                cmd.Parameters.AddWithValue("@QuietHoursStart", "23:00");
                cmd.Parameters.AddWithValue("@QuietHoursEnd", "07:00");
                cmd.Parameters.AddWithValue("@EmailSenderName", "SE System Verifier");
                cmd.Parameters.AddWithValue("@EmailSenderAddress", "verifier@seproject.local");
                cmd.Parameters.AddWithValue("@ReminderIntervalHours", 12);
                cmd.Parameters.AddWithValue("@RequestedBy", "TestAdmin");
                await cmd.ExecuteNonQueryAsync();

                var current = await policyService.GetAdminSettingsAsync(con);
                if (current.MaxRetryAttempts != 5 || current.RetentionDays != 60 || current.QuietHoursStart != "23:00")
                {
                    throw new Exception("Settings did not reflect updated values.");
                }
            });

            // S6: UpdateSettings_RejectsMaxRetryOutOfRange
            await RunTestAsync("S06: UpdateSettings_RejectsMaxRetryOutOfRange", async () =>
            {
                try
                {
                    using var cmd = new SqlCommand("[dbo].[usp_UpdateAdminNotificationSettings]", con)
                    {
                        CommandType = CommandType.StoredProcedure
                    };
                    cmd.Parameters.AddWithValue("@MaxRetryAttempts", 15);
                    cmd.Parameters.AddWithValue("@RequestedBy", "TestAdmin");
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Expected error 59001 for MaxRetryAttempts=15, but succeeded.");
                }
                catch (SqlException ex) when (ex.Number == 59001)
                {
                    // Expected
                }
            });

            // S7: UpdateSettings_RejectsRetentionDaysOutOfRange
            await RunTestAsync("S07: UpdateSettings_RejectsRetentionDaysOutOfRange", async () =>
            {
                try
                {
                    using var cmd = new SqlCommand("[dbo].[usp_UpdateAdminNotificationSettings]", con)
                    {
                        CommandType = CommandType.StoredProcedure
                    };
                    cmd.Parameters.AddWithValue("@RetentionDays", 500);
                    cmd.Parameters.AddWithValue("@RequestedBy", "TestAdmin");
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Expected error 59002 for RetentionDays=500, but succeeded.");
                }
                catch (SqlException ex) when (ex.Number == 59002)
                {
                    // Expected
                }
            });

            // S8: UpdateSettings_RejectsRetryDelayOutOfRange
            await RunTestAsync("S08: UpdateSettings_RejectsRetryDelayOutOfRange", async () =>
            {
                try
                {
                    using var cmd = new SqlCommand("[dbo].[usp_UpdateAdminNotificationSettings]", con)
                    {
                        CommandType = CommandType.StoredProcedure
                    };
                    cmd.Parameters.AddWithValue("@RetryDelaySeconds", 5);
                    cmd.Parameters.AddWithValue("@RequestedBy", "TestAdmin");
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Expected error 59003 for RetryDelaySeconds=5, but succeeded.");
                }
                catch (SqlException ex) when (ex.Number == 59003)
                {
                    // Expected
                }
            });

            // S9: UpdateSettings_RejectsQuietHoursInvalidFormat
            await RunTestAsync("S09: UpdateSettings_RejectsQuietHoursInvalidFormat", async () =>
            {
                try
                {
                    using var cmd = new SqlCommand("[dbo].[usp_UpdateAdminNotificationSettings]", con)
                    {
                        CommandType = CommandType.StoredProcedure
                    };
                    cmd.Parameters.AddWithValue("@QuietHoursStart", "invalid");
                    cmd.Parameters.AddWithValue("@RequestedBy", "TestAdmin");
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Expected error 59004 for QuietHoursStart='invalid', but succeeded.");
                }
                catch (SqlException ex) when (ex.Number == 59004)
                {
                    // Expected
                }
            });

            // Reset Level 1 settings to standard defaults for subsequent tests
            using (var resetCmd = new SqlCommand("[dbo].[usp_UpdateAdminNotificationSettings]", con) { CommandType = CommandType.StoredProcedure })
            {
                resetCmd.Parameters.AddWithValue("@EnableNotificationSystem", 1);
                resetCmd.Parameters.AddWithValue("@EnableInAppNotifications", 1);
                resetCmd.Parameters.AddWithValue("@EnableRealTimeNotifications", 1);
                resetCmd.Parameters.AddWithValue("@EnableEmailNotifications", 0);
                resetCmd.Parameters.AddWithValue("@EnableRetry", 1);
                resetCmd.Parameters.AddWithValue("@MaxRetryAttempts", 3);
                resetCmd.Parameters.AddWithValue("@RetryDelaySeconds", 60);
                resetCmd.Parameters.AddWithValue("@RetentionDays", 90);
                resetCmd.Parameters.AddWithValue("@EnableQuietHours", 0);
                resetCmd.Parameters.AddWithValue("@QuietHoursStart", "22:00");
                resetCmd.Parameters.AddWithValue("@QuietHoursEnd", "06:00");
                resetCmd.Parameters.AddWithValue("@RequestedBy", "TestSetup");
                await resetCmd.ExecuteNonQueryAsync();
            }

            // Find sample mandatory and optional types
            int mandatoryTypeId = 0;
            string mandatoryCode = string.Empty;
            int optionalTypeId = 0;
            string optionalCode = string.Empty;

            using (var cmd = new SqlCommand("SELECT TOP 1 [NotificationTypeID], [NotificationCode] FROM [dbo].[GP_NotificationTypes] WHERE [IsMandatory] = 1;", con))
            using (var rdr = await cmd.ExecuteReaderAsync())
            {
                if (await rdr.ReadAsync())
                {
                    mandatoryTypeId = Convert.ToInt32(rdr["NotificationTypeID"]);
                    mandatoryCode = rdr["NotificationCode"].ToString()!;
                }
            }

            using (var cmd = new SqlCommand("SELECT TOP 1 [NotificationTypeID], [NotificationCode] FROM [dbo].[GP_NotificationTypes] WHERE [IsMandatory] = 0;", con))
            using (var rdr = await cmd.ExecuteReaderAsync())
            {
                if (await rdr.ReadAsync())
                {
                    optionalTypeId = Convert.ToInt32(rdr["NotificationTypeID"]);
                    optionalCode = rdr["NotificationCode"].ToString()!;
                }
            }

            // S10: GetNotificationTypes_ListsAllTypes
            await RunTestAsync("S10: GetNotificationTypes_ListsAllTypes", async () =>
            {
                using var cmd = new SqlCommand("[dbo].[usp_GetAdminNotificationTypes]", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                using var rdr = await cmd.ExecuteReaderAsync();
                int count = 0;
                while (await rdr.ReadAsync()) count++;
                if (count < 5) throw new Exception($"Expected at least 5 notification types, found {count}.");
            });

            // S11: UpdateNotificationTypeStatus_OptionalTypeCanBeDisabled
            await RunTestAsync("S11: UpdateNotificationTypeStatus_OptionalTypeCanBeDisabled", async () =>
            {
                using var cmd = new SqlCommand("[dbo].[usp_UpdateNotificationTypeStatus]", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@NotificationTypeID", optionalTypeId);
                cmd.Parameters.AddWithValue("@IsActive", 0);
                cmd.Parameters.AddWithValue("@RequestedBy", "TestAdmin");
                await cmd.ExecuteNonQueryAsync();

                // Restore
                cmd.Parameters["@IsActive"].Value = 1;
                await cmd.ExecuteNonQueryAsync();
            });

            // S12: UpdateNotificationTypeStatus_MandatoryTypeCannotBeDisabled
            await RunTestAsync("S12: UpdateNotificationTypeStatus_MandatoryTypeCannotBeDisabled", async () =>
            {
                try
                {
                    using var cmd = new SqlCommand("[dbo].[usp_UpdateNotificationTypeStatus]", con)
                    {
                        CommandType = CommandType.StoredProcedure
                    };
                    cmd.Parameters.AddWithValue("@NotificationTypeID", mandatoryTypeId);
                    cmd.Parameters.AddWithValue("@IsActive", 0);
                    cmd.Parameters.AddWithValue("@RequestedBy", "TestAdmin");
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Expected error 59012 when attempting to disable mandatory notification type.");
                }
                catch (SqlException ex) when (ex.Number == 59012)
                {
                    // Expected: 59012
                }
            });

            // S13: UpdateNotificationChannels_OptionalTypeCanToggleChannels
            await RunTestAsync("S13: UpdateNotificationChannels_OptionalTypeCanToggleChannels", async () =>
            {
                using var cmd = new SqlCommand("[dbo].[usp_UpdateNotificationTypeChannels]", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@NotificationTypeID", optionalTypeId);
                cmd.Parameters.AddWithValue("@InAppEnabled", 1);
                cmd.Parameters.AddWithValue("@EmailEnabled", 1);
                cmd.Parameters.AddWithValue("@RequestedBy", "TestAdmin");
                await cmd.ExecuteNonQueryAsync();
            });

            // S14: UpdateNotificationChannels_MandatoryTypeCannotDisableInApp
            await RunTestAsync("S14: UpdateNotificationChannels_MandatoryTypeCannotDisableInApp", async () =>
            {
                try
                {
                    using var cmd = new SqlCommand("[dbo].[usp_UpdateNotificationTypeChannels]", con)
                    {
                        CommandType = CommandType.StoredProcedure
                    };
                    cmd.Parameters.AddWithValue("@NotificationTypeID", mandatoryTypeId);
                    cmd.Parameters.AddWithValue("@InAppEnabled", 0); // Invalid for mandatory
                    cmd.Parameters.AddWithValue("@EmailEnabled", 0);
                    cmd.Parameters.AddWithValue("@RequestedBy", "TestAdmin");
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Expected error 59022 when attempting to disable in-app for mandatory notification.");
                }
                catch (SqlException ex) when (ex.Number == 59022)
                {
                    // Expected: 59022
                }
            });

            // S15: GetNotificationTemplateDetails_ReturnsCorrectChannelTemplate
            await RunTestAsync("S15: GetNotificationTemplateDetails_ReturnsCorrectChannelTemplate", async () =>
            {
                using var cmd = new SqlCommand("[dbo].[usp_GetNotificationTemplateDetails]", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@NotificationTypeID", optionalTypeId);
                cmd.Parameters.AddWithValue("@Channel", "IN_APP");
                using var rdr = await cmd.ExecuteReaderAsync();
                if (!await rdr.ReadAsync()) throw new Exception("No in-app template found for optional type.");
                string titleTmpl = rdr["TitleTemplate"]?.ToString() ?? "";
                if (string.IsNullOrWhiteSpace(titleTmpl)) throw new Exception("Empty TitleTemplate returned.");
            });

            // S16: UpdateNotificationTemplate_ValidTemplateUpdated
            await RunTestAsync("S16: UpdateNotificationTemplate_ValidTemplateUpdated", async () =>
            {
                using var cmd = new SqlCommand("[dbo].[usp_UpdateNotificationTemplate]", con)
                {
                    CommandType = CommandType.StoredProcedure
                };
                cmd.Parameters.AddWithValue("@NotificationTypeID", optionalTypeId);
                cmd.Parameters.AddWithValue("@Channel", "IN_APP");
                cmd.Parameters.AddWithValue("@TitleTemplate", "Updated Title {RequestNumber}");
                cmd.Parameters.AddWithValue("@MessageTemplate", "Updated Message for {EmployeeName}");
                cmd.Parameters.AddWithValue("@ActionURLTemplate", "/main/leave/my-requests");
                cmd.Parameters.AddWithValue("@IsActive", 1);
                cmd.Parameters.AddWithValue("@RequestedBy", "TestAdmin");
                await cmd.ExecuteNonQueryAsync();
            });

            // S17: UpdateNotificationTemplate_RejectsExternalUrl
            await RunTestAsync("S17: UpdateNotificationTemplate_RejectsExternalUrl", async () =>
            {
                try
                {
                    using var cmd = new SqlCommand("[dbo].[usp_UpdateNotificationTemplate]", con)
                    {
                        CommandType = CommandType.StoredProcedure
                    };
                    cmd.Parameters.AddWithValue("@NotificationTypeID", optionalTypeId);
                    cmd.Parameters.AddWithValue("@Channel", "IN_APP");
                    cmd.Parameters.AddWithValue("@TitleTemplate", "Valid Title");
                    cmd.Parameters.AddWithValue("@MessageTemplate", "Valid Message");
                    cmd.Parameters.AddWithValue("@ActionURLTemplate", "https://malicious.evil.com/phish");
                    cmd.Parameters.AddWithValue("@IsActive", 1);
                    cmd.Parameters.AddWithValue("@RequestedBy", "TestAdmin");
                    await cmd.ExecuteNonQueryAsync();
                    throw new Exception("Expected error 59034 when passing external URL, but succeeded.");
                }
                catch (SqlException ex) when (ex.Number == 59034)
                {
                    // Expected: 59034
                }
            });

            // S18: NotificationAdminController_AccessControl_Requires3204
            await RunTestAsync("S18: NotificationAdminController_AccessControl_Requires3204", async () =>
            {
                // Simulate ordinary user without 3204
                var httpContext = new DefaultHttpContext();
                httpContext.Request.Headers["X-User-ID"] = "user_without_3204";
                httpContextAccessor.HttpContext = httpContext;

                var res = await adminController.GetSettings();
                if (res is not ObjectResult objRes || objRes.StatusCode != 403)
                {
                    int sc = (res as ObjectResult)?.StatusCode ?? 0;
                    throw new Exception($"Expected 403 Forbidden for non-3204 user, got {res.GetType().Name} with StatusCode {sc}");
                }
            });

            // S19: NotificationAdminController_AccessControl_AllowsAdminWith3204
            await RunTestAsync("S19: NotificationAdminController_AccessControl_AllowsAdminWith3204", async () =>
            {
                // Simulate admin with Role 1 which has 3204
                var httpContext = new DefaultHttpContext();
                httpContext.Request.Headers["X-User-ID"] = "admin";
                httpContextAccessor.HttpContext = httpContext;

                var res = await adminController.GetSettings();
                if (res is not OkObjectResult)
                {
                    int sc = (res as ObjectResult)?.StatusCode ?? 0;
                    throw new Exception($"Expected 200 OK for user with 3204, got {res.GetType().Name} with StatusCode {sc}");
                }
            });

            // S20: NotificationAdminController_TemplatePreview_RendersPayload
            await RunTestAsync("S20: NotificationAdminController_TemplatePreview_RendersPayload", () =>
            {
                var httpContext = new DefaultHttpContext();
                httpContext.Request.Headers["X-User-ID"] = "admin";
                httpContextAccessor.HttpContext = httpContext;

                var req = new PreviewNotificationTemplateRequestDTO
                {
                    TitleTemplate = "Leave Request {RequestNumber}",
                    MessageTemplate = "Hello {EmployeeName}, your leave from {StartDate} to {EndDate} has been updated.",
                    ActionURLTemplate = "/main/leave/{RequestNumber}",
                    SamplePayload = new Dictionary<string, object?>
                    {
                        ["EmployeeName"] = "Sunil Perera",
                        ["RequestNumber"] = "LV-1001",
                        ["StartDate"] = "2026-12-01",
                        ["EndDate"] = "2026-12-05"
                    }
                };

                var res = adminController.PreviewTemplate(req);
                if (res is not OkObjectResult okObj || okObj.Value == null)
                    throw new Exception("Preview endpoint did not return 200 OK.");

                var valProp = okObj.Value.GetType().GetProperty("data")?.GetValue(okObj.Value);
                if (valProp is not PreviewNotificationTemplateResponseDTO preview)
                    throw new Exception("Could not extract PreviewNotificationTemplateResponseDTO from response.");

                if (!preview.RenderedTitle.Contains("LV-1001"))
                    throw new Exception($"Rendered title missing request number: {preview.RenderedTitle}");
                if (!preview.RenderedMessage.Contains("Sunil Perera"))
                    throw new Exception($"Rendered message missing employee name: {preview.RenderedMessage}");
                return Task.CompletedTask;
            });

            // S21: NotificationAdminController_TemplatePreview_IdentifiesUnresolvedPlaceholders
            await RunTestAsync("S21: NotificationAdminController_TemplatePreview_IdentifiesUnresolvedPlaceholders", () =>
            {
                var httpContext = new DefaultHttpContext();
                httpContext.Request.Headers["X-User-ID"] = "admin";
                httpContextAccessor.HttpContext = httpContext;

                var req = new PreviewNotificationTemplateRequestDTO
                {
                    TitleTemplate = "Leave Request {RequestNumber}",
                    MessageTemplate = "Hello {EmployeeName}, status is {UnknownField}.",
                    SamplePayload = new Dictionary<string, object?>
                    {
                        ["EmployeeName"] = "Sunil Perera",
                        ["RequestNumber"] = "LV-1001"
                    }
                };

                var res = adminController.PreviewTemplate(req);
                if (res is not OkObjectResult okObj || okObj.Value == null)
                    throw new Exception("Preview endpoint did not return 200 OK.");

                var valProp = okObj.Value.GetType().GetProperty("data")?.GetValue(okObj.Value);
                if (valProp is not PreviewNotificationTemplateResponseDTO preview)
                    throw new Exception("Could not extract PreviewNotificationTemplateResponseDTO from response.");

                if (!preview.UnresolvedPlaceholders.Contains("{UnknownField}"))
                {
                    throw new Exception("Expected '{UnknownField}' in UnresolvedPlaceholders.");
                }
                return Task.CompletedTask;
            });

            // S22: PolicyService_SuppressesNonMandatoryWhenGlobalSystemDisabled
            await RunTestAsync("S22: PolicyService_SuppressesNonMandatoryWhenGlobalSystemDisabled", async () =>
            {
                // Globally disable system
                using (var cmd = new SqlCommand("[dbo].[usp_UpdateAdminNotificationSettings]", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@EnableNotificationSystem", 0);
                    cmd.Parameters.AddWithValue("@RequestedBy", "TestS22");
                    await cmd.ExecuteNonQueryAsync();
                }

                var eval = await policyService.EvaluateOutboxEventAsync(con, optionalCode);
                if (eval.IsAllowed)
                {
                    throw new Exception("Expected non-mandatory notification to be suppressed when global system is disabled.");
                }
                if (!eval.SuppressedReason!.Contains("Global notification system is disabled"))
                {
                    throw new Exception($"Unexpected suppressed reason: {eval.SuppressedReason}");
                }
            });

            // S23: PolicyService_AllowsMandatoryEvenWhenGlobalSystemDisabled
            await RunTestAsync("S23: PolicyService_AllowsMandatoryEvenWhenGlobalSystemDisabled", async () =>
            {
                // System is still disabled from S22
                var eval = await policyService.EvaluateOutboxEventAsync(con, mandatoryCode);
                if (!eval.IsAllowed)
                {
                    throw new Exception("Mandatory notification MUST NOT be suppressed when global system is disabled.");
                }
                if (!eval.DeliverInApp)
                {
                    throw new Exception("Mandatory notification MUST have DeliverInApp = true.");
                }

                // Restore global system
                using var cmd = new SqlCommand("[dbo].[usp_UpdateAdminNotificationSettings]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@EnableNotificationSystem", 1);
                cmd.Parameters.AddWithValue("@RequestedBy", "TestS23Restore");
                await cmd.ExecuteNonQueryAsync();
            });

            // S24: PolicyService_SuppressesWhenTypeDisabled
            await RunTestAsync("S24: PolicyService_SuppressesWhenTypeDisabled", async () =>
            {
                // Disable optional type
                using (var cmd = new SqlCommand("[dbo].[usp_UpdateNotificationTypeStatus]", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@NotificationTypeID", optionalTypeId);
                    cmd.Parameters.AddWithValue("@IsActive", 0);
                    cmd.Parameters.AddWithValue("@RequestedBy", "TestS24");
                    await cmd.ExecuteNonQueryAsync();
                }

                var eval = await policyService.EvaluateOutboxEventAsync(con, optionalCode);
                if (eval.IsAllowed)
                {
                    throw new Exception("Expected notification to be suppressed when notification type is inactive.");
                }

                // Restore type
                using (var cmd = new SqlCommand("[dbo].[usp_UpdateNotificationTypeStatus]", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@NotificationTypeID", optionalTypeId);
                    cmd.Parameters.AddWithValue("@IsActive", 1);
                    cmd.Parameters.AddWithValue("@RequestedBy", "TestS24Restore");
                    await cmd.ExecuteNonQueryAsync();
                }
            });

            // S25: PolicyService_SuppressesDuringQuietHoursForOptional
            await RunTestAsync("S25: PolicyService_SuppressesDuringQuietHoursForOptional", async () =>
            {
                // Enable 24-hour quiet hours (00:00 to 23:59)
                using (var cmd = new SqlCommand("[dbo].[usp_UpdateAdminNotificationSettings]", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@EnableQuietHours", 1);
                    cmd.Parameters.AddWithValue("@QuietHoursStart", "00:00");
                    cmd.Parameters.AddWithValue("@QuietHoursEnd", "23:59");
                    cmd.Parameters.AddWithValue("@RequestedBy", "TestS25");
                    await cmd.ExecuteNonQueryAsync();
                }

                var eval = await policyService.EvaluateOutboxEventAsync(con, optionalCode);
                if (eval.IsAllowed)
                {
                    throw new Exception("Expected optional notification to be suppressed during active quiet hours.");
                }
            });

            // S26: PolicyService_BypassesQuietHoursForMandatory
            await RunTestAsync("S26: PolicyService_BypassesQuietHoursForMandatory", async () =>
            {
                // Quiet hours still active from S25
                var eval = await policyService.EvaluateOutboxEventAsync(con, mandatoryCode);
                if (!eval.IsAllowed)
                {
                    throw new Exception("Mandatory notification MUST NOT be suppressed by quiet hours.");
                }

                // Restore quiet hours
                using var cmd = new SqlCommand("[dbo].[usp_UpdateAdminNotificationSettings]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@EnableQuietHours", 0);
                cmd.Parameters.AddWithValue("@RequestedBy", "TestS26Restore");
                await cmd.ExecuteNonQueryAsync();
            });

            // S27: OutboxWorker_SuppressedEventsMarkedSuppressed
            await RunTestAsync("S27: OutboxWorker_SuppressedEventsMarkedSuppressed", async () =>
            {
                // Turn off system to force suppression of an optional event
                using (var cmd = new SqlCommand("[dbo].[usp_UpdateAdminNotificationSettings]", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@EnableNotificationSystem", 0);
                    cmd.Parameters.AddWithValue("@RequestedBy", "TestS27");
                    await cmd.ExecuteNonQueryAsync();
                }

                var idKey = $"test_suppress_{Guid.NewGuid():N}";
                long outboxId = await notificationService.QueueOutboxEventAsync(
                    con, null, optionalCode, "Leave", "999", new Dictionary<string, object?> { ["test"] = 123 }, idKey);

                if (outboxId <= 0) throw new Exception("Failed to queue test outbox event.");

                // Process outbox batch
                await notificationService.ProcessOutboxBatchAsync(10);

                // Check status in DB
                using (var checkCmd = new SqlCommand("SELECT [Status], [LastError] FROM [dbo].[GP_NotificationOutbox] WHERE [OutboxID] = @Id;", con))
                {
                    checkCmd.Parameters.AddWithValue("@Id", outboxId);
                    using var rdr = await checkCmd.ExecuteReaderAsync();
                    if (!await rdr.ReadAsync()) throw new Exception("Outbox event not found after processing.");
                    string status = rdr["Status"]?.ToString() ?? "";
                    string lastError = rdr["LastError"]?.ToString() ?? "";
                    if (status != "SUPPRESSED")
                    {
                        throw new Exception($"Expected outbox status 'SUPPRESSED', but found '{status}'. LastError: {lastError}");
                    }
                }

                // Restore system
                using (var cmd = new SqlCommand("[dbo].[usp_UpdateAdminNotificationSettings]", con) { CommandType = CommandType.StoredProcedure })
                {
                    cmd.Parameters.AddWithValue("@EnableNotificationSystem", 1);
                    cmd.Parameters.AddWithValue("@RequestedBy", "TestS27Restore");
                    await cmd.ExecuteNonQueryAsync();
                }
            });

            // S28: AuditLogging_AdminChangesRecorded
            await RunTestAsync("S28: AuditLogging_AdminChangesRecorded", async () =>
            {
                // Check if UPDATE_NOTIFICATION_SETTINGS or similar audit events exist in AuditTrail
                using var cmd = new SqlCommand(
                    "SELECT COUNT(*) FROM [dbo].[AuditTrail] WHERE [ActionType] LIKE '%NOTIFICATION%' OR [Narration] LIKE '%notification%';", con);
                int auditCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                if (auditCount < 1)
                {
                    throw new Exception("Expected at least 1 audit trail record from administrative operations.");
                }
            });
        }

        Console.WriteLine();
        Console.WriteLine("==================================================================");
        Console.WriteLine($"RESULTS: {_passCount} PASSED, {_failCount} FAILED");
        Console.WriteLine("==================================================================");

        if (_failures.Count > 0)
        {
            Console.WriteLine("Failures:");
            foreach (var f in _failures)
            {
                Console.WriteLine($" - {f}");
            }
            return 1;
        }

        return 0;
    }

    private static async Task RunTestAsync(string testName, Func<Task> testAction)
    {
        try
        {
            await testAction();
            _passCount++;
            Console.WriteLine($"  [PASS] {testName}");
        }
        catch (Exception ex)
        {
            _failCount++;
            var msg = $"{testName}: {ex.Message}";
            _failures.Add(msg);
            Console.WriteLine($"  [FAIL] {msg}");
        }
    }

    private static async Task DeploySqlFileAsync(string connectionString, string scriptName)
    {
        var filename = Path.GetFileName(scriptName);
        var candidates = new[]
        {
            Path.Combine(Directory.GetCurrentDirectory(), "SQL", filename),
            Path.Combine(Directory.GetCurrentDirectory(), "backend", "SQL", filename),
            Path.Combine(AppContext.BaseDirectory, "SQL", filename),
            Path.Combine(AppContext.BaseDirectory, "../../../../backend/SQL", filename),
            Path.Combine(AppContext.BaseDirectory, "../../../SQL", filename),
            Path.Combine("/Users/gayashangma/Documents/GitHub/SE-Group-Project/backend/SQL", filename)
        };

        string? fullPath = null;
        foreach (var c in candidates)
        {
            if (File.Exists(c))
            {
                fullPath = Path.GetFullPath(c);
                break;
            }
        }

        if (fullPath == null)
        {
            throw new FileNotFoundException($"SQL file '{scriptName}' not found in any candidate paths.");
        }

        var script = await File.ReadAllTextAsync(fullPath);
        var batches = System.Text.RegularExpressions.Regex.Split(
            script,
            @"^\s*GO\s*$",
            System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        using var con = new SqlConnection(connectionString);
        await con.OpenAsync();

        foreach (var batch in batches)
        {
            var trimmed = batch.Trim();
            if (string.IsNullOrWhiteSpace(trimmed)) continue;

            using var cmd = new SqlCommand(trimmed, con);
            cmd.CommandTimeout = 60;
            await cmd.ExecuteNonQueryAsync();
        }
    }
}

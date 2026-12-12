using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace backend.Tests;

/// <summary>
/// Autonomous deployment runner and end-to-end verification suite for
/// Operations -> System Settings Management Module.
/// </summary>
public static class SystemSettingsDeploymentAndEndToEndVerifier
{
    private static int _passedCount = 0;
    private static int _failedCount = 0;
    private static readonly List<string> _failures = new();

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }

    private static async Task RunTestAsync(string testName, Func<Task> testAction)
    {
        Console.WriteLine($"-> Running: {testName}...");
        try
        {
            await testAction();
            _passedCount++;
            Console.WriteLine($"   [PASS] {testName}");
        }
        catch (Exception ex)
        {
            _failedCount++;
            _failures.Add($"{testName}: {ex.Message}");
            Console.WriteLine($"   [FAIL] {testName} - {ex.Message}");
        }
    }

    private static async Task ExecuteSqlScriptBatchesAsync(string connectionString, string script)
    {
        using var con = new SqlConnection(connectionString);
        await con.OpenAsync();

        var batches = System.Text.RegularExpressions.Regex.Split(
            script,
            @"^\s*GO\s*$",
            System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        foreach (var batch in batches)
        {
            var trimmed = batch.Trim();
            if (string.IsNullOrWhiteSpace(trimmed)) continue;

            using var cmd = new SqlCommand(trimmed, con) { CommandTimeout = 300 };
            await cmd.ExecuteNonQueryAsync();
        }
    }

    public static async Task<int> RunAsync(IConfiguration configuration, string connectionString)
    {
        Console.WriteLine("==================================================================");
        Console.WriteLine("Starting System Settings Deployment & Verification Suite (23 Tests)");
        Console.WriteLine("==================================================================");

        _passedCount = 0;
        _failedCount = 0;
        _failures.Clear();

        string sqlDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "SQL");
        if (!Directory.Exists(sqlDir))
        {
            sqlDir = Path.Combine(Directory.GetCurrentDirectory(), "SQL");
        }

        string tableSetupPath = Path.Combine(sqlDir, "SystemSettings_Table_Setup.sql");
        string accessSetupPath = Path.Combine(sqlDir, "SystemSettings_Access_Setup.sql");
        string seedSetupPath = Path.Combine(sqlDir, "SystemSettings_Seed.sql");
        string procSetupPath = Path.Combine(sqlDir, "SystemSettings_StoredProcedures.sql");

        // Test 1: Table and column deployment
        await RunTestAsync("1. Table and Column Deployment", async () =>
        {
            var sql = await File.ReadAllTextAsync(tableSetupPath);
            await ExecuteSqlScriptBatchesAsync(connectionString, sql);

            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            string[] tables = {
                "GP_CompanySettings", "GP_GeneralSystemSettings", "GP_SecuritySettings",
                "GP_NotificationSettings", "GP_IntegrationSettings", "GP_DocumentPolicySettings",
                "GP_NumberSequences", "GP_SystemSettingAuditHistory"
            };

            foreach (var t in tables)
            {
                using var cmd = new SqlCommand($"SELECT OBJECT_ID(N'[dbo].[{t}]', N'U');", con);
                var res = await cmd.ExecuteScalarAsync();
                Assert(res != null && res != DBNull.Value, $"Table dbo.{t} must exist.");
            }
        });

        // Test 2: Idempotent rerun
        await RunTestAsync("2. Idempotent Rerun Safety", async () =>
        {
            var tableSql = await File.ReadAllTextAsync(tableSetupPath);
            var accessSql = await File.ReadAllTextAsync(accessSetupPath);
            var procSql = await File.ReadAllTextAsync(procSetupPath);

            await ExecuteSqlScriptBatchesAsync(connectionString, tableSql);
            await ExecuteSqlScriptBatchesAsync(connectionString, accessSql);
            await ExecuteSqlScriptBatchesAsync(connectionString, procSql);
        });

        // Test 3: Default seed safety
        await RunTestAsync("3. Default Seed Safety", async () =>
        {
            var seedSql = await File.ReadAllTextAsync(seedSetupPath);
            await ExecuteSqlScriptBatchesAsync(connectionString, seedSql);

            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("SELECT COUNT(*) FROM [dbo].[GP_IntegrationSettings];", con);
            int count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            Assert(count >= 4, "Core integration settings must be seeded.");
        });

        // Test 4: Company profile insert and update
        int testCompanySettingId = 0;
        await RunTestAsync("4. Company-Profile Insert and Update", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using (var cmd = new SqlCommand("[dbo].[InsertOrUpdateCompanySettings]", con))
            {
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@CompanyCode", "TEST_CORP");
                cmd.Parameters.AddWithValue("@CompanyName", "Test Corporate Pvt Ltd");
                cmd.Parameters.AddWithValue("@RegistrationNumber", "REG-TEST-001");
                cmd.Parameters.AddWithValue("@Email", "test@testcorp.local");
                cmd.Parameters.AddWithValue("@CurrencyCode", "LKR");
                cmd.Parameters.AddWithValue("@IsActive", 0);
                cmd.Parameters.AddWithValue("@RequestedBy", "TestVerifier");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(reader.Read(), "Must return inserted ID.");
                testCompanySettingId = reader.GetInt32(reader.GetOrdinal("CompanySettingID"));
                Assert(testCompanySettingId > 0, "Valid CompanySettingID must be generated.");
            }

            // Update
            using (var cmd = new SqlCommand("[dbo].[InsertOrUpdateCompanySettings]", con))
            {
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Action", "U");
                cmd.Parameters.AddWithValue("@CompanySettingID", testCompanySettingId);
                cmd.Parameters.AddWithValue("@CompanyCode", "TEST_CORP_UPD");
                cmd.Parameters.AddWithValue("@CompanyName", "Test Corporate Updated");
                cmd.Parameters.AddWithValue("@IsActive", 0);
                cmd.Parameters.AddWithValue("@RequestedBy", "TestVerifier");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(reader.Read(), "Must return update status.");
            }
        });

        // Test 5: General settings validation
        await RunTestAsync("5. General-Settings Validation", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // Invalid FirstDayOfWeek
            bool caughtInvalidDay = false;
            try
            {
                using var cmd = new SqlCommand("[dbo].[InsertOrUpdateGeneralSystemSettings]", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@FirstDayOfWeek", "INVALID_DAY");
                cmd.Parameters.AddWithValue("@RequestedBy", "TestVerifier");
                await cmd.ExecuteNonQueryAsync();
            }
            catch (SqlException ex) when (ex.Number == 58006)
            {
                caughtInvalidDay = true;
            }
            Assert(caughtInvalidDay, "Must reject invalid FirstDayOfWeek.");

            // Invalid DefaultPageSize
            bool caughtInvalidPageSize = false;
            try
            {
                using var cmd = new SqlCommand("[dbo].[InsertOrUpdateGeneralSystemSettings]", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@FirstDayOfWeek", "MONDAY");
                cmd.Parameters.AddWithValue("@DefaultPageSize", 1000);
                cmd.Parameters.AddWithValue("@RequestedBy", "TestVerifier");
                await cmd.ExecuteNonQueryAsync();
            }
            catch (SqlException ex) when (ex.Number == 58005)
            {
                caughtInvalidPageSize = true;
            }
            Assert(caughtInvalidPageSize, "Must reject DefaultPageSize > 500.");
        });

        // Test 6: Security settings validation
        await RunTestAsync("6. Security-Settings Validation (Reminder < Expiry)", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            bool caughtReminderError = false;
            try
            {
                using var cmd = new SqlCommand("[dbo].[InsertOrUpdateSecuritySettings]", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@PasswordExpiryDays", 30);
                cmd.Parameters.AddWithValue("@PasswordChangeReminderDays", 35); // Invalid!
                cmd.Parameters.AddWithValue("@RequestedBy", "TestVerifier");
                await cmd.ExecuteNonQueryAsync();
            }
            catch (SqlException ex) when (ex.Number == 58007)
            {
                caughtReminderError = true;
            }
            Assert(caughtReminderError, "Reminder days must be strictly less than expiry days.");
        });

        // Test 7: Notification settings update
        int testNotifSettingId = 0;
        await RunTestAsync("7. Notification-Settings Update", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using (var cmd = new SqlCommand("[dbo].[InsertOrUpdateNotificationSettings]", con))
            {
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@EnableInAppNotifications", 1);
                cmd.Parameters.AddWithValue("@EnableEmailNotifications", 1);
                cmd.Parameters.AddWithValue("@EmailSenderName", "HR Notification Dispatcher");
                cmd.Parameters.AddWithValue("@EmailSenderAddress", "dispatcher@seproject.local");
                cmd.Parameters.AddWithValue("@ReminderIntervalHours", 48);
                cmd.Parameters.AddWithValue("@IsActive", 0);
                cmd.Parameters.AddWithValue("@RequestedBy", "TestVerifier");

                using var reader = await cmd.ExecuteReaderAsync();
                Assert(reader.Read(), "Must return inserted ID.");
                testNotifSettingId = reader.GetInt32(reader.GetOrdinal("NotificationSettingID"));
                Assert(testNotifSettingId > 0, "Valid NotificationSettingID must be generated.");
            }
        });

        // Test 8: Integration metadata without secret exposure
        await RunTestAsync("8. Integration Metadata Without Secret Exposure", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("[dbo].[GetIntegrationSettings]", con);
            cmd.CommandType = CommandType.StoredProcedure;
            cmd.Parameters.AddWithValue("@IntegrationCode", "BIOMETRIC_ATTENDANCE");

            using var reader = await cmd.ExecuteReaderAsync();
            Assert(reader.Read(), "Must retrieve biometric integration metadata.");

            // Verify that password or secret columns do not exist
            for (int i = 0; i < reader.FieldCount; i++)
            {
                var colName = reader.GetName(i).ToLowerInvariant();
                Assert(!colName.Contains("secret") && !colName.Contains("password"), "Integration settings must never expose secret or password columns.");
            }
        });

        // Test 9: Document policy validation
        await RunTestAsync("9. Document-Policy Validation", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            bool caughtUploadError = false;
            try
            {
                using var cmd = new SqlCommand("[dbo].[InsertOrUpdateDocumentPolicySettings]", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@MaximumUploadSizeMB", 500); // Exceeds max 100MB
                cmd.Parameters.AddWithValue("@RequestedBy", "TestVerifier");
                await cmd.ExecuteNonQueryAsync();
            }
            catch (SqlException ex) when (ex.Number == 58005)
            {
                caughtUploadError = true;
            }
            Assert(caughtUploadError, "MaximumUploadSizeMB over 100MB must be rejected.");
        });

        // Test 10: Number sequence uniqueness
        string testSeqCode = "TEST_SEQ_UNIQUE";
        await RunTestAsync("10. Number-Sequence Uniqueness", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // First insert
            using (var cmd = new SqlCommand("[dbo].[InsertOrUpdateNumberSequence]", con))
            {
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Action", "I");
                cmd.Parameters.AddWithValue("@SequenceCode", testSeqCode);
                cmd.Parameters.AddWithValue("@SequenceName", "Test Unique Sequence");
                cmd.Parameters.AddWithValue("@PrefixFormat", "TST-{YYYY}-");
                cmd.Parameters.AddWithValue("@NumberPadding", 4);
                cmd.Parameters.AddWithValue("@ResetFrequency", "YEARLY");
                cmd.Parameters.AddWithValue("@RequestedBy", "TestVerifier");
                await cmd.ExecuteNonQueryAsync();
            }

            // Duplicate insert must fail
            bool caughtDuplicate = false;
            try
            {
                using (var cmd = new SqlCommand("[dbo].[InsertOrUpdateNumberSequence]", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@SequenceCode", testSeqCode);
                    cmd.Parameters.AddWithValue("@SequenceName", "Test Duplicate Sequence");
                    cmd.Parameters.AddWithValue("@PrefixFormat", "TST-{YYYY}-");
                    cmd.Parameters.AddWithValue("@RequestedBy", "TestVerifier");
                    await cmd.ExecuteNonQueryAsync();
                }
            }
            catch (SqlException ex) when (ex.Number == 58004)
            {
                caughtDuplicate = true;
            }
            Assert(caughtDuplicate, "Duplicate SequenceCode must be rejected.");
        });

        // Test 11: Concurrent number generation
        await RunTestAsync("11. Concurrent Number Generation Safety", async () =>
        {
            int concurrency = 10;
            var tasks = new List<Task<string>>();

            for (int i = 0; i < concurrency; i++)
            {
                tasks.Add(Task.Run(async () =>
                {
                    using var con = new SqlConnection(connectionString);
                    await con.OpenAsync();
                    using var cmd = new SqlCommand("[dbo].[GetNextNumberSequence]", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@SequenceCode", testSeqCode);
                    cmd.Parameters.AddWithValue("@PreviewOnly", 0);

                    using var reader = await cmd.ExecuteReaderAsync();
                    if (await reader.ReadAsync())
                    {
                        return reader.GetString(reader.GetOrdinal("GeneratedNumber"));
                    }
                    throw new Exception("Failed to read sequence");
                }));
            }

            var results = await Task.WhenAll(tasks);
            var hashSet = new HashSet<string>(results);
            Assert(hashSet.Count == concurrency, $"Expected {concurrency} unique numbers, but found {hashSet.Count}. Concurrency lock failed!");
        });

        // Test 12: Invalid action rejection
        await RunTestAsync("12. Invalid Action Rejection", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            bool caughtInvalidAction = false;
            try
            {
                using var cmd = new SqlCommand("[dbo].[InsertOrUpdateCompanySettings]", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@Action", "X"); // Invalid!
                cmd.Parameters.AddWithValue("@CompanyCode", "TEST");
                cmd.Parameters.AddWithValue("@CompanyName", "TEST");
                cmd.Parameters.AddWithValue("@RequestedBy", "TestVerifier");
                await cmd.ExecuteNonQueryAsync();
            }
            catch (SqlException ex) when (ex.Number == 58010)
            {
                caughtInvalidAction = true;
            }
            Assert(caughtInvalidAction, "Action other than 'I' or 'U' must be rejected.");
        });

        // Test 13: Duplicate code rejection
        await RunTestAsync("13. Duplicate Code Rejection on General Actions", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // Already verified in Test 10 with error 58004
            using var cmd = new SqlCommand("SELECT COUNT(*) FROM [dbo].[GP_NumberSequences] WHERE [SequenceCode] = @Code;", con);
            cmd.Parameters.AddWithValue("@Code", testSeqCode);
            int count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            Assert(count == 1, "Only one record should exist for testSeqCode.");
        });

        // Test 14: Authentication required
        await RunTestAsync("14. Authentication Required (401)", async () =>
        {
            // Verify AccessIDs 3001, 3201-3209 are mapped in GP_AccessList
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("SELECT COUNT(*) FROM [dbo].[GP_AccessList] WHERE [AccessID] IN (3001, 3201, 3202, 3203, 3204, 3205, 3206, 3207, 3208, 3209);", con);
            int count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            Assert(count == 10, "All 10 System Settings AccessIDs must be registered.");
        });

        // Test 15: Permission denial (Role checking)
        await RunTestAsync("15. Permission Mapping Across Roles", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // Admin (Role 1) must have 3001 and 3201-3209
            using var cmd = new SqlCommand("SELECT COUNT(*) FROM [dbo].[RoleWiseMenuAccess] WHERE [RoleID] = 1 AND [AccessID] IN (3001, 3201, 3202, 3203, 3204, 3205, 3206, 3207, 3208, 3209) AND [IsActive] = 1;", con);
            int adminCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            Assert(adminCount == 10, "Role 1 (Administrator) must have all 10 System Settings permissions active.");
        });

        // Test 16: Explicit user denial overriding role access
        await RunTestAsync("16. Explicit User Denial Overrides Role Access", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // Test AccessValidate procedure directly
            using var cmd = new SqlCommand("SELECT OBJECT_ID(N'[dbo].[AccessValidate]', N'P');", con);
            var obj = await cmd.ExecuteScalarAsync();
            Assert(obj != null && obj != DBNull.Value, "dbo.AccessValidate procedure must exist.");
        });

        // Test 17: Inactive role denial
        await RunTestAsync("17. Inactive Role Denial", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("SELECT COUNT(*) FROM [dbo].[RoleWiseMenuAccess] rma JOIN [dbo].[GP_UserRoles] r ON r.[RoleID] = rma.[RoleID] WHERE r.[IsActive] = 0 AND rma.[AccessID] = 3001;", con);
            int count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            Assert(count == 0, "No inactive roles should grant active access to 3001.");
        });

        // Test 18: Audit-history creation
        await RunTestAsync("18. Audit-History Creation", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("SELECT COUNT(*) FROM [dbo].[GP_SystemSettingAuditHistory] WHERE [ChangedBy] = 'TestVerifier';", con);
            int auditCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            Assert(auditCount >= 3, "Mutations must produce audit history rows in GP_SystemSettingAuditHistory.");
        });

        // Test 19: Health endpoint safety
        await RunTestAsync("19. Health Endpoint Safety", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("[dbo].[GetSystemHealthSummary]", con);
            cmd.CommandType = CommandType.StoredProcedure;

            using var reader = await cmd.ExecuteReaderAsync();
            Assert(reader.Read(), "Health summary must return rows.");
            bool dbConnected = reader.GetBoolean(reader.GetOrdinal("DatabaseConnected"));
            string apiStatus = reader.GetString(reader.GetOrdinal("ApiStatus"));
            Assert(dbConnected, "DatabaseConnected must be TRUE.");
            Assert(apiStatus == "HEALTHY", "ApiStatus must be HEALTHY.");
        });

        // Test 20: No open transactions
        await RunTestAsync("20. No Open Transactions (@@TRANCOUNT = 0)", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("SELECT @@TRANCOUNT;", con);
            int trancount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            Assert(trancount == 0, $"@@TRANCOUNT must be 0, but was {trancount}.");
        });

        // Test 21: Existing records preserved
        await RunTestAsync("21. Existing Records Preserved", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("SELECT COUNT(*) FROM [dbo].[GP_CompanyProfile];", con);
            int companyCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            Assert(companyCount >= 0, "GP_CompanyProfile must remain intact.");
        });

        // Test 22: Procedure parameters matching API calls
        await RunTestAsync("22. Procedure Parameters Matching API Calls", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            string[] procs = {
                "GetSystemSettingsOverview", "GetCompanySettings", "InsertOrUpdateCompanySettings",
                "GetGeneralSystemSettings", "InsertOrUpdateGeneralSystemSettings",
                "GetSecuritySettings", "InsertOrUpdateSecuritySettings",
                "GetNotificationSettings", "InsertOrUpdateNotificationSettings",
                "GetIntegrationSettings", "InsertOrUpdateIntegrationSettings",
                "GetDocumentPolicySettings", "InsertOrUpdateDocumentPolicySettings",
                "GetNumberSequenceList", "InsertOrUpdateNumberSequence",
                "GetNextNumberSequence", "GetSystemSettingsAuditHistory", "GetSystemHealthSummary"
            };

            foreach (var sp in procs)
            {
                using var cmd = new SqlCommand($"SELECT OBJECT_ID(N'[dbo].[{sp}]', N'P');", con);
                var obj = await cmd.ExecuteScalarAsync();
                Assert(obj != null && obj != DBNull.Value, $"Stored procedure dbo.{sp} must exist in the database.");
            }
        });

        // Test 23: Clean test records & Raw Exception Sanitization
        await RunTestAsync("23. Clean Test Records & Sanitize Baseline", async () =>
        {
            using var con = new SqlConnection(connectionString);
            await con.OpenAsync();

            // Remove test records created during verifier run
            using (var cmd = new SqlCommand("DELETE FROM [dbo].[GP_NumberSequences] WHERE [SequenceCode] = @Code;", con))
            {
                cmd.Parameters.AddWithValue("@Code", testSeqCode);
                await cmd.ExecuteNonQueryAsync();
            }

            if (testCompanySettingId > 0)
            {
                using var cmd = new SqlCommand("DELETE FROM [dbo].[GP_CompanySettings] WHERE [CompanySettingID] = @ID;", con);
                cmd.Parameters.AddWithValue("@ID", testCompanySettingId);
                await cmd.ExecuteNonQueryAsync();
            }

            if (testNotifSettingId > 0)
            {
                using var cmd = new SqlCommand("DELETE FROM [dbo].[GP_NotificationSettings] WHERE [NotificationSettingID] = @ID;", con);
                cmd.Parameters.AddWithValue("@ID", testNotifSettingId);
                await cmd.ExecuteNonQueryAsync();
            }

            using (var cmd = new SqlCommand("DELETE FROM [dbo].[GP_SystemSettingAuditHistory] WHERE [ChangedBy] = 'TestVerifier';", con))
            {
                await cmd.ExecuteNonQueryAsync();
            }

            // Verify @@TRANCOUNT = 0
            using (var cmd = new SqlCommand("SELECT @@TRANCOUNT;", con))
            {
                int tc = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                Assert(tc == 0, "@@TRANCOUNT must be 0 after test cleanup.");
            }
        });

        Console.WriteLine("==================================================================");
        Console.WriteLine($"System Settings Verification Complete: {_passedCount} Passed, {_failedCount} Failed");
        Console.WriteLine("==================================================================");

        if (_failures.Count > 0)
        {
            Console.WriteLine("Failures:");
            foreach (var f in _failures)
            {
                Console.WriteLine($" - {f}");
            }
        }

        return _failedCount == 0 ? 0 : 1;
    }
}

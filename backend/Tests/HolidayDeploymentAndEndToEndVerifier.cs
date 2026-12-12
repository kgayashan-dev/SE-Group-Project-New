using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using backend.HelperClasses;
using backend.Model;
using backend.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace backend.Tests;

/// <summary>
/// Autonomous deployment runner and end-to-end verification suite for Holiday Management.
/// Deploys the 4 authoritative SQL scripts, verifies idempotency (rerun), procedure signatures,
/// custom holiday CRUD, online retrieval, file preview, conflict detection, action-safe confirmation,
/// manual-modification protection, leave calculation integration, and audit logging.
/// </summary>
public static class HolidayDeploymentAndEndToEndVerifier
{
    private static int _passedCount = 0;
    private static int _failedCount = 0;
    private static readonly List<string> _failures = new();

    public static async Task<int> RunAsync(IConfiguration configuration, string connectionString)
    {
        Console.WriteLine("==================================================================");
        Console.WriteLine("Starting Holiday Management SQL Deployment & End-to-End Verification");
        Console.WriteLine("==================================================================");

        _passedCount = 0;
        _failedCount = 0;
        _failures.Clear();

        // Baseline counts
        int initialHolidayCount = 0;
        int initialBatchCount = 0;
        int initialItemCount = 0;

        try
        {
            // ----------------------------------------------------------------
            // 1. Inspect Live Database Metadata First
            // ----------------------------------------------------------------
            await RunTestAsync("1. Inspect Live Database Metadata & Version", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using var cmd = new SqlCommand(@"
                    SELECT
                        DB_NAME() AS DatabaseName,
                        @@SERVERNAME AS ServerName,
                        @@VERSION AS SqlServerVersion;", con);

                string dbName;
                string serverName;
                string version;

                using (var reader = await cmd.ExecuteReaderAsync())
                {
                    Assert(await reader.ReadAsync(), "Failed to read database metadata.");

                    dbName = reader["DatabaseName"]?.ToString() ?? "";
                    serverName = reader["ServerName"]?.ToString() ?? "";
                    version = reader["SqlServerVersion"]?.ToString() ?? "";
                }

                Console.WriteLine($"   Database: {dbName}");
                Console.WriteLine($"   Server:   {serverName}");
                Console.WriteLine($"   Version:  {version.Split('\n')[0].Trim()}");

                using (var auditCheck = new SqlCommand("SELECT OBJECT_ID(N'[dbo].[usp_InsertAuditTrail]', N'P');", con))
                {
                    var auditProcId = await auditCheck.ExecuteScalarAsync();
                    Console.WriteLine($"   dbo.usp_InsertAuditTrail OBJECT_ID: {auditProcId}");

                    if (auditProcId == null || auditProcId == DBNull.Value)
                    {
                        Console.WriteLine("   Deploying dbo.usp_InsertAuditTrail.sql to ensure audit trail availability...");
                        var auditScriptPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "SQL", "usp_InsertAuditTrail.sql");
                        if (!File.Exists(auditScriptPath))
                        {
                            auditScriptPath = Path.Combine(Directory.GetCurrentDirectory(), "SQL", "usp_InsertAuditTrail.sql");
                        }
                        if (!File.Exists(auditScriptPath))
                        {
                            auditScriptPath = Path.Combine(Directory.GetCurrentDirectory(), "backend", "SQL", "usp_InsertAuditTrail.sql");
                        }

                        if (File.Exists(auditScriptPath))
                        {
                            await ExecuteSqlScriptBatchesAsync(con, auditScriptPath);
                            Console.WriteLine("   [SUCCESS] Deployed dbo.usp_InsertAuditTrail.");
                        }
                    }
                }

                Assert(string.Equals(dbName, "GroupProject", StringComparison.OrdinalIgnoreCase),
                    $"Expected database 'GroupProject', but connected to '{dbName}'");
            });

            // ----------------------------------------------------------------
            // 2. Check Existing Data Baseline and Integrity
            // ----------------------------------------------------------------
            await RunTestAsync("2. Check Baseline Data Counts & Integrity", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_Holidays;", con))
                {
                    initialHolidayCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }
                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_HolidayImportBatches;", con))
                {
                    initialBatchCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }
                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_HolidayImportItems;", con))
                {
                    initialItemCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                Console.WriteLine($"   Baseline GP_Holidays count:             {initialHolidayCount}");
                Console.WriteLine($"   Baseline GP_HolidayImportBatches count: {initialBatchCount}");
                Console.WriteLine($"   Baseline GP_HolidayImportItems count:   {initialItemCount}");

                // Integrity check: Duplicate active codes
                using (var cmd = new SqlCommand(@"
                    SELECT HolidayCode, COUNT(*) AS Cnt
                    FROM dbo.GP_Holidays
                    WHERE HolidayCode IS NOT NULL AND IsActive = 1
                    GROUP BY HolidayCode
                    HAVING COUNT(*) > 1;", con))
                {
                    using var r = await cmd.ExecuteReaderAsync();
                    Assert(!await r.ReadAsync(), "Integrity violation: Duplicate active HolidayCode detected in GP_Holidays.");
                }

                // Integrity check: Duplicate active non-recurring full-day holidays on same date
                using (var cmd = new SqlCommand(@"
                    SELECT HolidayDate, COUNT(*) AS Cnt
                    FROM dbo.GP_Holidays
                    WHERE IsActive = 1 AND IsRecurring = 0 AND IsHalfDay = 0
                    GROUP BY HolidayDate
                    HAVING COUNT(*) > 1;", con))
                {
                    using var r = await cmd.ExecuteReaderAsync();
                    Assert(!await r.ReadAsync(), "Integrity violation: Duplicate active full-day holidays on same date detected in GP_Holidays.");
                }

                // Integrity check: Invalid half-day periods
                using (var cmd = new SqlCommand(@"
                    SELECT COUNT(*)
                    FROM dbo.GP_Holidays
                    WHERE IsHalfDay = 1 AND (HalfDayPeriod IS NULL OR HalfDayPeriod NOT IN ('FIRST_HALF', 'SECOND_HALF'));", con))
                {
                    var invalidHalfDay = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(invalidHalfDay == 0, $"Integrity violation: {invalidHalfDay} holidays have invalid HalfDayPeriod.");
                }

                // Integrity check: Orphaned import items
                using (var cmd = new SqlCommand(@"
                    SELECT COUNT(*)
                    FROM dbo.GP_HolidayImportItems i
                    LEFT JOIN dbo.GP_HolidayImportBatches b ON i.BatchID = b.BatchID
                    WHERE b.BatchID IS NULL;", con))
                {
                    var orphanedItems = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(orphanedItems == 0, $"Integrity violation: {orphanedItems} orphaned import items detected.");
                }
            });

            // ----------------------------------------------------------------
            // 3. Deploy Authoritative SQL Scripts (Pass 1)
            // ----------------------------------------------------------------
            var sqlDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "SQL");
            if (!Directory.Exists(sqlDir))
            {
                // Fallback to relative to working directory
                sqlDir = Path.Combine(Directory.GetCurrentDirectory(), "SQL");
            }
            if (!Directory.Exists(sqlDir))
            {
                sqlDir = Path.Combine(Directory.GetCurrentDirectory(), "backend", "SQL");
            }

            var scriptFiles = new[]
            {
                "Holiday_Table_Setup.sql",
                "Holiday_Import_Table_Setup.sql",
                "Holiday_StoredProcedures.sql",
                "Holiday_Import_StoredProcedures.sql"
            };

            await RunTestAsync("3. Deploy Authoritative SQL Scripts (Execution Pass 1)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                foreach (var fileName in scriptFiles)
                {
                    var filePath = Path.Combine(sqlDir, fileName);
                    Assert(File.Exists(filePath), $"SQL file not found: {filePath}");

                    Console.WriteLine($"   Executing: {fileName}...");
                    await ExecuteSqlScriptBatchesAsync(con, filePath);
                    Console.WriteLine($"   [SUCCESS] Deployed {fileName}");
                }
            });

            // ----------------------------------------------------------------
            // 4. Verify Rerunnability / Idempotency (Pass 2)
            // ----------------------------------------------------------------
            await RunTestAsync("4. Verify Deployment Idempotency & Safe Rerunnability (Execution Pass 2)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                foreach (var fileName in scriptFiles)
                {
                    var filePath = Path.Combine(sqlDir, fileName);
                    await ExecuteSqlScriptBatchesAsync(con, filePath);
                }
                Console.WriteLine("   [SUCCESS] All 4 scripts reran cleanly without errors or schema duplication.");
            });

            // ----------------------------------------------------------------
            // 5. Verify Deployed Stored Procedure Signatures
            // ----------------------------------------------------------------
            await RunTestAsync("5. Verify Deployed Stored Procedure Signatures & Parameter Contracts", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                var expectedProcedures = new Dictionary<string, int>
                {
                    { "dbo.InsertOrUpdateHoliday", 17 },
                    { "dbo.GetHolidayList", 6 },
                    { "dbo.GetHolidayById", 1 },
                    { "dbo.GetActiveHolidayLookup", 3 },
                    { "dbo.UpdateHolidayStatus", 4 },
                    { "dbo.SaveHolidayImportBatchPreview", 9 },
                    { "dbo.ConfirmHolidayImportBatch", 4 },
                    { "dbo.GetHolidayImportHistory", 3 },
                    { "dbo.GetHolidayImportBatchDetails", 1 }
                };

                foreach (var (procName, expectedParamCount) in expectedProcedures)
                {
                    using var cmd = new SqlCommand(@"
                        SELECT COUNT(*)
                        FROM sys.parameters
                        WHERE object_id = OBJECT_ID(@ProcName);", con);
                    cmd.Parameters.AddWithValue("@ProcName", procName);

                    var count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(count == expectedParamCount,
                        $"Procedure '{procName}' parameter count mismatch: Deployed has {count}, expected {expectedParamCount}.");
                    Console.WriteLine($"   Verified signature: {procName} ({count} parameters)");
                }
            });

            // ----------------------------------------------------------------
            // 6. Test Custom Holiday CRUD, Half-Day, Recurrence & Activation
            // ----------------------------------------------------------------
            int createdHolidayId = 0;
            string testHolidayCode = "TEST-E2E-HOL-01";
            string testHolidayDate = "2026-11-10";

            await RunTestAsync("6. Custom Holiday Insert, Update, Half-Day, and Recurrence", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Clean up any stale test record first
                using (var cleanCmd = new SqlCommand("DELETE FROM dbo.GP_Holidays WHERE HolidayCode LIKE 'TEST-E2E-HOL-%';", con))
                {
                    await cleanCmd.ExecuteNonQueryAsync();
                }

                // 6.1 Insert Full-Day Holiday
                using (var cmd = new SqlCommand("dbo.InsertOrUpdateHoliday", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@HolidayCode", testHolidayCode);
                    cmd.Parameters.AddWithValue("@HolidayName", "E2E Full Day Test Holiday");
                    cmd.Parameters.AddWithValue("@HolidayDate", DateTime.ParseExact(testHolidayDate, "yyyy-MM-dd", CultureInfo.InvariantCulture));
                    cmd.Parameters.AddWithValue("@HolidayType", "PUBLIC");
                    cmd.Parameters.AddWithValue("@Description", "Created by E2E test");
                    cmd.Parameters.AddWithValue("@IsHalfDay", false);
                    cmd.Parameters.AddWithValue("@IsRecurring", false);
                    cmd.Parameters.AddWithValue("@ApplicableYear", 2026);
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@IsBankHoliday", true);
                    cmd.Parameters.AddWithValue("@IsPublicHoliday", true);
                    cmd.Parameters.AddWithValue("@IsMercantileHoliday", false);
                    cmd.Parameters.AddWithValue("@BSPUserID", "E2E-TESTER");
                    cmd.Parameters.AddWithValue("@IPAddress", "127.0.0.1");

                    using var r = await cmd.ExecuteReaderAsync();
                    Assert(await r.ReadAsync(), "InsertOrUpdateHoliday did not return a row.");
                    createdHolidayId = Convert.ToInt32(r["HolidayID"]);
                    Assert(createdHolidayId > 0, "InsertOrUpdateHoliday did not return a valid HolidayID.");
                }

                // Verify source type is 'MANUAL'
                using (var cmd = new SqlCommand("SELECT SourceType FROM dbo.GP_Holidays WHERE HolidayID = @ID;", con))
                {
                    cmd.Parameters.AddWithValue("@ID", createdHolidayId);
                    var src = Convert.ToString(await cmd.ExecuteScalarAsync());
                    Assert(src == "MANUAL", $"Expected SourceType 'MANUAL', got '{src}'");
                }

                // Verify audit trail for insert
                using (var cmd = new SqlCommand(@"
                    SELECT COUNT(*) FROM dbo.AuditTrail 
                    WHERE TableName = 'GP_Holidays' AND Narration LIKE '%E2E Full Day Test Holiday%';", con))
                {
                    var auditCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(auditCount >= 1, "Audit record for E2E Full Day Test Holiday was not logged.");
                }

                // 6.2 Update Full-Day Holiday
                using (var cmd = new SqlCommand("dbo.InsertOrUpdateHoliday", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "U");
                    cmd.Parameters.AddWithValue("@HolidayID", createdHolidayId);
                    cmd.Parameters.AddWithValue("@HolidayCode", testHolidayCode);
                    cmd.Parameters.AddWithValue("@HolidayName", "E2E Full Day Test Holiday Updated");
                    cmd.Parameters.AddWithValue("@HolidayDate", DateTime.ParseExact(testHolidayDate, "yyyy-MM-dd", CultureInfo.InvariantCulture));
                    cmd.Parameters.AddWithValue("@HolidayType", "COMPANY");
                    cmd.Parameters.AddWithValue("@Description", "Updated by E2E test");
                    cmd.Parameters.AddWithValue("@IsHalfDay", false);
                    cmd.Parameters.AddWithValue("@IsRecurring", false);
                    cmd.Parameters.AddWithValue("@ApplicableYear", 2026);
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@IsBankHoliday", true);
                    cmd.Parameters.AddWithValue("@IsPublicHoliday", true);
                    cmd.Parameters.AddWithValue("@IsMercantileHoliday", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "E2E-TESTER");
                    cmd.Parameters.AddWithValue("@IPAddress", "127.0.0.1");

                    await cmd.ExecuteNonQueryAsync();
                }

                // Verify update was applied
                using (var cmd = new SqlCommand("SELECT HolidayName, HolidayType FROM dbo.GP_Holidays WHERE HolidayID = @ID;", con))
                {
                    cmd.Parameters.AddWithValue("@ID", createdHolidayId);
                    using var r = await cmd.ExecuteReaderAsync();
                    Assert(await r.ReadAsync(), "Updated record not found.");
                    Assert(r["HolidayName"].ToString() == "E2E Full Day Test Holiday Updated", "HolidayName was not updated.");
                    Assert(r["HolidayType"].ToString() == "COMPANY", "HolidayType was not updated.");
                }

                // 6.3 Test Half-Day Logic (FIRST_HALF and SECOND_HALF on same date)
                int halfDay1Id = 0;
                int halfDay2Id = 0;
                var halfDayDate = "2026-11-11";

                using (var cmd = new SqlCommand("dbo.InsertOrUpdateHoliday", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@HolidayCode", "TEST-E2E-HOL-02");
                    cmd.Parameters.AddWithValue("@HolidayName", "Half Day Morning");
                    cmd.Parameters.AddWithValue("@HolidayDate", DateTime.ParseExact(halfDayDate, "yyyy-MM-dd", CultureInfo.InvariantCulture));
                    cmd.Parameters.AddWithValue("@HolidayType", "PUBLIC");
                    cmd.Parameters.AddWithValue("@IsHalfDay", true);
                    cmd.Parameters.AddWithValue("@HalfDayPeriod", "FIRST_HALF");
                    cmd.Parameters.AddWithValue("@IsRecurring", false);
                    cmd.Parameters.AddWithValue("@ApplicableYear", 2026);
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "E2E-TESTER");

                    using var r = await cmd.ExecuteReaderAsync();
                    Assert(await r.ReadAsync(), "Failed to insert FIRST_HALF holiday.");
                    halfDay1Id = Convert.ToInt32(r["HolidayID"]);
                }

                using (var cmd = new SqlCommand("dbo.InsertOrUpdateHoliday", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@HolidayCode", "TEST-E2E-HOL-03");
                    cmd.Parameters.AddWithValue("@HolidayName", "Half Day Afternoon");
                    cmd.Parameters.AddWithValue("@HolidayDate", DateTime.ParseExact(halfDayDate, "yyyy-MM-dd", CultureInfo.InvariantCulture));
                    cmd.Parameters.AddWithValue("@HolidayType", "PUBLIC");
                    cmd.Parameters.AddWithValue("@IsHalfDay", true);
                    cmd.Parameters.AddWithValue("@HalfDayPeriod", "SECOND_HALF");
                    cmd.Parameters.AddWithValue("@IsRecurring", false);
                    cmd.Parameters.AddWithValue("@ApplicableYear", 2026);
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "E2E-TESTER");

                    using var r = await cmd.ExecuteReaderAsync();
                    Assert(await r.ReadAsync(), "Failed to insert SECOND_HALF holiday.");
                    halfDay2Id = Convert.ToInt32(r["HolidayID"]);
                }

                Assert(halfDay1Id > 0 && halfDay2Id > 0, "Both half-day sessions should succeed on the same date.");

                // Test rejection of duplicate half-day period
                bool threwDuplicateHalfDay = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateHoliday", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@HolidayCode", "TEST-E2E-HOL-03B");
                    cmd.Parameters.AddWithValue("@HolidayName", "Duplicate Half Day Morning");
                    cmd.Parameters.AddWithValue("@HolidayDate", DateTime.ParseExact(halfDayDate, "yyyy-MM-dd", CultureInfo.InvariantCulture));
                    cmd.Parameters.AddWithValue("@HolidayType", "PUBLIC");
                    cmd.Parameters.AddWithValue("@IsHalfDay", true);
                    cmd.Parameters.AddWithValue("@HalfDayPeriod", "FIRST_HALF");
                    cmd.Parameters.AddWithValue("@BSPUserID", "E2E-TESTER");
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    threwDuplicateHalfDay = ex.Number == 54009 || ex.Number == 54011;
                }
                Assert(threwDuplicateHalfDay, "Procedure did not reject conflicting half-day session.");

                // 6.4 Test Annual Recurring Holiday
                int recurringId = 0;
                using (var cmd = new SqlCommand("dbo.InsertOrUpdateHoliday", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@HolidayCode", "TEST-E2E-HOL-04");
                    cmd.Parameters.AddWithValue("@HolidayName", "Annual Recurring Company Day");
                    cmd.Parameters.AddWithValue("@HolidayDate", DateTime.ParseExact("2026-11-12", "yyyy-MM-dd", CultureInfo.InvariantCulture));
                    cmd.Parameters.AddWithValue("@HolidayType", "COMPANY");
                    cmd.Parameters.AddWithValue("@IsHalfDay", false);
                    cmd.Parameters.AddWithValue("@IsRecurring", true);
                    cmd.Parameters.AddWithValue("@ApplicableYear", 2026);
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "E2E-TESTER");

                    using var r = await cmd.ExecuteReaderAsync();
                    Assert(await r.ReadAsync(), "Failed to insert recurring holiday.");
                    recurringId = Convert.ToInt32(r["HolidayID"]);
                }
                Assert(recurringId > 0, "Recurring holiday ID should be valid.");

                // 6.5 Deactivation and Reactivation
                using (var cmd = new SqlCommand("dbo.UpdateHolidayStatus", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@HolidayID", createdHolidayId);
                    cmd.Parameters.AddWithValue("@IsActive", false);
                    cmd.Parameters.AddWithValue("@BSPUserID", "E2E-TESTER");
                    cmd.Parameters.AddWithValue("@IPAddress", "127.0.0.1");
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var cmd = new SqlCommand("SELECT IsActive FROM dbo.GP_Holidays WHERE HolidayID = @ID;", con))
                {
                    cmd.Parameters.AddWithValue("@ID", createdHolidayId);
                    var active = Convert.ToBoolean(await cmd.ExecuteScalarAsync());
                    Assert(!active, "Holiday was not deactivated.");
                }

                // Reactivate
                using (var cmd = new SqlCommand("dbo.UpdateHolidayStatus", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@HolidayID", createdHolidayId);
                    cmd.Parameters.AddWithValue("@IsActive", true);
                    cmd.Parameters.AddWithValue("@BSPUserID", "E2E-TESTER");
                    cmd.Parameters.AddWithValue("@IPAddress", "127.0.0.1");
                    await cmd.ExecuteNonQueryAsync();
                }

                using (var cmd = new SqlCommand("SELECT IsActive FROM dbo.GP_Holidays WHERE HolidayID = @ID;", con))
                {
                    cmd.Parameters.AddWithValue("@ID", createdHolidayId);
                    var active = Convert.ToBoolean(await cmd.ExecuteScalarAsync());
                    Assert(active, "Holiday was not reactivated.");
                }

                // 6.6 Duplicate Code and Date Prevention
                bool threwDuplicateCode = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateHoliday", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@HolidayCode", testHolidayCode);
                    cmd.Parameters.AddWithValue("@HolidayName", "Duplicate Code Holiday");
                    cmd.Parameters.AddWithValue("@HolidayDate", DateTime.ParseExact("2026-11-15", "yyyy-MM-dd", CultureInfo.InvariantCulture));
                    cmd.Parameters.AddWithValue("@BSPUserID", "E2E-TESTER");
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    threwDuplicateCode = ex.Number == 54007 || ex.Number == 2601 || ex.Number == 2627;
                }
                Assert(threwDuplicateCode, "Duplicate HolidayCode was not rejected.");

                bool threwDuplicateDate = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.InsertOrUpdateHoliday", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@HolidayCode", "TEST-E2E-HOL-05");
                    cmd.Parameters.AddWithValue("@HolidayName", "Duplicate Date Holiday");
                    cmd.Parameters.AddWithValue("@HolidayDate", DateTime.ParseExact(testHolidayDate, "yyyy-MM-dd", CultureInfo.InvariantCulture));
                    cmd.Parameters.AddWithValue("@BSPUserID", "E2E-TESTER");
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    threwDuplicateDate = ex.Number == 54008 || ex.Number == 54010 || ex.Number == 2601 || ex.Number == 2627;
                }
                Assert(threwDuplicateDate, "Duplicate active full-day holiday date was not rejected.");
            });

            // ----------------------------------------------------------------
            // 7. Test Live Holiday Retrieval & Fallback (Zero Mutation)
            // ----------------------------------------------------------------
            await RunTestAsync("7. Live Holiday Retrieval, Poya Days, B/P/M & Zero Mutation", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                int countBefore = 0;
                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_Holidays;", con))
                {
                    countBefore = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                // Test Induwara Holiday Service
                var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                var induwaraService = new InduwaraHolidayService(httpClient, configuration, NullLogger<InduwaraHolidayService>.Instance);

                var fetchResult = await induwaraService.FetchHolidaysAsync(2026);
                var items = fetchResult.Holidays;
                Assert(items.Count >= 20, $"Expected >= 20 gazetted holidays for 2026, got {items.Count}");

                // Verify Poya Days presence
                var poyaDays = items.Where(i => i.NormalizedHolidayName.Contains("Poya", StringComparison.OrdinalIgnoreCase)).ToList();
                Assert(poyaDays.Count >= 12, $"Expected at least 12 Full Moon Poya Days in 2026, got {poyaDays.Count}");

                // Verify B/P/M classification flags
                var thaiPongal = items.FirstOrDefault(i => i.NormalizedHolidayName.Contains("Pongal", StringComparison.OrdinalIgnoreCase));
                Assert(thaiPongal != null, "Thai Pongal holiday should be present in 2026.");
                Assert(thaiPongal!.IsPublicHoliday && thaiPongal.IsBankHoliday, "Thai Pongal should be Public and Bank.");

                // Verify same-date occurrence (e.g. May 01)
                var may01Items = items.Where(i => i.NormalizedDate == "2026-05-01").ToList();
                Assert(may01Items.Count >= 1, "Expected holiday on 2026-05-01.");

                // Zero Mutation Assertion
                int countAfter = 0;
                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_Holidays;", con))
                {
                    countAfter = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }
                Assert(countBefore == countAfter, $"Live retrieval mutated GP_Holidays! Before={countBefore}, After={countAfter}");
                Console.WriteLine($"   Retrieved {items.Count} holidays ({poyaDays.Count} Poya days). Confirmed zero database mutation.");
            });

            // ----------------------------------------------------------------
            // 8. Test File Import Preview (CSV & JSON)
            // ----------------------------------------------------------------
            long previewBatchId = 0;
            await RunTestAsync("8. Holiday File Import Preview & Conflict Detection (CSV/JSON)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Insert a baseline non-manual imported holiday on 2026-11-17 to test EXACT_MATCH
                using (var insCmd = new SqlCommand(@"
                    DELETE FROM dbo.GP_Holidays WHERE HolidayDate = '2026-11-17';
                    INSERT INTO dbo.GP_Holidays (
                        HolidayCode, HolidayName, HolidayDate, HolidayType, IsHalfDay, IsRecurring, ApplicableYear, IsActive,
                        IsBankHoliday, IsPublicHoliday, IsMercantileHoliday, SourceType, IsManuallyModified
                    ) VALUES (
                        'TEST-E2E-CSV-01', 'E2E Existing CSV Holiday', '2026-11-17', 'PUBLIC', 0, 0, 2026, 1,
                        1, 1, 1, 'CSV', 0
                    );", con))
                {
                    await insCmd.ExecuteNonQueryAsync();
                }

                var itemsToPreview = new List<CbslParsedHolidayItem>
                {
                    new CbslParsedHolidayItem
                    {
                        RawDate = "2026-11-18",
                        NormalizedDate = "2026-11-18",
                        RawHolidayName = "E2E New Import Test Holiday",
                        NormalizedHolidayName = "E2E New Import Test Holiday",
                        RawClassification = "B. P. M.",
                        IsBankHoliday = true,
                        IsPublicHoliday = true,
                        IsMercantileHoliday = true,
                        DayOfWeekName = "Wednesday",
                        IsWeekend = false,
                        ExternalKey = "CSV:2026:2026-11-18:E2E_NEW_IMPORT"
                    },
                    new CbslParsedHolidayItem
                    {
                        RawDate = "2026-11-17", // Exact match with the imported holiday above
                        NormalizedDate = "2026-11-17",
                        RawHolidayName = "E2E Existing CSV Holiday",
                        NormalizedHolidayName = "E2E Existing CSV Holiday",
                        RawClassification = "B. P. M.",
                        IsBankHoliday = true,
                        IsPublicHoliday = true,
                        IsMercantileHoliday = true,
                        DayOfWeekName = "Tuesday",
                        IsWeekend = false,
                        ExternalKey = "CSV:2026:2026-11-17:EXACT_MATCH"
                    },
                    new CbslParsedHolidayItem
                    {
                        RawDate = "2026-11-10", // Matches existing active manual holiday -> MANUAL_CONFLICT
                        NormalizedDate = "2026-11-10",
                        RawHolidayName = "E2E Full Day Test Holiday Updated",
                        NormalizedHolidayName = "E2E Full Day Test Holiday Updated",
                        RawClassification = "B. P. M.",
                        IsBankHoliday = true,
                        IsPublicHoliday = true,
                        IsMercantileHoliday = true,
                        DayOfWeekName = "Tuesday",
                        IsWeekend = false,
                        ExternalKey = "CSV:2026:2026-11-10:MANUAL_CONFLICT"
                    },
                    // Same-date items on 2026-11-19 -> MERGE_REQUIRED
                    new CbslParsedHolidayItem
                    {
                        RawDate = "2026-11-19",
                        NormalizedDate = "2026-11-19",
                        RawHolidayName = "E2E Joint Holiday Part 1",
                        NormalizedHolidayName = "E2E Joint Holiday Part 1",
                        RawClassification = "B.",
                        IsBankHoliday = true,
                        IsPublicHoliday = false,
                        IsMercantileHoliday = false,
                        DayOfWeekName = "Thursday",
                        IsWeekend = false,
                        ExternalKey = "CSV:2026:2026-11-19:JOINT_1"
                    },
                    new CbslParsedHolidayItem
                    {
                        RawDate = "2026-11-19",
                        NormalizedDate = "2026-11-19",
                        RawHolidayName = "E2E Joint Holiday Part 2",
                        NormalizedHolidayName = "E2E Joint Holiday Part 2",
                        RawClassification = "P. M.",
                        IsBankHoliday = false,
                        IsPublicHoliday = true,
                        IsMercantileHoliday = true,
                        DayOfWeekName = "Thursday",
                        IsWeekend = false,
                        ExternalKey = "CSV:2026:2026-11-19:JOINT_2"
                    }
                };

                var itemsJson = JsonSerializer.Serialize(itemsToPreview);

                using var cmd = new SqlCommand("dbo.SaveHolidayImportBatchPreview", con);
                cmd.CommandType = CommandType.StoredProcedure;
                cmd.Parameters.AddWithValue("@BatchCode", "CSV-2026-E2E-TEST");
                cmd.Parameters.AddWithValue("@SourceMode", "CSV");
                cmd.Parameters.AddWithValue("@SourceUrl", DBNull.Value);
                cmd.Parameters.AddWithValue("@SourceFileName", "holidays_test.csv");
                cmd.Parameters.AddWithValue("@SourceYear", 2026);
                cmd.Parameters.AddWithValue("@SourceHash", "HASH-E2E-TEST-12345");
                cmd.Parameters.AddWithValue("@ItemsJson", itemsJson);
                cmd.Parameters.AddWithValue("@BSPUserID", "E2E-TESTER");
                cmd.Parameters.AddWithValue("@IPAddress", "127.0.0.1");

                using var ds = new DataSet();
                using var da = new SqlDataAdapter(cmd);
                da.Fill(ds);

                Assert(ds.Tables.Count >= 2, "SaveHolidayImportBatchPreview did not return batch summary and items tables.");
                var summaryTable = ds.Tables[0];
                var itemsTable = ds.Tables[1];

                Assert(summaryTable.Rows.Count == 1, "Expected 1 row in summary table.");
                previewBatchId = Convert.ToInt64(summaryTable.Rows[0]["BatchID"]);
                Assert(previewBatchId > 0, "BatchID should be positive.");

                int newCount = Convert.ToInt32(summaryTable.Rows[0]["NewCount"]);
                int exactMatchCount = Convert.ToInt32(summaryTable.Rows[0]["ExactMatchCount"]);
                int conflictCount = Convert.ToInt32(summaryTable.Rows[0]["ConflictCount"]);
                int mergedCount = Convert.ToInt32(summaryTable.Rows[0]["MergedCount"]);

                Assert(newCount == 1, $"Expected 1 NEW item, got {newCount}");
                Assert(exactMatchCount == 1, $"Expected 1 EXACT_MATCH item, got {exactMatchCount}");
                Assert(conflictCount == 1, $"Expected 1 MANUAL_CONFLICT item, got {conflictCount}");
                Assert(mergedCount == 1, $"Expected 1 MERGE_REQUIRED date group, got {mergedCount}");

                Console.WriteLine($"   Preview created Batch #{previewBatchId}: New={newCount}, ExactMatch={exactMatchCount}, Conflict={conflictCount}, MergedDateGroups={mergedCount}");
            });

            // ----------------------------------------------------------------
            // 9. Test Action-Safe Confirmation (IMPORT, MERGE, SKIP, Overwrite Safety)
            // ----------------------------------------------------------------
            await RunTestAsync("9. Action-Safe Confirmation (IMPORT, MERGE, SKIP & Double-Confirmation Rejection)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Build decisions for previewBatchId
                // Row 1 (2026-11-18): IMPORT
                // Row 2 (2026-11-10): SKIP
                // Row 3 (2026-11-19): MERGE
                // Row 4 (2026-11-19): MERGE
                var itemsCmd = new SqlCommand("SELECT ItemID, NormalizedDate, ItemStatus, SelectedAction FROM dbo.GP_HolidayImportItems WHERE BatchID = @BatchID ORDER BY ItemID;", con);
                itemsCmd.Parameters.AddWithValue("@BatchID", previewBatchId);

                var decisions = new List<HolidayImportDecisionDTO>();
                using (var r = await itemsCmd.ExecuteReaderAsync())
                {
                    while (await r.ReadAsync())
                    {
                        var itemId = Convert.ToInt64(r["ItemID"]);
                        var action = r["SelectedAction"].ToString();
                        decisions.Add(new HolidayImportDecisionDTO
                        {
                            ItemId = itemId,
                            SelectedAction = action ?? "SKIP",
                            IsSelected = action != "SKIP"
                        });
                    }
                }

                var decisionsJson = JsonSerializer.Serialize(decisions);

                using (var cmd = new SqlCommand("dbo.ConfirmHolidayImportBatch", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@BatchID", previewBatchId);
                    cmd.Parameters.AddWithValue("@DecisionsJson", decisionsJson);
                    cmd.Parameters.AddWithValue("@BSPUserID", "E2E-TESTER");
                    cmd.Parameters.AddWithValue("@IPAddress", "127.0.0.1");

                    using var r = await cmd.ExecuteReaderAsync();
                    Assert(await r.ReadAsync(), "ConfirmHolidayImportBatch did not return summary.");

                    var status = r["Status"].ToString();
                    var inserted = Convert.ToInt32(r["InsertedCount"]);
                    var updated = Convert.ToInt32(r["UpdatedCount"]);
                    var merged = Convert.ToInt32(r["MergedCount"]);
                    var skipped = Convert.ToInt32(r["SkippedCount"]);

                    Assert(status == "CONFIRMED", $"Batch status is '{status}', expected 'CONFIRMED'");
                    Assert(inserted == 1, $"Expected 1 inserted item, got {inserted}");
                    Assert(merged == 1, $"Expected 1 merged date, got {merged}");
                    Assert(skipped == 2, $"Expected 2 skipped items, got {skipped}");

                    Console.WriteLine($"   Batch #{previewBatchId} confirmed: Inserted={inserted}, Merged={merged}, Skipped={skipped}");
                }

                // Verify the merged record in GP_Holidays on 2026-11-19
                using (var cmd = new SqlCommand("SELECT HolidayName, IsBankHoliday, IsPublicHoliday, IsMercantileHoliday, SourceType FROM dbo.GP_Holidays WHERE HolidayDate = '2026-11-19' AND IsActive = 1;", con))
                {
                    using var r = await cmd.ExecuteReaderAsync();
                    Assert(await r.ReadAsync(), "Merged holiday record on 2026-11-19 not found.");

                    var name = r["HolidayName"].ToString()!;
                    var bnk = (bool)r["IsBankHoliday"];
                    var pub = (bool)r["IsPublicHoliday"];
                    var mrc = (bool)r["IsMercantileHoliday"];
                    var src = r["SourceType"].ToString();

                    Assert(name.Contains("Part 1") && name.Contains("Part 2"), $"Merged name expected to combine distinct parts, got '{name}'");
                    Assert(bnk && pub && mrc, "Merged holiday should union Bank, Public, and Mercantile flags (all true).");
                    Assert(src == "CSV", $"Expected SourceType 'CSV', got '{src}'");
                    Console.WriteLine($"   Verified merged record: '{name}' [B={bnk}, P={pub}, M={mrc}, Source={src}]");
                }

                // Verify Double-Confirmation Rejection
                bool threwDoubleConfirmation = false;
                try
                {
                    using var cmd = new SqlCommand("dbo.ConfirmHolidayImportBatch", con);
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@BatchID", previewBatchId);
                    cmd.Parameters.AddWithValue("@DecisionsJson", decisionsJson);
                    cmd.Parameters.AddWithValue("@BSPUserID", "E2E-TESTER");
                    await cmd.ExecuteNonQueryAsync();
                }
                catch (SqlException ex)
                {
                    threwDoubleConfirmation = ex.Number == 54046;
                }
                Assert(threwDoubleConfirmation, "Double confirmation of an already confirmed batch was not rejected.");
            });

            // ----------------------------------------------------------------
            // 10. Test Manual Modification Conflict Protection (IsManuallyModified)
            // ----------------------------------------------------------------
            await RunTestAsync("10. Manual Modification Conflict Protection (IsManuallyModified = 1)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // The holiday on 2026-11-18 was imported by batch previewBatchId with IsManuallyModified = 0
                int importedHolidayId = 0;
                using (var cmd = new SqlCommand("SELECT HolidayID, IsManuallyModified FROM dbo.GP_Holidays WHERE HolidayDate = '2026-11-18';", con))
                {
                    using var r = await cmd.ExecuteReaderAsync();
                    Assert(await r.ReadAsync(), "Imported holiday on 2026-11-18 not found.");
                    importedHolidayId = Convert.ToInt32(r["HolidayID"]);
                    var manuallyModified = (bool)r["IsManuallyModified"];
                    Assert(!manuallyModified, "Expected IsManuallyModified = 0 on fresh import.");
                }

                // HR user edits this holiday manually via InsertOrUpdateHoliday
                using (var cmd = new SqlCommand("dbo.InsertOrUpdateHoliday", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "U");
                    cmd.Parameters.AddWithValue("@HolidayID", importedHolidayId);
                    cmd.Parameters.AddWithValue("@HolidayName", "E2E New Import Test Holiday (HR Custom Name)");
                    cmd.Parameters.AddWithValue("@HolidayDate", DateTime.ParseExact("2026-11-18", "yyyy-MM-dd", CultureInfo.InvariantCulture));
                    cmd.Parameters.AddWithValue("@HolidayType", "PUBLIC");
                    cmd.Parameters.AddWithValue("@BSPUserID", "HR-MANAGER");
                    cmd.Parameters.AddWithValue("@IPAddress", "127.0.0.1");
                    await cmd.ExecuteNonQueryAsync();
                }

                // Verify IsManuallyModified is now 1
                using (var cmd = new SqlCommand("SELECT IsManuallyModified FROM dbo.GP_Holidays WHERE HolidayID = @ID;", con))
                {
                    cmd.Parameters.AddWithValue("@ID", importedHolidayId);
                    var manuallyModified = Convert.ToBoolean(await cmd.ExecuteScalarAsync());
                    Assert(manuallyModified, "IsManuallyModified was not set to 1 after manual edit.");
                }

                // Create a new preview batch containing the same date 2026-11-18
                var itemsToPreview = new List<CbslParsedHolidayItem>
                {
                    new CbslParsedHolidayItem
                    {
                        RawDate = "2026-11-18",
                        NormalizedDate = "2026-11-18",
                        RawHolidayName = "E2E New Import Test Holiday",
                        NormalizedHolidayName = "E2E New Import Test Holiday",
                        RawClassification = "B. P.",
                        IsBankHoliday = true,
                        IsPublicHoliday = true,
                        IsMercantileHoliday = false,
                        DayOfWeekName = "Wednesday",
                        IsWeekend = false,
                        ExternalKey = "CSV:2026:2026-11-18:SYNC_RETEST"
                    }
                };

                using (var cmd = new SqlCommand("dbo.SaveHolidayImportBatchPreview", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@BatchCode", "CSV-2026-MANUAL-TEST");
                    cmd.Parameters.AddWithValue("@SourceMode", "CSV");
                    cmd.Parameters.AddWithValue("@SourceYear", 2026);
                    cmd.Parameters.AddWithValue("@ItemsJson", JsonSerializer.Serialize(itemsToPreview));
                    cmd.Parameters.AddWithValue("@BSPUserID", "E2E-TESTER");

                    using var ds = new DataSet();
                    using var da = new SqlDataAdapter(cmd);
                    da.Fill(ds);

                    var itemsTable = ds.Tables[1];
                    var status = itemsTable.Rows[0]["ItemStatus"].ToString();
                    var action = itemsTable.Rows[0]["SelectedAction"].ToString();

                    Assert(status == "MANUAL_CONFLICT", $"Expected ItemStatus 'MANUAL_CONFLICT', got '{status}'");
                    Assert(action == "SKIP", $"Expected SelectedAction 'SKIP' for manual conflict, got '{action}'");

                    Console.WriteLine($"   Verified MANUAL_CONFLICT protection: Status='{status}', DefaultAction='{action}'");
                }
            });

            // ----------------------------------------------------------------
            // 11. Test Leave Working-Day Calculation Integration
            // ----------------------------------------------------------------
            await RunTestAsync("11. Leave Working-Day Calculation Integration (dbo.CalculateLeaveRequestDays)", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Add a dedicated holiday on Wednesday 2026-11-25 and a half-day holiday on Thursday 2026-11-26
                int wednesdayHolId = 0;
                int thursdayHolId = 0;

                using (var cmd = new SqlCommand("dbo.InsertOrUpdateHoliday", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@HolidayCode", "TEST-LEAVE-CALC-WED");
                    cmd.Parameters.AddWithValue("@HolidayName", "Leave Calc Wed Full Day");
                    cmd.Parameters.AddWithValue("@HolidayDate", DateTime.ParseExact("2026-11-25", "yyyy-MM-dd", CultureInfo.InvariantCulture));
                    cmd.Parameters.AddWithValue("@HolidayType", "PUBLIC");
                    cmd.Parameters.AddWithValue("@IsHalfDay", false);
                    cmd.Parameters.AddWithValue("@BSPUserID", "E2E-TESTER");
                    using var r = await cmd.ExecuteReaderAsync();
                    await r.ReadAsync();
                    wednesdayHolId = Convert.ToInt32(r["HolidayID"]);
                }

                using (var cmd = new SqlCommand("dbo.InsertOrUpdateHoliday", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Action", "I");
                    cmd.Parameters.AddWithValue("@HolidayCode", "TEST-LEAVE-CALC-THU");
                    cmd.Parameters.AddWithValue("@HolidayName", "Leave Calc Thu Half Day");
                    cmd.Parameters.AddWithValue("@HolidayDate", DateTime.ParseExact("2026-11-26", "yyyy-MM-dd", CultureInfo.InvariantCulture));
                    cmd.Parameters.AddWithValue("@HolidayType", "PUBLIC");
                    cmd.Parameters.AddWithValue("@IsHalfDay", true);
                    cmd.Parameters.AddWithValue("@HalfDayPeriod", "FIRST_HALF");
                    cmd.Parameters.AddWithValue("@BSPUserID", "E2E-TESTER");
                    using var r = await cmd.ExecuteReaderAsync();
                    await r.ReadAsync();
                    thursdayHolId = Convert.ToInt32(r["HolidayID"]);
                }

                // Test 1: Normal working day (Tuesday 2026-11-24)
                using (var cmd = new SqlCommand("dbo.CalculateLeaveRequestDays", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@StartDate", "2026-11-24");
                    cmd.Parameters.AddWithValue("@EndDate", "2026-11-24");
                    cmd.Parameters.AddWithValue("@DayType", "FULL_DAY");

                    using var r = await cmd.ExecuteReaderAsync();
                    Assert(await r.ReadAsync(), "CalculateLeaveRequestDays did not return data.");
                    var workingDays = Convert.ToDecimal(r["WorkingDays"]);
                    Assert(workingDays == 1.00m, $"Expected 1.00 working day on normal Tuesday, got {workingDays}");
                }

                // Test 2: Weekend (Saturday 2026-11-28 to Sunday 2026-11-29)
                using (var cmd = new SqlCommand("dbo.CalculateLeaveRequestDays", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@StartDate", "2026-11-28");
                    cmd.Parameters.AddWithValue("@EndDate", "2026-11-29");
                    cmd.Parameters.AddWithValue("@DayType", "FULL_DAY");

                    using var r = await cmd.ExecuteReaderAsync();
                    Assert(await r.ReadAsync(), "CalculateLeaveRequestDays did not return data.");
                    var workingDays = Convert.ToDecimal(r["WorkingDays"]);
                    Assert(workingDays == 0.00m, $"Expected 0.00 working days on weekend, got {workingDays}");
                }

                // Test 3: Full-Day Holiday (Wednesday 2026-11-25)
                using (var cmd = new SqlCommand("dbo.CalculateLeaveRequestDays", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@StartDate", "2026-11-25");
                    cmd.Parameters.AddWithValue("@EndDate", "2026-11-25");
                    cmd.Parameters.AddWithValue("@DayType", "FULL_DAY");

                    using var r = await cmd.ExecuteReaderAsync();
                    Assert(await r.ReadAsync(), "CalculateLeaveRequestDays did not return data.");
                    var workingDays = Convert.ToDecimal(r["WorkingDays"]);
                    Assert(workingDays == 0.00m, $"Expected 0.00 working days on full holiday, got {workingDays}");
                }

                // Test 4: Half-Day Holiday (Thursday 2026-11-26) with FULL_DAY leave request
                using (var cmd = new SqlCommand("dbo.CalculateLeaveRequestDays", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@StartDate", "2026-11-26");
                    cmd.Parameters.AddWithValue("@EndDate", "2026-11-26");
                    cmd.Parameters.AddWithValue("@DayType", "FULL_DAY");

                    using var r = await cmd.ExecuteReaderAsync();
                    Assert(await r.ReadAsync(), "CalculateLeaveRequestDays did not return data.");
                    var workingDays = Convert.ToDecimal(r["WorkingDays"]);
                    Assert(workingDays == 0.50m, $"Expected 0.50 working days on half-day holiday, got {workingDays}");
                }

                // Test 5: Full week span Monday 2026-11-23 to Sunday 2026-11-29 (7 calendar days)
                // Mon (1.0), Tue (1.0), Wed (0.0 - Full Hol), Thu (0.5 - Half Hol), Fri (1.0), Sat (0.0 - Wknd), Sun (0.0 - Wknd)
                // Total expected working days = 1.0 + 1.0 + 0.0 + 0.5 + 1.0 = 3.50 working days!
                using (var cmd = new SqlCommand("dbo.CalculateLeaveRequestDays", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@StartDate", "2026-11-23");
                    cmd.Parameters.AddWithValue("@EndDate", "2026-11-29");
                    cmd.Parameters.AddWithValue("@DayType", "FULL_DAY");

                    using var r = await cmd.ExecuteReaderAsync();
                    Assert(await r.ReadAsync(), "CalculateLeaveRequestDays did not return data.");
                    var workingDays = Convert.ToDecimal(r["WorkingDays"]);
                    Assert(workingDays == 3.50m, $"Expected 3.50 working days for full week span with holidays, got {workingDays}");
                    Console.WriteLine($"   Leave calculation verified: 7-day span with 1 full holiday and 1 half holiday = {workingDays} working days.");
                }

                // Clean up leave calc test holidays
                using (var cmd = new SqlCommand("DELETE FROM dbo.GP_Holidays WHERE HolidayID IN (@H1, @H2);", con))
                {
                    cmd.Parameters.AddWithValue("@H1", wednesdayHolId);
                    cmd.Parameters.AddWithValue("@H2", thursdayHolId);
                    await cmd.ExecuteNonQueryAsync();
                }
            });

            // ----------------------------------------------------------------
            // 12. Test Audit Trail & Import History Retrieval
            // ----------------------------------------------------------------
            await RunTestAsync("12. Audit Trail Logging & Import History Retrieval", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Check AuditTrail records
                using (var cmd = new SqlCommand(@"
                    SELECT COUNT(*)
                    FROM dbo.AuditTrail
                    WHERE TableName IN ('GP_Holidays', 'GP_HolidayImportBatches');", con))
                {
                    var count = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(count >= 3, $"Expected >= 3 audit trail records for holiday actions, got {count}");
                    Console.WriteLine($"   Verified {count} AuditTrail records for Holiday actions.");
                }

                // Check dbo.GetHolidayImportHistory
                using (var cmd = new SqlCommand("dbo.GetHolidayImportHistory", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.Parameters.AddWithValue("@Year", 2026);
                    cmd.Parameters.AddWithValue("@Limit", 10);

                    using var r = await cmd.ExecuteReaderAsync();
                    Assert(await r.ReadAsync(), "GetHolidayImportHistory returned 0 batches.");
                    var batchCode = r["BatchCode"].ToString();
                    var status = r["Status"].ToString();
                    Console.WriteLine($"   Latest historical batch: Code='{batchCode}', Status='{status}'");
                }
            });

            // ----------------------------------------------------------------
            // 13. Post-Deployment Integrity Checks & Test Cleanup
            // ----------------------------------------------------------------
            await RunTestAsync("13. Post-Deployment Integrity Checks & Test Cleanup", async () =>
            {
                using var con = new SqlConnection(connectionString);
                await con.OpenAsync();

                // Clean up all E2E test-generated records in GP_Holidays
                using (var cleanHolidays = new SqlCommand(@"
                    DELETE FROM dbo.GP_Holidays 
                    WHERE HolidayCode LIKE 'TEST-E2E-HOL-%'
                       OR HolidayName LIKE 'E2E %'
                       OR HolidayCode LIKE 'TEST-LEAVE-CALC-%';", con))
                {
                    var deletedHols = await cleanHolidays.ExecuteNonQueryAsync();
                    Console.WriteLine($"   Cleaned up {deletedHols} test records from GP_Holidays.");
                }

                // Clean up test batches
                using (var cleanBatches = new SqlCommand(@"
                    DELETE FROM dbo.GP_HolidayImportBatches
                    WHERE BatchCode LIKE 'CSV-2026-%' OR BatchCode LIKE 'IND-2026-%' OR BatchCode LIKE 'CBSL-2026-%';", con))
                {
                    var deletedBatches = await cleanBatches.ExecuteNonQueryAsync();
                    Console.WriteLine($"   Cleaned up {deletedBatches} test batches from GP_HolidayImportBatches.");
                }

                // Verify no open transactions
                using (var cmd = new SqlCommand("SELECT @@TRANCOUNT;", con))
                {
                    var tranCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                    Assert(tranCount == 0, $"Open transaction detected! @@TRANCOUNT = {tranCount}");
                }

                // Final count check
                int finalHolidayCount = 0;
                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM dbo.GP_Holidays;", con))
                {
                    finalHolidayCount = Convert.ToInt32(await cmd.ExecuteScalarAsync());
                }

                Console.WriteLine($"   Final GP_Holidays count: {finalHolidayCount} (Baseline was {initialHolidayCount})");
            });
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"CRITICAL UNHANDLED EXCEPTION IN VERIFIER: {ex.Message}\n{ex.StackTrace}");
            Console.ResetColor();
            return 1;
        }

        Console.WriteLine("==================================================================");
        Console.WriteLine($"Verification Summary: {_passedCount} Passed, {_failedCount} Failed");
        Console.WriteLine("==================================================================");

        if (_failures.Count > 0)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("Failures:");
            foreach (var f in _failures)
            {
                Console.WriteLine($"  - {f}");
            }
            Console.ResetColor();
            return 1;
        }

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("HOLIDAY DEPLOYMENT AND ALL END-TO-END VERIFICATIONS PASSED.");
        Console.ResetColor();
        return 0;
    }

    private static async Task RunTestAsync(string testName, Func<Task> testAction)
    {
        try
        {
            await testAction();
            _passedCount++;
            Console.WriteLine($"[PASS] {testName}");
        }
        catch (Exception ex)
        {
            _failedCount++;
            _failures.Add($"{testName}: {ex.Message}");
            Console.WriteLine($"[FAIL] {testName}: {ex.Message}");
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new Exception($"Assertion failed: {message}");
    }

    private static async Task ExecuteSqlScriptBatchesAsync(SqlConnection con, string scriptPath)
    {
        var content = await File.ReadAllTextAsync(scriptPath);

        // Split by lines that match GO (with optional leading/trailing spaces and optional count)
        var batches = Regex.Split(content, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase);

        foreach (var rawBatch in batches)
        {
            var batch = rawBatch.Trim();
            if (string.IsNullOrWhiteSpace(batch))
                continue;

            // Strip USE statements if necessary, but with local connection to GroupProject it is safe
            using var cmd = new SqlCommand(batch, con);
            cmd.CommandTimeout = 60;
            await cmd.ExecuteNonQueryAsync();
        }
    }
}

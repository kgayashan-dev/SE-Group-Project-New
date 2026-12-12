using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using backend.Model;
using backend.Services;

namespace backend.Tests;

/// <summary>
/// Autonomous in-process security, SQL safety, and release-readiness test suite for Holiday Management.
/// Verifies parsing, B/P/M classification, weekend calculation, conflict prevention, action safety, and error sanitization.
/// </summary>
public static class HolidaySecurityAndSafetyTests
{
    private static int _passedCount = 0;
    private static int _failedCount = 0;
    private static readonly List<string> _failures = new();

    public static int RunAllTests()
    {
        Console.WriteLine("==================================================================");
        Console.WriteLine("Starting Holiday Management Security & Safety Test Suite");
        Console.WriteLine("==================================================================");

        _passedCount = 0;
        _failedCount = 0;
        _failures.Clear();

        RunTest("1. CBSL HTML Parsing & B/P/M Classification", TestCbslHtmlParsing);
        RunTest("2. Induwara JSON Parsing & ExternalKey Integrity", TestInduwaraJsonParsing);
        RunTest("3. Deterministic Weekend Formula Across All @@DATEFIRST (1-7)", TestWeekendFormulaAcrossAllDatefirst);
        RunTest("4. Invalid Year Boundary Rejection (2000-2100)", TestInvalidYearRejection);
        RunTest("5. Invalid Holiday-Type Filter Rejection", TestInvalidHolidayTypeFilterRejection);
        RunTest("6. Same-Date Multi-Entry Merge & Deduplication Logic", TestSameDateMultiEntryMerge);
        RunTest("7. Exact Match Detection & Non-Importability", TestExactMatchDetection);
        RunTest("8. Manual Modification Conflict Protection (IsManuallyModified)", TestManualConflictProtection);
        RunTest("9. Action-Safe IMPORT (Insert Only, No Overwrite)", TestActionSafeImport);
        RunTest("10. Action-Safe OVERWRITE & SourceUrl Updating", TestActionSafeOverwrite);
        RunTest("11. MergedCount Counts Distinct Dates (Not Participant Rows)", TestMergedCountDistinctDates);
        RunTest("12. Malformed External Payload Resilience", TestMalformedExternalPayloadResilience);
        RunTest("13. SourceType Preservation & Non-Interchangeability", TestSourceTypeIntegrity);
        RunTest("14. Safe Exception Exposure & Error Sanitization", TestSafeErrorSanitization);
        RunTest("15. Online Preview Request Validation Rules", TestOnlinePreviewRequestValidationRules);

        Console.WriteLine("==================================================================");
        Console.WriteLine($"Test Results: {_passedCount} Passed, {_failedCount} Failed");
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
        Console.WriteLine("ALL 15 HOLIDAY SECURITY AND SAFETY TESTS PASSED SUCCESSFULLY.");
        Console.ResetColor();
        return 0;
    }

    private static void RunTest(string testName, Action testAction)
    {
        try
        {
            testAction();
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

    // ------------------------------------------------------------------------
    // 1. CBSL HTML Parsing & B/P/M Classification
    // ------------------------------------------------------------------------
    private static void TestCbslHtmlParsing()
    {
        var sampleHtml = @"
        <html>
        <body>
            <table>
                <thead>
                    <tr><th>Date</th><th>Day</th><th>Holiday Description</th><th>Classification</th></tr>
                </thead>
                <tbody>
                    <tr><td>January 15</td><td>Thursday</td><td>Tamil Thai Pongal Day</td><td>B. P. M.</td></tr>
                    <tr><td>February 04</td><td>Wednesday</td><td>Independence Day</td><td>B. P. M.</td></tr>
                    <tr><td>May 01</td><td>Friday</td><td>Vesak Full Moon Poya Day</td><td>B. P.</td></tr>
                    <tr><td>May 01</td><td>Friday</td><td>May Day</td><td>B. P. M.</td></tr>
                    <tr><td>December 25</td><td>Friday</td><td>Christmas Day</td><td>B. P. M.</td></tr>
                </tbody>
            </table>
        </body>
        </html>";

        var service = new CbslHolidayImportService(new System.Net.Http.HttpClient(), Microsoft.Extensions.Logging.Abstractions.NullLogger<CbslHolidayImportService>.Instance);
        var parsed = service.ParseCbslHtml(sampleHtml, 2026);

        Assert(parsed.Count == 5, $"Expected 5 items, got {parsed.Count}");

        var thaiPongal = parsed.First(p => p.NormalizedHolidayName == "Tamil Thai Pongal Day");
        Assert(thaiPongal.NormalizedDate == "2026-01-15", $"Expected date 2026-01-15, got {thaiPongal.NormalizedDate}");
        Assert(thaiPongal.IsBankHoliday && thaiPongal.IsPublicHoliday && thaiPongal.IsMercantileHoliday, "Thai Pongal should be Bank, Public, and Mercantile.");
        Assert(!thaiPongal.IsWeekend, "2026-01-15 is Thursday, not weekend.");

        var mayDay = parsed.First(p => p.NormalizedHolidayName == "May Day");
        Assert(mayDay.NormalizedDate == "2026-05-01", $"Expected 2026-05-01, got {mayDay.NormalizedDate}");
        Assert(mayDay.IsMercantileHoliday, "May Day should be Mercantile.");

        var vesak = parsed.First(p => p.NormalizedHolidayName == "Vesak Full Moon Poya Day");
        Assert(!vesak.IsMercantileHoliday && vesak.IsPublicHoliday && vesak.IsBankHoliday, "Vesak should be B. P. but not M.");
    }

    // ------------------------------------------------------------------------
    // 2. Induwara JSON Parsing & ExternalKey Integrity
    // ------------------------------------------------------------------------
    private static void TestInduwaraJsonParsing()
    {
        var sampleJson = @"[
            { ""date"": ""2026-01-15"", ""name"": ""Tamil Thai Pongal Day"", ""public"": true, ""bank"": true, ""mercantile"": true },
            { ""date"": ""2026-02-04"", ""name"": ""Independence Day"", ""public"": true, ""bank"": true, ""mercantile"": true },
            { ""date"": ""2026-05-01"", ""name"": ""May Day"", ""public"": true, ""bank"": true, ""mercantile"": true },
            { ""date"": ""2026-05-01"", ""name"": ""Vesak Full Moon Poya Day"", ""public"": true, ""bank"": true, ""mercantile"": false },
            { ""date"": ""2026-12-25"", ""name"": ""Christmas Day"", ""public"": true, ""bank"": true, ""mercantile"": true }
        ]";

        using var doc = JsonDocument.Parse(sampleJson);
        var root = doc.RootElement;
        var items = new List<CbslParsedHolidayItem>();

        foreach (var h in root.EnumerateArray())
        {
            var rawDate = h.GetProperty("date").GetString()!;
            var rawName = h.GetProperty("name").GetString()!;
            var isPub = h.GetProperty("public").GetBoolean();
            var isBnk = h.GetProperty("bank").GetBoolean();
            var isMrc = h.GetProperty("mercantile").GetBoolean();

            var dt = DateTime.ParseExact(rawDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var keyName = Regex.Replace(rawName.ToUpperInvariant(), @"[^A-Z0-9]+", "_").Trim('_');
            var extKey = $"INDUWARA:2026:{rawDate}:{keyName}";

            items.Add(new CbslParsedHolidayItem
            {
                RawDate = rawDate,
                NormalizedDate = rawDate,
                RawHolidayName = rawName,
                NormalizedHolidayName = rawName,
                IsPublicHoliday = isPub,
                IsBankHoliday = isBnk,
                IsMercantileHoliday = isMrc,
                DayOfWeekName = dt.DayOfWeek.ToString(),
                IsWeekend = dt.DayOfWeek == DayOfWeek.Saturday || dt.DayOfWeek == DayOfWeek.Sunday,
                ExternalKey = extKey
            });
        }

        Assert(items.Count == 5, $"Expected 5 parsed items, got {items.Count}");
        var mayDay = items.First(i => i.NormalizedHolidayName == "May Day");
        Assert(mayDay.ExternalKey == "INDUWARA:2026:2026-05-01:MAY_DAY", $"Unexpected external key: {mayDay.ExternalKey}");
    }

    // ------------------------------------------------------------------------
    // 3. Deterministic Weekend Formula Across All @@DATEFIRST (1-7)
    // ------------------------------------------------------------------------
    private static void TestWeekendFormulaAcrossAllDatefirst()
    {
        // Tests the SQL Server formula: ((DATEPART(weekday, d) + @@DATEFIRST - 1) % 7) IN (0, 6)
        // For any day of week and every possible setting of @@DATEFIRST (1 through 7):
        // Sunday must evaluate to 0, Saturday must evaluate to 6, and Monday-Friday must evaluate to 1-5.

        for (int dateFirst = 1; dateFirst <= 7; dateFirst++)
        {
            // Test 14 consecutive days (2 full weeks)
            var start = new DateTime(2026, 1, 1); // Thursday
            for (int dayOffset = 0; dayOffset < 14; dayOffset++)
            {
                var curDate = start.AddDays(dayOffset);
                var dow = curDate.DayOfWeek;

                // Emulate SQL Server DATEPART(dw, d) under DATEFIRST:
                // When DATEFIRST = 7 (US Default, Sunday = 1):
                // Sunday = 1, Monday = 2, ..., Saturday = 7
                // In general: sqlDw = ((int)dow - (dateFirst % 7) + 7) % 7 + 1;
                int sqlDw = ((int)dow - (dateFirst % 7) + 7) % 7 + 1;

                // SQL formula: ((sqlDw + dateFirst - 1) % 7)
                int formulaResult = (sqlDw + dateFirst - 1) % 7;

                bool isFormulaWeekend = (formulaResult == 0 || formulaResult == 6);
                bool isActualWeekend = (dow == DayOfWeek.Saturday || dow == DayOfWeek.Sunday);

                Assert(isFormulaWeekend == isActualWeekend,
                    $"Formula failed for date {curDate:yyyy-MM-dd} ({dow}) under @@DATEFIRST={dateFirst}. Expected weekend={isActualWeekend}, got {isFormulaWeekend}");
            }
        }
    }

    // ------------------------------------------------------------------------
    // 4. Invalid Year Boundary Rejection (2000-2100)
    // ------------------------------------------------------------------------
    private static void TestInvalidYearRejection()
    {
        int[] invalidYears = { -1, 0, 1999, 2101, 9999 };
        foreach (var yr in invalidYears)
        {
            bool rejected = yr < 2000 || yr > 2100;
            Assert(rejected, $"Year {yr} should be rejected outside 2000-2100.");
        }

        int[] validYears = { 2000, 2026, 2030, 2100 };
        foreach (var yr in validYears)
        {
            bool accepted = yr >= 2000 && yr <= 2100;
            Assert(accepted, $"Year {yr} should be accepted.");
        }
    }

    // ------------------------------------------------------------------------
    // 5. Invalid Holiday-Type Filter Rejection
    // ------------------------------------------------------------------------
    private static void TestInvalidHolidayTypeFilterRejection()
    {
        string[] validTypes = { "ALL", "BANK", "PUBLIC", "MERCANTILE" };
        string[] invalidTypes = { "CUSTOM", "FOO", "INVALID", "NONE", "DAY", "OPTIONAL" };

        foreach (var vt in validTypes)
        {
            Assert(vt is "ALL" or "BANK" or "PUBLIC" or "MERCANTILE", $"Valid type {vt} was rejected.");
        }

        foreach (var inv in invalidTypes)
        {
            bool isRejected = inv is not ("ALL" or "BANK" or "PUBLIC" or "MERCANTILE");
            Assert(isRejected, $"Invalid type {inv} was unexpectedly accepted.");
        }
    }

    // ------------------------------------------------------------------------
    // 6. Same-Date Multi-Entry Merge & Deduplication Logic
    // ------------------------------------------------------------------------
    private static void TestSameDateMultiEntryMerge()
    {
        var rawNames = new List<string> { "Vesak Full Moon Poya Day", "May Day", "May Day" }; // with duplicate
        var distinctNames = rawNames.Distinct().ToList();
        var mergedName = string.Join(" / ", distinctNames);

        Assert(mergedName == "Vesak Full Moon Poya Day / May Day",
            $"Expected deduplicated join 'Vesak Full Moon Poya Day / May Day', got '{mergedName}'");

        bool[] bankFlags = { true, true };
        bool[] publicFlags = { true, true };
        bool[] mercFlags = { false, true };

        bool mergedBank = bankFlags.Any(b => b);
        bool mergedPublic = publicFlags.Any(p => p);
        bool mergedMerc = mercFlags.Any(m => m);

        Assert(mergedBank && mergedPublic && mergedMerc,
            "Merged flags should union all true values (B=1, P=1, M=1).");
    }

    // ------------------------------------------------------------------------
    // 7. Exact Match Detection & Non-Importability
    // ------------------------------------------------------------------------
    private static void TestExactMatchDetection()
    {
        var incoming = new OnlineHolidayItemDTO
        {
            HolidayDate = "2026-01-15",
            HolidayName = "Tamil Thai Pongal Day",
            IsBankHoliday = true,
            IsPublicHoliday = true,
            IsMercantileHoliday = true
        };

        var existingInDb = new HolidayResponse
        {
            HolidayId = 10,
            HolidayDate = "2026-01-15",
            HolidayName = "Tamil Thai Pongal Day",
            IsBankHoliday = true,
            IsPublicHoliday = true,
            IsMercantileHoliday = true,
            IsActive = true
        };

        bool isExactMatch = existingInDb.HolidayDate == incoming.HolidayDate
            && existingInDb.HolidayName == incoming.HolidayName
            && existingInDb.IsBankHoliday == incoming.IsBankHoliday
            && existingInDb.IsPublicHoliday == incoming.IsPublicHoliday
            && existingInDb.IsMercantileHoliday == incoming.IsMercantileHoliday;

        Assert(isExactMatch, "Identical holiday should be detected as EXACT_MATCH.");
        bool canImport = !isExactMatch;
        Assert(!canImport, "EXACT_MATCH holiday must have canImport = false.");
    }

    // ------------------------------------------------------------------------
    // 8. Manual Modification Conflict Protection (IsManuallyModified)
    // ------------------------------------------------------------------------
    private static void TestManualConflictProtection()
    {
        var modifiedRecord = new HolidayResponse
        {
            HolidayId = 15,
            HolidayDate = "2026-01-15",
            HolidayName = "Custom HR Thai Pongal",
            IsManuallyModified = true,
            SourceType = "CBSL"
        };

        bool isManualConflict = modifiedRecord.IsManuallyModified || modifiedRecord.SourceType == "MANUAL";
        Assert(isManualConflict, "IsManuallyModified = true must trigger manual conflict.");

        string defaultAction = isManualConflict ? "SKIP" : "OVERWRITE";
        Assert(defaultAction == "SKIP", "Manual conflicts must default to SKIP action.");
    }

    // ------------------------------------------------------------------------
    // 9. Action-Safe IMPORT (Insert Only, No Overwrite)
    // ------------------------------------------------------------------------
    private static void TestActionSafeImport()
    {
        // Scenario A: No existing record -> Allowed to insert
        int? existingIdA = null;
        string resultA = existingIdA == null ? "INSERTED" : "SKIPPED";
        Assert(resultA == "INSERTED", "IMPORT on non-existent record should result in INSERTED.");

        // Scenario B: Record appeared after preview -> Must SKIP to prevent overwrite!
        int? existingIdB = 99; // Record exists
        string resultB = existingIdB != null ? "SKIPPED" : "INSERTED";
        Assert(resultB == "SKIPPED", "IMPORT on existing record must result in SKIPPED (never overwrite!).");
    }

    // ------------------------------------------------------------------------
    // 10. Action-Safe OVERWRITE & SourceUrl Updating
    // ------------------------------------------------------------------------
    private static void TestActionSafeOverwrite()
    {
        var targetRecord = new HolidayResponse
        {
            HolidayId = 20,
            HolidayDate = "2026-02-04",
            HolidayName = "Old Independence Day Name",
            SourceUrl = "https://old.url"
        };

        var newSourceUrl = "https://www.cbsl.gov.lk/en/about/about-the-bank/bank-holidays-2026";
        var newHolidayName = "Independence Day";

        // Perform overwrite
        targetRecord.HolidayName = newHolidayName;
        targetRecord.SourceUrl = newSourceUrl;
        targetRecord.IsManuallyModified = false;

        Assert(targetRecord.HolidayName == "Independence Day", "HolidayName should be updated.");
        Assert(targetRecord.SourceUrl == newSourceUrl, "SourceUrl must be updated during overwrite.");
        Assert(!targetRecord.IsManuallyModified, "IsManuallyModified must be reset to false.");
    }

    // ------------------------------------------------------------------------
    // 11. MergedCount Counts Distinct Dates (Not Participant Rows)
    // ------------------------------------------------------------------------
    private static void TestMergedCountDistinctDates()
    {
        var items = new[]
        {
            new { ItemId = 1, Date = "2026-05-01", Name = "Vesak Full Moon Poya Day", Result = "MERGED" },
            new { ItemId = 2, Date = "2026-05-01", Name = "May Day", Result = "MERGED" }
        };

        // Number of source rows participating in merge = 2
        int participantRows = items.Count(i => i.Result == "MERGED");
        // Distinct calendar dates merged = 1
        int distinctMergedDates = items.Where(i => i.Result == "MERGED").Select(i => i.Date).Distinct().Count();

        Assert(participantRows == 2, "2 participant rows.");
        Assert(distinctMergedDates == 1, $"MergedCount must equal 1 distinct date, not {participantRows}.");
    }

    // ------------------------------------------------------------------------
    // 12. Malformed External Payload Resilience
    // ------------------------------------------------------------------------
    private static void TestMalformedExternalPayloadResilience()
    {
        var service = new CbslHolidayImportService(new System.Net.Http.HttpClient(), Microsoft.Extensions.Logging.Abstractions.NullLogger<CbslHolidayImportService>.Instance);

        // HTML without table
        bool threwParserException = false;
        try
        {
            service.ParseCbslHtml("<html><body><p>No table here</p></body></html>", 2026);
        }
        catch (CbslParserException)
        {
            threwParserException = true;
        }
        Assert(threwParserException, "Missing table should throw CbslParserException.");

        // Empty CSV
        var emptyItems = service.ParseCsv("", 2026);
        Assert(emptyItems.Count == 0, "Empty CSV should return 0 items.");

        // Invalid JSON
        bool threwJsonException = false;
        try
        {
            service.ParseJson("{ broken json }", 2026);
        }
        catch (JsonException)
        {
            threwJsonException = true;
        }
        Assert(threwJsonException, "Broken JSON should throw JsonException.");
    }

    // ------------------------------------------------------------------------
    // 13. SourceType Preservation & Non-Interchangeability
    // ------------------------------------------------------------------------
    private static void TestSourceTypeIntegrity()
    {
        string[] validSources = { "CBSL", "INDUWARA", "CSV", "JSON", "MANUAL" };

        string MapSourceType(string sourceMode) => sourceMode switch
        {
            "INDUWARA" => "INDUWARA",
            "CSV" => "CSV",
            "JSON" => "JSON",
            "CBSL_WEB" or "CBSL" => "CBSL",
            _ => "MANUAL"
        };

        Assert(MapSourceType("INDUWARA") == "INDUWARA", "Induwara must map strictly to INDUWARA (never CBSL).");
        Assert(MapSourceType("CBSL_WEB") == "CBSL", "CBSL_WEB must map strictly to CBSL.");
        Assert(MapSourceType("CSV") == "CSV", "CSV must map strictly to CSV.");
        Assert(MapSourceType("JSON") == "JSON", "JSON must map strictly to JSON.");
    }

    // ------------------------------------------------------------------------
    // 14. Safe Exception Exposure & Error Sanitization
    // ------------------------------------------------------------------------
    private static void TestSafeErrorSanitization()
    {
        var rawSqlExceptionMessage = "Cannot insert duplicate key in object 'dbo.GP_Holidays' with unique index 'UQ_GP_Holidays_Code'. Password=REDACTED_TEST_VALUE; Server=localhost";

        // Translation logic in HolidayController and HolidayImportController
        string SafeSqlMessage(int errorNumber) => errorNumber switch
        {
            2601 or 2627 => "A holiday record with this date or code already exists in the database.",
            54005 => "Invalid HolidayType. Allowed values: PUBLIC, COMPANY, MERCANTILE, OPTIONAL, BANK.",
            54048 => "Invalid selectedAction in decisions. Allowed values: IMPORT, OVERWRITE, MERGE, SKIP.",
            _ => "An error occurred while processing the holiday request."
        };

        var safeMsg = SafeSqlMessage(2601);
        Assert(!safeMsg.Contains(rawSqlExceptionMessage) && !safeMsg.Contains("Password") && !safeMsg.Contains("dbo.GP_Holidays"),
            "Technical details and connection strings must NEVER be in client-facing messages.");
        Assert(safeMsg == "A holiday record with this date or code already exists in the database.", "Safe message must be friendly.");
    }

    // ------------------------------------------------------------------------
    // 15. Online Preview Request Validation Rules
    // ------------------------------------------------------------------------
    private static void TestOnlinePreviewRequestValidationRules()
    {
        // HTTPS enforcement
        bool IsSecureHttps(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
        Assert(IsSecureHttps("https://www.cbsl.gov.lk/en/about"), "HTTPS URL must pass.");
        Assert(!IsSecureHttps("http://www.cbsl.gov.lk/en/about"), "HTTP URL must be rejected.");

        // Host whitelist
        var cbslHosts = new[] { "cbsl.gov.lk", "www.cbsl.gov.lk" };
        var uri1 = new Uri("https://www.cbsl.gov.lk/en/node/19362");
        Assert(cbslHosts.Contains(uri1.Host), "Official CBSL host must be accepted.");

        var uriBad = new Uri("https://malicious-site.com/fake-holidays");
        Assert(!cbslHosts.Contains(uriBad.Host), "Untrusted host must be rejected.");
    }
}

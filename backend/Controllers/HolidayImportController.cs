using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using backend.HelperClasses;
using backend.Model;
using backend.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace backend.Controllers;

[Route("api/[controller]")]
[ApiController]
// Handles holiday import API requests, validation, and responses.
public class HolidayImportController : ControllerBase
{
    private readonly DBAccess _dba;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly APIHelper _apiHelper;
    private readonly CbslHolidayImportService _cbslService;
    private readonly InduwaraHolidayService _induwaraService;
    private readonly ILogger<HolidayImportController> _logger;

    public HolidayImportController(
        DBAccess dba,
        IHttpContextAccessor httpContextAccessor,
        APIHelper apiHelper,
        CbslHolidayImportService cbslService,
        InduwaraHolidayService induwaraService,
        ILogger<HolidayImportController> logger)
    {
        _dba = dba;
        _httpContextAccessor = httpContextAccessor;
        _apiHelper = apiHelper;
        _cbslService = cbslService;
        _induwaraService = induwaraService;
        _logger = logger;
    }

    /// <summary>
    /// Translates database errors into safe client-facing messages.
    /// </summary>
    private IActionResult HandleSqlException(SqlException ex, string operationName)
    {
        _logger.LogError(ex, "SQL error in HolidayImportController.{Operation}: Code {Number}, Message: {Message}", operationName, ex.Number, ex.Message);

        switch (ex.Number)
        {
            case 54040:
                return BadRequest(new { message = "SourceYear must be a valid four-digit calendar year (2000-2100)." });
            case 54041:
            case 54044:
                return BadRequest(new { message = "User context is required." });
            case 54042:
                return BadRequest(new { message = "Invalid preview items payload." });
            case 54043:
            case 54047:
                return BadRequest(new { message = "Valid BatchID is required." });
            case 54045:
                return NotFound(new { message = "Holiday import batch not found." });
            case 54046:
                return Conflict(new { message = "Only batches in 'PREVIEWED' status can be confirmed." });
            case 54048:
                return BadRequest(new { message = "Invalid selectedAction in decisions. Allowed values: IMPORT, OVERWRITE, MERGE, SKIP." });
            case 2601:
            case 2627:
                return Conflict(new { message = "A holiday record with this date or code already exists in the database." });
            default:
                return StatusCode(500, new { message = "An error occurred while processing the holiday import request." });
        }
    }

    // Handles the generic exception workflow.
    private IActionResult HandleGenericException(Exception ex, string operationName)
    {
        _logger.LogError(ex, "Unexpected error in HolidayImportController.{Operation}: {Message}", operationName, ex.Message);
        return StatusCode(500, new { message = "An unexpected error occurred while processing the holiday import request." });
    }

    /// <summary>
    /// POST HolidayImport/GetOnlineHolidays
    /// Primary endpoint for live Sri Lankan holiday retrieval.
    /// Priority 1: Official CBSL webpage (cbsl.gov.lk)
    /// Priority 2: Induwara Holidays gazetted API (induwara.lk) fallback
    /// Compares retrieved holidays against dbo.GP_Holidays and assigns conflict/import status without saving to database.
    /// AccessID: 4005 (Holiday Management)
    /// </summary>
    [HttpPost("GetOnlineHolidays")]
    public async Task<IActionResult> GetOnlineHolidays([FromBody] GetOnlineHolidaysRequest request)
    {
        var accessList = new[] { 4005 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Holiday Management." });if (request == null || request.Year < 2000 || request.Year > 2100)
            return BadRequest(new { message = "Invalid year specified. Please specify a year between 2000 and 2100." });

        string requestedType = (request.HolidayType ?? "ALL").Trim().ToUpperInvariant();
        if (requestedType is not ("ALL" or "BANK" or "PUBLIC" or "MERCANTILE"))
        {
            return BadRequest(new { message = "Invalid holiday type filter. Allowed values: ALL, BANK, PUBLIC, MERCANTILE." });
        }

        var attempts = new List<HolidaySourceAttempt>();
        List<CbslParsedHolidayItem> rawItems = new();
        string activeSource = "CBSL";
        string activeSourceName = "Central Bank of Sri Lanka";
        string activeSourceUrl = string.Empty;
        string? lastVerified = null;
        bool isFallback = false;
        bool officialSourceUnavailable = false;

        var cancellationToken = HttpContext.RequestAborted;
        var preferInduwara = !string.Equals(request.PreferredSource, "CBSL", StringComparison.OrdinalIgnoreCase);

        if (preferInduwara)
        {
            // --------------------------------------------------------------------
            // PRIORITY 1: INDUWARA GAZETTED HOLIDAYS API (Fast, Reliable REST API)
            // --------------------------------------------------------------------
            try
            {
                var induResult = await _induwaraService.FetchHolidaysAsync(request.Year, cancellationToken);
                attempts.Add(induResult.Attempt);

                if (induResult.Success && induResult.Holidays.Count >= 5)
                {
                    rawItems = induResult.Holidays;
                    activeSource = "INDUWARA";
                    activeSourceName = "induwara.lk — Sri Lankan gazetted holiday API";
                    activeSourceUrl = induResult.SourceUrl;
                    lastVerified = induResult.LastVerified;
                    isFallback = false;
                    officialSourceUnavailable = false;
                    _logger.LogInformation("Successfully retrieved {Count} holidays from preferred Induwara source for {Year}", rawItems.Count, request.Year);
                }
                else
                {
                    _logger.LogWarning("Induwara retrieval did not return sufficient data for {Year}. Invoking CBSL fallback.", request.Year);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Unexpected error attempting Induwara retrieval for {Year}", request.Year);
            }

            // Fallback to CBSL if Induwara failed
            if (rawItems.Count == 0)
            {
                try
                {
                    var cbslResult = await _cbslService.FetchAndParseAsync(request.Year, cancellationToken);
                    attempts.AddRange(cbslResult.Attempts);

                    if (cbslResult.Success && cbslResult.Holidays.Count >= 5)
                    {
                        rawItems = cbslResult.Holidays;
                        activeSource = "CBSL";
                        activeSourceName = "Central Bank of Sri Lanka";
                        activeSourceUrl = cbslResult.SourceUrl ?? string.Empty;
                        isFallback = true;
                        officialSourceUnavailable = false;
                        _logger.LogInformation("Successfully retrieved {Count} holidays from CBSL fallback for {Year}", rawItems.Count, request.Year);
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Unexpected error attempting CBSL fallback for {Year}", request.Year);
                }
            }
        }
        else
        {
            // --------------------------------------------------------------------
            // PRIORITY 1: OFFICIAL CBSL WEBPAGE
            // --------------------------------------------------------------------
            try
            {
                var cbslResult = await _cbslService.FetchAndParseAsync(request.Year, cancellationToken);
                attempts.AddRange(cbslResult.Attempts);

                if (cbslResult.Success && cbslResult.Holidays.Count >= 5)
                {
                    rawItems = cbslResult.Holidays;
                    activeSource = "CBSL";
                    activeSourceName = "Central Bank of Sri Lanka";
                    activeSourceUrl = cbslResult.SourceUrl ?? string.Empty;
                    isFallback = false;
                    officialSourceUnavailable = false;
                    _logger.LogInformation("Successfully retrieved {Count} holidays from official CBSL source for {Year}", rawItems.Count, request.Year);
                }
                else
                {
                    _logger.LogWarning("Official CBSL retrieval did not return sufficient data for {Year}. Invoking Induwara fallback.", request.Year);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Unexpected error attempting CBSL retrieval for {Year}", request.Year);
            }

            // Fallback to Induwara if CBSL failed
            if (rawItems.Count == 0)
            {
                officialSourceUnavailable = true;
                try
                {
                    var induResult = await _induwaraService.FetchHolidaysAsync(request.Year, cancellationToken);
                    attempts.Add(induResult.Attempt);

                    if (induResult.Success && induResult.Holidays.Count >= 5)
                    {
                        rawItems = induResult.Holidays;
                        activeSource = "INDUWARA";
                        activeSourceName = "induwara.lk — Sri Lankan gazetted holiday API";
                        activeSourceUrl = induResult.SourceUrl;
                        lastVerified = induResult.LastVerified;
                        isFallback = true;
                        _logger.LogInformation("Successfully retrieved {Count} holidays from Induwara fallback source for {Year}", rawItems.Count, request.Year);
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Unexpected error attempting Induwara fallback for {Year}", request.Year);
                }
            }
        }

        // --------------------------------------------------------------------
        // PRIORITY 3: BOTH ONLINE SOURCES FAILED
        // --------------------------------------------------------------------
        if (rawItems.Count == 0)
        {
            return StatusCode(502, new GetOnlineHolidaysResponse
            {
                Success = false,
                Year = request.Year,
                HolidayType = requestedType,
                Source = "NONE",
                SourceName = "All online sources unavailable",
                SourceUrl = string.Empty,
                IsFallback = true,
                OfficialSourceUnavailable = true,
                TotalInSource = 0,
                Holidays = new List<OnlineHolidayItemDTO>(),
                Attempts = attempts,
                Message = "Official CBSL website and the gazetted holiday fallback source were both unavailable. Please use the CSV/JSON file upload option below."
            });
        }

        // --------------------------------------------------------------------
        // COMPARE RETRIEVED ITEMS WITH EXISTING dbo.GP_Holidays RECORDS
        // --------------------------------------------------------------------
        var existingHolidays = FetchExistingCalendarHolidays(request.Year);

        // Count occurrences of dates within the retrieved set (to flag MERGE_REQUIRED for same-date holidays)
        var dateCounts = rawItems
            .Where(i => !string.IsNullOrEmpty(i.NormalizedDate))
            .GroupBy(i => i.NormalizedDate!)
            .ToDictionary(g => g.Key, g => g.Count());

        var analyzedHolidays = new List<OnlineHolidayItemDTO>();

        foreach (var item in rawItems)
        {
            if (string.IsNullOrEmpty(item.NormalizedDate))
                continue;

            var dateStr = item.NormalizedDate;
            bool isWeekend = item.IsWeekend;
            int sameDateCount = dateCounts.TryGetValue(dateStr, out var c) ? c : 1;

            // Find matching existing holiday in GP_Holidays
            var matched = existingHolidays.FirstOrDefault(e =>
                e.HolidayDate == dateStr ||
                (e.IsRecurring && e.MonthDay == dateStr.Substring(5))
            );

            string status;
            string statusReason;
            bool canImport;

            if (isWeekend)
            {
                status = "WEEKEND_INFORMATIONAL";
                statusReason = "Falls on Saturday/Sunday (non-working per organizational weekly policy).";
                canImport = false;
            }
            else if (sameDateCount > 1)
            {
                status = "MERGE_REQUIRED";
                statusReason = "Multiple holidays occur on this date in source list. They will be merged into a single operational record.";
                canImport = true;
            }
            else if (matched == null)
            {
                status = "NEW";
                statusReason = "New holiday to be created.";
                canImport = true;
            }
            else if (matched.IsRecurring || matched.IsHalfDay)
            {
                status = "DATE_CONFLICT";
                statusReason = matched.IsRecurring
                    ? "An active recurring holiday already exists for this date. Manual review required."
                    : "An active half-day holiday already exists for this date. Manual review required.";
                canImport = false;
            }
            else if (matched.IsManuallyModified || matched.SourceType == "MANUAL")
            {
                status = "MANUAL_CONFLICT";
                statusReason = "Holiday was manually created or customized by HR. Overwrite prevented by default.";
                canImport = false;
            }
            else if (string.Equals(matched.HolidayName, item.NormalizedHolidayName, StringComparison.OrdinalIgnoreCase) &&
                     matched.IsBankHoliday == item.IsBankHoliday &&
                     matched.IsPublicHoliday == item.IsPublicHoliday &&
                     matched.IsMercantileHoliday == item.IsMercantileHoliday)
            {
                status = "EXACT_MATCH";
                statusReason = "Identical holiday already active in database.";
                canImport = false;
            }
            else
            {
                status = "UPDATE_AVAILABLE";
                statusReason = "Updated name or classification flags available from source.";
                canImport = true;
            }

            analyzedHolidays.Add(new OnlineHolidayItemDTO
            {
                HolidayDate = dateStr,
                DayName = item.DayOfWeekName,
                HolidayName = item.NormalizedHolidayName,
                IsBankHoliday = item.IsBankHoliday,
                IsPublicHoliday = item.IsPublicHoliday,
                IsMercantileHoliday = item.IsMercantileHoliday,
                SourceType = activeSource,
                ExternalKey = item.ExternalKey,
                Status = status,
                StatusReason = statusReason,
                CanImport = canImport,
                IsWeekend = isWeekend,
                MatchedHolidayId = matched?.HolidayID,
                ExistingHolidayName = matched?.HolidayName,
                ExistingHolidayType = matched?.HolidayType,
                ExistingIsManuallyModified = matched?.IsManuallyModified
            });
        }

        int totalInSource = analyzedHolidays.Count;

        // Apply requested holidayType filter
        IEnumerable<OnlineHolidayItemDTO> filteredHolidays = analyzedHolidays;
        if (requestedType == "BANK")
        {
            filteredHolidays = filteredHolidays.Where(h => h.IsBankHoliday);
        }
        else if (requestedType == "PUBLIC")
        {
            filteredHolidays = filteredHolidays.Where(h => h.IsPublicHoliday);
        }
        else if (requestedType == "MERCANTILE")
        {
            filteredHolidays = filteredHolidays.Where(h => h.IsMercantileHoliday);
        }

        return Ok(new GetOnlineHolidaysResponse
        {
            Success = true,
            Year = request.Year,
            HolidayType = requestedType,
            Source = activeSource,
            SourceName = activeSourceName,
            SourceUrl = activeSourceUrl,
            LastVerified = lastVerified,
            IsFallback = isFallback,
            OfficialSourceUnavailable = officialSourceUnavailable,
            TotalInSource = totalInSource,
            Holidays = filteredHolidays.ToList(),
            Attempts = attempts,
            Message = isFallback
                ? "Official CBSL retrieval was unavailable. These results were obtained from the configured gazetted-holiday fallback source. Review the preview before importing."
                : "Official CBSL holidays retrieved successfully."
        });
    }

    /// <summary>
    /// POST HolidayImport/PreviewOnlineImport
    /// Stages user-selected online holidays into dbo.GP_HolidayImportBatches & dbo.GP_HolidayImportItems for review.
    /// AccessID: 4005 (Holiday Management)
    /// </summary>
    [HttpPost("PreviewOnlineImport")]
    public IActionResult PreviewOnlineImport([FromBody] PreviewOnlineImportRequest request)
    {
        var accessList = new[] { 4005 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Holiday Management." });if (request == null || request.Year < 2000 || request.Year > 2100)
            return BadRequest(new { message = "Invalid year specified. Please specify a year between 2000 and 2100." });

        var rawMode = (request.SourceMode ?? "").Trim().ToUpperInvariant();
        if (rawMode is not ("CBSL_WEB" or "CBSL" or "INDUWARA"))
            return BadRequest(new { message = "Invalid sourceMode specified. Allowed values: CBSL_WEB, INDUWARA." });
        string sourceMode = rawMode == "INDUWARA" ? "INDUWARA" : "CBSL_WEB";

        if (string.IsNullOrWhiteSpace(request.SourceUrl))
            return BadRequest(new { message = "SourceUrl is required for online preview." });

        if (!Uri.TryCreate(request.SourceUrl, UriKind.Absolute, out var sourceUri) || sourceUri.Scheme != Uri.UriSchemeHttps)
            return BadRequest(new { message = "SourceUrl must be a valid secure HTTPS URL." });

        var allowedHosts = sourceMode == "INDUWARA"
            ? new[] { "induwara.lk", "www.induwara.lk" }
            : new[] { "cbsl.gov.lk", "www.cbsl.gov.lk" };

        if (!allowedHosts.Contains(sourceUri.Host.ToLowerInvariant()))
            return BadRequest(new { message = $"SourceUrl host '{sourceUri.Host}' is not permitted for {sourceMode}." });

        if (request.Holidays == null || request.Holidays.Count == 0)
            return BadRequest(new { message = "At least one holiday must be selected to generate an import preview." });

        if (request.Holidays.Count > 100)
            return BadRequest(new { message = "Exceeded maximum allowed holiday records (100) per preview batch." });

        var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var expectedKeyPrefix = sourceMode == "INDUWARA" ? $"INDUWARA:{request.Year}:" : $"CBSL:{request.Year}:";
        var parsedItems = new List<CbslParsedHolidayItem>();

        foreach (var h in request.Holidays)
        {
            if (string.IsNullOrWhiteSpace(h.HolidayName) || h.HolidayName.Trim().Length > 200)
                return BadRequest(new { message = "Holiday name is required and must not exceed 200 characters." });

            if (string.IsNullOrWhiteSpace(h.HolidayDate) ||
                !DateTime.TryParseExact(h.HolidayDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate))
            {
                return BadRequest(new { message = $"Holiday date '{h.HolidayDate}' is not a valid ISO date (YYYY-MM-DD)." });
            }

            if (parsedDate.Year != request.Year)
                return BadRequest(new { message = $"Holiday date '{h.HolidayDate}' does not match selected year {request.Year}." });

            var key = (h.ExternalKey ?? "").Trim();
            if (string.IsNullOrWhiteSpace(key) || !key.StartsWith(expectedKeyPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var sanitized = Regex.Replace(h.HolidayName.Trim().ToUpperInvariant(), @"[^A-Z0-9]+", "_").Trim('_');
                key = $"{expectedKeyPrefix}{parsedDate:yyyy-MM-dd}:{sanitized}";
            }

            if (!seenKeys.Add(key))
                return BadRequest(new { message = $"Duplicate external key '{key}' detected in submission." });

            // Server-validated weekend derivation:
            bool isWeekend = parsedDate.DayOfWeek == DayOfWeek.Saturday || parsedDate.DayOfWeek == DayOfWeek.Sunday;

            var classTokens = new List<string>();
            if (h.IsBankHoliday) classTokens.Add("B");
            if (h.IsPublicHoliday) classTokens.Add("P");
            if (h.IsMercantileHoliday) classTokens.Add("M");
            var rawClass = string.Join(". ", classTokens);
            if (classTokens.Count > 0) rawClass += ".";

            parsedItems.Add(new CbslParsedHolidayItem
            {
                RawDate = h.HolidayDate,
                NormalizedDate = parsedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                RawHolidayName = h.HolidayName.Trim(),
                NormalizedHolidayName = h.HolidayName.Trim(),
                RawClassification = rawClass,
                IsBankHoliday = h.IsBankHoliday,
                IsPublicHoliday = h.IsPublicHoliday,
                IsMercantileHoliday = h.IsMercantileHoliday,
                DayOfWeekName = parsedDate.DayOfWeek.ToString(),
                IsWeekend = isWeekend,
                ExternalKey = key
            });
        }

        string sourceHash = CbslHolidayImportService.ComputeSha256(JsonSerializer.Serialize(parsedItems));

        return ExecuteBatchPreview(
            targetYear: request.Year,
            sourceMode: sourceMode,
            sourceUrl: request.SourceUrl,
            fileName: null,
            sourceHash: sourceHash,
            parsedItems: parsedItems
        );
    }

    /// <summary>
    /// POST HolidayImport/PreviewHolidayFileImport
    /// Parses uploaded CSV or JSON file containing holiday data and generates preview.
    /// AccessID: 4005 (Holiday Management)
    /// </summary>
    [HttpPost("PreviewHolidayFileImport")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> PreviewHolidayFileImport([FromForm] HolidayFileImportRequest request)
    {
        var accessList = new[] { 4005 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Holiday Management." });var file = request?.File ?? (Request.HasFormContentType && Request.Form.Files.Count > 0 ? Request.Form.Files["file"] ?? Request.Form.Files[0] : null);
        var year = request?.Year ?? 0;
        if (year == 0 && Request.HasFormContentType && int.TryParse(Request.Form["year"], out var parsedYear))
        {
            year = parsedYear;
        }

        if (year < 2000 || year > 2100)
            return BadRequest(new { message = "Invalid year specified. Please specify a year between 2000 and 2100." });

        if (file == null || file.Length == 0)
            return BadRequest(new { message = "A valid CSV or JSON file is required for file import." });

        if (file.Length > 2 * 1024 * 1024)
            return BadRequest(new { message = "Uploaded file exceeds the maximum allowed limit of 2 MB." });

        var fileName = file.FileName;
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (ext != ".csv" && ext != ".json")
            return BadRequest(new { message = "Unsupported file type. Please upload a .csv or .json file." });

        string fileContent;
        using (var reader = new StreamReader(file.OpenReadStream(), Encoding.UTF8))
        {
            fileContent = await reader.ReadToEndAsync();
        }

        if (string.IsNullOrWhiteSpace(fileContent))
            return BadRequest(new { message = "Uploaded file is empty." });

        try
        {
            string sourceMode = ext == ".json" ? "JSON" : "CSV";
            var sourceHash = CbslHolidayImportService.ComputeSha256(fileContent);

            List<CbslParsedHolidayItem> parsedItems = sourceMode == "JSON"
                ? _cbslService.ParseJson(fileContent, year)
                : _cbslService.ParseCsv(fileContent, year);

            if (parsedItems.Count == 0)
                return BadRequest(new { message = $"No valid holiday records could be parsed from the uploaded {sourceMode} file for year {year}." });

            return ExecuteBatchPreview(
                targetYear: year,
                sourceMode: sourceMode,
                sourceUrl: null,
                fileName: fileName,
                sourceHash: sourceHash,
                parsedItems: parsedItems
            );
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, nameof(PreviewHolidayFileImport));
        }
    }

    /// <summary>
    /// POST HolidayImport/ConfirmCbslHolidayImport
    /// Transactionally imports, updates, or merges selected preview items into dbo.GP_Holidays.
    /// AccessID: 4005 (Holiday Management)
    /// </summary>
    [HttpPost("ConfirmCbslHolidayImport")]
    public IActionResult ConfirmCbslHolidayImport([FromBody] ConfirmCbslHolidayImportRequest request)
    {
        var accessList = new[] { 4005 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Holiday Management." });if (request == null || request.BatchId <= 0)
            return BadRequest(new { message = "Valid positive BatchId is required." });

        try
        {
            var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
            var ipAddress = httpCtx.Connection.RemoteIpAddress?.ToString();
            var sessionUserId = APIHelper.GetActingUserId(httpCtx);

            string? decisionsJson = null;
            if (request.Decisions != null && request.Decisions.Count > 0)
            {
                decisionsJson = JsonSerializer.Serialize(request.Decisions);
            }

            var sp = "[dbo].[ConfirmHolidayImportBatch]";
            var parameters = new[]
            {
                new SqlParameter("@BatchID", SqlDbType.BigInt) { Value = request.BatchId },
                new SqlParameter("@DecisionsJson", SqlDbType.NVarChar, -1)
                    { Value = string.IsNullOrWhiteSpace(decisionsJson) ? DBNull.Value : (object)decisionsJson },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50)
                    { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress }
            };

            var dt = _dba.GetData(sp, parameters);
            if (dt.Rows.Count == 0)
                return StatusCode(500, new { message = "Database did not return a confirmation summary." });

            var result = APIHelper.ConvertAnonymousType(dt);

            return Ok(new
            {
                success = true,
                message = "Holiday import batch confirmed successfully.",
                data = result[0]
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(ConfirmCbslHolidayImport));
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, nameof(ConfirmCbslHolidayImport));
        }
    }

    /// <summary>
    /// GET HolidayImport/GetImportHistory
    /// Retrieves past CBSL/Induwara holiday import batches.
    /// AccessID: 4005 (Holiday Management)
    /// </summary>
    [HttpGet("GetImportHistory")]
    public IActionResult GetImportHistory([FromQuery] int? year, [FromQuery] int? limit)
    {
        var accessList = new[] { 4005 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Holiday Management." });try
        {
            var sp = "[dbo].[GetHolidayImportHistory]";
            var parameters = new[]
            {
                new SqlParameter("@Year", SqlDbType.Int)
                    { Value = (year.HasValue && year.Value > 0) ? (object)year.Value : DBNull.Value },
                new SqlParameter("@Limit", SqlDbType.Int)
                    { Value = (limit.HasValue && limit.Value > 0) ? (object)limit.Value : (object)50 }
            };

            var dt = _dba.GetData(sp, parameters);
            var result = APIHelper.ConvertAnonymousType(dt);

            return Ok(new
            {
                success = true,
                count = dt.Rows.Count,
                data = result
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetImportHistory));
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, nameof(GetImportHistory));
        }
    }

    /// <summary>
    /// GET HolidayImport/GetImportBatchDetails
    /// Retrieves details of an import batch including all parsed items and their conflict/execution status.
    /// AccessID: 4005 (Holiday Management)
    /// </summary>
    [HttpGet("GetImportBatchDetails")]
    public IActionResult GetImportBatchDetails([FromQuery] long batchId)
    {
        var accessList = new[] { 4005 };
        if (!APIHelper.TryGetAuthenticatedUserId(_httpContextAccessor.HttpContext ?? HttpContext, out _))
            return Unauthorized(new { success = false, message = "Authentication required. Please log in." });
        if (!_apiHelper.AccessValidate(accessList, _httpContextAccessor.HttpContext ?? HttpContext))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Access denied. Insufficient permissions for Holiday Management." });if (batchId <= 0)
            return BadRequest(new { message = "Valid positive batchId is required." });

        try
        {
            var sp = "[dbo].[GetHolidayImportBatchDetails]";
            var parameters = new[]
            {
                new SqlParameter("@BatchID", SqlDbType.BigInt) { Value = batchId }
            };

            var ds = _dba.GetDataSet(sp, parameters);
            if (ds.Tables.Count < 2 || ds.Tables[0].Rows.Count == 0)
                return NotFound(new { message = $"Import batch with ID {batchId} was not found." });

            var batchSummary = APIHelper.ConvertAnonymousType(ds.Tables[0])[0];
            var itemsList = APIHelper.ConvertAnonymousType(ds.Tables[1]);

            return Ok(new
            {
                success = true,
                batch = batchSummary,
                items = itemsList
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(GetImportBatchDetails));
        }
        catch (Exception ex)
        {
            return HandleGenericException(ex, nameof(GetImportBatchDetails));
        }
    }

    // Handles the batch preview workflow.
    private IActionResult ExecuteBatchPreview(
        int targetYear,
        string sourceMode,
        string? sourceUrl,
        string? fileName,
        string? sourceHash,
        List<CbslParsedHolidayItem> parsedItems)
    {
        if (parsedItems.Count == 0)
        {
            return BadRequest(new { message = $"No holiday records could be parsed for year {targetYear}." });
        }

        var httpCtx = _httpContextAccessor.HttpContext ?? HttpContext;
        var ipAddress = httpCtx.Connection.RemoteIpAddress?.ToString();
        var sessionUserId = APIHelper.GetActingUserId(httpCtx);

        var batchPrefix = sourceMode == "INDUWARA" ? "IND" : sourceMode == "CSV" ? "CSV" : sourceMode == "JSON" ? "JSN" : "CBSL";
        var batchCode = $"{batchPrefix}-{targetYear}-{DateTime.UtcNow:yyyyMMddHHmmss}";
        var itemsJson = JsonSerializer.Serialize(parsedItems);

        try
        {
            var sp = "[dbo].[SaveHolidayImportBatchPreview]";
            var parameters = new[]
            {
                new SqlParameter("@BatchCode", SqlDbType.NVarChar, 50) { Value = batchCode },
                new SqlParameter("@SourceMode", SqlDbType.NVarChar, 20) { Value = sourceMode },
                new SqlParameter("@SourceUrl", SqlDbType.NVarChar, 1000) { Value = string.IsNullOrWhiteSpace(sourceUrl) ? DBNull.Value : (object)sourceUrl },
                new SqlParameter("@SourceFileName", SqlDbType.NVarChar, 260) { Value = string.IsNullOrWhiteSpace(fileName) ? DBNull.Value : (object)fileName },
                new SqlParameter("@SourceYear", SqlDbType.Int) { Value = targetYear },
                new SqlParameter("@SourceHash", SqlDbType.NVarChar, 128) { Value = string.IsNullOrWhiteSpace(sourceHash) ? DBNull.Value : (object)sourceHash },
                new SqlParameter("@ItemsJson", SqlDbType.NVarChar, -1) { Value = itemsJson },
                new SqlParameter("@BSPUserID", SqlDbType.NVarChar, 100) { Value = sessionUserId },
                new SqlParameter("@IPAddress", SqlDbType.VarChar, 50) { Value = string.IsNullOrWhiteSpace(ipAddress) ? DBNull.Value : (object)ipAddress }
            };

            var ds = _dba.GetDataSet(sp, parameters);
            if (ds.Tables.Count < 2 || ds.Tables[0].Rows.Count == 0)
            {
                return StatusCode(500, new { message = "Database failed to generate preview batch results." });
            }

            var batchSummary = APIHelper.ConvertAnonymousType(ds.Tables[0])[0];
            var itemsList = APIHelper.ConvertAnonymousType(ds.Tables[1]);

            return Ok(new
            {
                success = true,
                message = "Holiday import preview generated successfully.",
                batch = batchSummary,
                items = itemsList
            });
        }
        catch (SqlException ex)
        {
            return HandleSqlException(ex, nameof(ExecuteBatchPreview));
        }
    }

    // Loads the data needed for fetch existing calendar holidays.
    private List<ExistingHolidayComparisonModel> FetchExistingCalendarHolidays(int targetYear)
    {
        var list = new List<ExistingHolidayComparisonModel>();
        try
        {
            var sql = @"
                SELECT 
                    [HolidayID],
                    [HolidayName],
                    CONVERT(VARCHAR(10), [HolidayDate], 120) AS [HolidayDate],
                    [HolidayType],
                    [IsHalfDay],
                    [IsRecurring],
                    [IsActive],
                    ISNULL([IsBankHoliday], 0) AS [IsBankHoliday],
                    ISNULL([IsPublicHoliday], 0) AS [IsPublicHoliday],
                    ISNULL([IsMercantileHoliday], 0) AS [IsMercantileHoliday],
                    ISNULL([SourceType], 'MANUAL') AS [SourceType],
                    ISNULL([IsManuallyModified], 0) AS [IsManuallyModified]
                FROM [dbo].[GP_Holidays]
                WHERE [IsActive] = 1
                  AND ([ApplicableYear] = @Year OR [IsRecurring] = 1 OR YEAR([HolidayDate]) = @Year);";

            var parameters = new[]
            {
                new SqlParameter("@Year", SqlDbType.Int) { Value = targetYear }
            };

            var dt = _dba.GetDataByQuery(sql, parameters);
            foreach (DataRow row in dt.Rows)
            {
                var dateStr = row["HolidayDate"]?.ToString() ?? "";
                list.Add(new ExistingHolidayComparisonModel
                {
                    HolidayID = Convert.ToInt32(row["HolidayID"]),
                    HolidayName = row["HolidayName"]?.ToString() ?? "",
                    HolidayDate = dateStr,
                    MonthDay = dateStr.Length >= 10 ? dateStr.Substring(5) : "",
                    HolidayType = row["HolidayType"]?.ToString() ?? "PUBLIC",
                    IsHalfDay = row["IsHalfDay"] != DBNull.Value && Convert.ToBoolean(row["IsHalfDay"]),
                    IsRecurring = row["IsRecurring"] != DBNull.Value && Convert.ToBoolean(row["IsRecurring"]),
                    IsActive = row["IsActive"] != DBNull.Value && Convert.ToBoolean(row["IsActive"]),
                    IsBankHoliday = row["IsBankHoliday"] != DBNull.Value && Convert.ToBoolean(row["IsBankHoliday"]),
                    IsPublicHoliday = row["IsPublicHoliday"] != DBNull.Value && Convert.ToBoolean(row["IsPublicHoliday"]),
                    IsMercantileHoliday = row["IsMercantileHoliday"] != DBNull.Value && Convert.ToBoolean(row["IsMercantileHoliday"]),
                    SourceType = row["SourceType"]?.ToString() ?? "MANUAL",
                    IsManuallyModified = row["IsManuallyModified"] != DBNull.Value && Convert.ToBoolean(row["IsManuallyModified"])
                });
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching existing calendar holidays for year {Year}", targetYear);
        }

        return list;
    }

    private class ExistingHolidayComparisonModel
    {
        public int HolidayID { get; set; }
        public string HolidayName { get; set; } = string.Empty;
        public string HolidayDate { get; set; } = string.Empty;
        public string MonthDay { get; set; } = string.Empty;
        public string HolidayType { get; set; } = "PUBLIC";
        public bool IsHalfDay { get; set; }
        public bool IsRecurring { get; set; }
        public bool IsActive { get; set; }
        public bool IsBankHoliday { get; set; }
        public bool IsPublicHoliday { get; set; }
        public bool IsMercantileHoliday { get; set; }
        public string SourceType { get; set; } = "MANUAL";
        public bool IsManuallyModified { get; set; }
    }
}

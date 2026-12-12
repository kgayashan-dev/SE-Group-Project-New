using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using backend.Model;
using HtmlAgilityPack;
using Microsoft.Extensions.Logging;

namespace backend.Services;

// Defines the cbsl access forbidden exception behavior and data used by this feature.
public class CbslAccessForbiddenException : Exception
{
    public CbslAccessForbiddenException(string message) : base(message) { }
}

// Defines the cbsl parser exception behavior and data used by this feature.
public class CbslParserException : Exception
{
    public CbslParserException(string message) : base(message) { }
}

// Defines the holiday source attempt behavior and data used by this feature.
public class HolidaySourceAttempt
{
    public string Source { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public bool Success { get; set; }
    public int? StatusCode { get; set; }
    public string? Message { get; set; }
}

// Defines the cbsl fetch result behavior and data used by this feature.
public class CbslFetchResult
{
    public bool Success { get; set; }
    public string? Content { get; set; }
    public string? SourceUrl { get; set; }
    public List<HolidaySourceAttempt> Attempts { get; set; } = new();
    public List<CbslParsedHolidayItem> Holidays { get; set; } = new();
    public string? SourceHash { get; set; }
}

// Provides the cbsl holiday import business operations used by the application.
public class CbslHolidayImportService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<CbslHolidayImportService> _logger;

    private static readonly HashSet<string> WhitelistedDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        "www.cbsl.gov.lk",
        "cbsl.gov.lk"
    };

    private static readonly Dictionary<int, string[]> ConfiguredCbslUrls = new()
    {
        [2026] = new[]
        {
            "https://www.cbsl.gov.lk/en/about/about-the-bank/bank-holidays-2026",
            "https://www.cbsl.gov.lk/en/node/19362"
        },
        [2025] = new[]
        {
            "https://www.cbsl.gov.lk/en/about/about-the-bank/bank-holidays-2025"
        }
    };

    public CbslHolidayImportService(HttpClient httpClient, ILogger<CbslHolidayImportService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    /// <summary>
    /// Fetches and parses CBSL HTML across all configured candidate URLs.
    /// Returns detailed attempts for traceability and fallback triggering.
    /// </summary>
    public async Task<CbslFetchResult> FetchAndParseAsync(int year, CancellationToken cancellationToken = default)
    {
        if (year < 2000 || year > 2100)
            throw new ArgumentOutOfRangeException(nameof(year), "Year must be between 2000 and 2100.");

        var candidateUrls = new List<string>();
        if (ConfiguredCbslUrls.TryGetValue(year, out var configured) && configured.Length > 0)
        {
            candidateUrls.AddRange(configured);
        }
        else
        {
            candidateUrls.Add($"https://www.cbsl.gov.lk/en/about/about-the-bank/bank-holidays-{year}");
        }

        var result = new CbslFetchResult();

        foreach (var url in candidateUrls)
        {
            var attempt = new HolidaySourceAttempt
            {
                Source = "CBSL",
                Url = url,
                Success = false
            };
            result.Attempts.Add(attempt);

            if (!Uri.TryCreate(url, UriKind.Absolute, out var targetUri) ||
                targetUri.Scheme != Uri.UriSchemeHttps ||
                !WhitelistedDomains.Contains(targetUri.Host))
            {
                attempt.Message = $"Candidate URL '{url}' violates SSRF whitelist policy.";
                _logger.LogWarning("{Message}", attempt.Message);
                continue;
            }

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, targetUri);
                request.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
                request.Headers.Add("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
                request.Headers.Add("Accept-Language", "en-US,en;q=0.9");

                using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                attempt.StatusCode = (int)response.StatusCode;

                if (response.StatusCode == HttpStatusCode.Forbidden)
                {
                    attempt.Message = "CBSL returned HTTP 403 Forbidden (automated request restricted).";
                    _logger.LogWarning("CBSL returned HTTP 403 Forbidden for candidate URL: {Url}", url);
                    continue;
                }

                if (!response.IsSuccessStatusCode)
                {
                    attempt.Message = $"CBSL returned HTTP {(int)response.StatusCode} {response.StatusCode}.";
                    _logger.LogWarning("CBSL returned HTTP {StatusCode} for candidate URL: {Url}", response.StatusCode, url);
                    continue;
                }

                var finalUri = response.RequestMessage?.RequestUri ?? targetUri;
                if (!WhitelistedDomains.Contains(finalUri.Host))
                {
                    attempt.Message = $"CBSL request was redirected to untrusted host: {finalUri.Host}";
                    _logger.LogWarning("{Message}", attempt.Message);
                    continue;
                }

                var rawBytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
                if (rawBytes.Length > 2 * 1024 * 1024)
                {
                    attempt.Message = "CBSL response exceeded maximum allowed payload limit (2 MB).";
                    _logger.LogWarning("{Message}", attempt.Message);
                    continue;
                }

                var content = Encoding.UTF8.GetString(rawBytes);

                // Attempt to parse HTML
                try
                {
                    var items = ParseCbslHtml(content, year);
                    if (items.Count >= 5)
                    {
                        attempt.Success = true;
                        attempt.Message = $"Retrieved {items.Count} official bank and public holidays from CBSL.";

                        result.Success = true;
                        result.Content = content;
                        result.SourceUrl = finalUri.ToString();
                        result.Holidays = items;
                        result.SourceHash = ComputeSha256(content);
                        break;
                    }
                    else
                    {
                        attempt.Message = $"Parsed only {items.Count} holidays from CBSL page.";
                    }
                }
                catch (CbslParserException ex)
                {
                    attempt.Message = $"Failed to parse holiday table: {ex.Message}";
                    _logger.LogWarning(ex, "Failed to parse CBSL HTML for {Url}", url);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                attempt.Message = ex is TimeoutException || ex is TaskCanceledException
                    ? "Request timed out while connecting to CBSL."
                    : "Official CBSL source is currently unavailable.";
                _logger.LogWarning(ex, "Error fetching CBSL page from candidate URL {Url}", url);
            }
        }

        return result;
    }

    /// <summary>
    /// Fetches official CBSL Bank Holidays HTML page with strict SSRF and HTTPS controls.
    /// Backward compatible helper.
    /// </summary>
    public async Task<(string Content, string SourceUrl)> FetchCbslHtmlAsync(int year, CancellationToken cancellationToken = default)
    {
        var fetchResult = await FetchAndParseAsync(year, cancellationToken);
        if (fetchResult.Success && !string.IsNullOrWhiteSpace(fetchResult.Content) && !string.IsNullOrWhiteSpace(fetchResult.SourceUrl))
        {
            return (fetchResult.Content, fetchResult.SourceUrl);
        }

        bool hasForbidden = fetchResult.Attempts.Any(a => a.StatusCode == 403);
        if (hasForbidden)
        {
            throw new CbslAccessForbiddenException("CBSL website blocked automated access (HTTP 403 Forbidden). Please use the fallback source or file upload option.");
        }

        var lastAttempt = fetchResult.Attempts.LastOrDefault();
        throw new HttpRequestException($"Unable to retrieve CBSL holidays for year {year}: {lastAttempt?.Message ?? "All candidate URLs failed."}");
    }

    /// <summary>
    /// Parses the official CBSL HTML table into structured holiday items using HtmlAgilityPack.
    /// Handles entity decoding, multi-table layouts, and weekend classification.
    /// </summary>
    public List<CbslParsedHolidayItem> ParseCbslHtml(string html, int targetYear)
    {
        var items = new List<CbslParsedHolidayItem>();
        if (string.IsNullOrWhiteSpace(html))
            return items;

        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        var tables = doc.DocumentNode.SelectNodes("//table");
        if (tables == null || tables.Count == 0)
        {
            throw new CbslParserException("No HTML tables found in CBSL page response.");
        }

        HtmlNode? targetTable = null;
        foreach (var tbl in tables)
        {
            var headerText = tbl.InnerText;
            if (headerText.Contains("Date", StringComparison.OrdinalIgnoreCase) &&
                (headerText.Contains("Holiday", StringComparison.OrdinalIgnoreCase) ||
                 headerText.Contains("Description", StringComparison.OrdinalIgnoreCase) ||
                 headerText.Contains("Poya", StringComparison.OrdinalIgnoreCase) ||
                 headerText.Contains("New Year", StringComparison.OrdinalIgnoreCase)))
            {
                targetTable = tbl;
                break;
            }
        }

        targetTable ??= tables[0];

        var rows = targetTable.SelectNodes(".//tr");
        if (rows == null || rows.Count == 0)
        {
            throw new CbslParserException("Selected CBSL table contains no rows.");
        }

        foreach (var row in rows)
        {
            var cells = row.SelectNodes("./td | ./th");
            if (cells == null || cells.Count < 2)
                continue;

            var rawDateCell = CleanHtmlText(cells[0].InnerText);
            string rawDescCell;

            // Handle multi-column tables (e.g. Date, Day, Description, Classification)
            if (cells.Count >= 3 && (cells[1].InnerText.Trim().Equals("Monday", StringComparison.OrdinalIgnoreCase) ||
                                     cells[1].InnerText.Trim().Equals("Tuesday", StringComparison.OrdinalIgnoreCase) ||
                                     cells[1].InnerText.Trim().Equals("Wednesday", StringComparison.OrdinalIgnoreCase) ||
                                     cells[1].InnerText.Trim().Equals("Thursday", StringComparison.OrdinalIgnoreCase) ||
                                     cells[1].InnerText.Trim().Equals("Friday", StringComparison.OrdinalIgnoreCase) ||
                                     cells[1].InnerText.Trim().Equals("Saturday", StringComparison.OrdinalIgnoreCase) ||
                                     cells[1].InnerText.Trim().Equals("Sunday", StringComparison.OrdinalIgnoreCase) ||
                                     cells[1].InnerText.Trim().Equals("Day", StringComparison.OrdinalIgnoreCase)))
            {
                var descPart = CleanHtmlText(cells[2].InnerText);
                var classPart = cells.Count >= 4 ? CleanHtmlText(cells[3].InnerText) : "";
                rawDescCell = string.IsNullOrWhiteSpace(classPart) ? descPart : $"{descPart} {classPart}";
            }
            else
            {
                rawDescCell = CleanHtmlText(cells[1].InnerText);
            }

            if (string.IsNullOrWhiteSpace(rawDateCell) || string.IsNullOrWhiteSpace(rawDescCell))
                continue;

            if (rawDateCell.Equals("Date", StringComparison.OrdinalIgnoreCase) ||
                rawDescCell.Equals("Description", StringComparison.OrdinalIgnoreCase) ||
                rawDescCell.Equals("Holiday", StringComparison.OrdinalIgnoreCase))
                continue;

            if (rawDateCell.StartsWith("*") ||
                rawDateCell.Contains("Bank Holiday", StringComparison.OrdinalIgnoreCase) ||
                rawDescCell.Contains("These holidays apply", StringComparison.OrdinalIgnoreCase))
                continue;

            var parsedDate = TryParseCbslDate(rawDateCell, targetYear);
            if (!parsedDate.HasValue)
            {
                _logger.LogWarning("Unable to parse date from CBSL table cell: '{RawDate}'", rawDateCell);
                continue;
            }

            var date = parsedDate.Value;
            var normalizedDateStr = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var isWeekend = date.DayOfWeek == DayOfWeek.Saturday || date.DayOfWeek == DayOfWeek.Sunday;
            var dayOfWeekName = date.DayOfWeek.ToString();

            var (cleanName, rawClassification, isBank, isPublic, isMercantile) = ParseCbslDescription(rawDescCell);

            var keyName = Regex.Replace(cleanName.ToUpperInvariant(), @"[^A-Z0-9]+", "_").Trim('_');
            var externalKey = $"CBSL:{targetYear}:{normalizedDateStr}:{keyName}";

            items.Add(new CbslParsedHolidayItem
            {
                RawDate = rawDateCell,
                NormalizedDate = normalizedDateStr,
                RawHolidayName = rawDescCell,
                NormalizedHolidayName = cleanName,
                RawClassification = rawClassification,
                IsBankHoliday = isBank,
                IsPublicHoliday = isPublic,
                IsMercantileHoliday = isMercantile,
                DayOfWeekName = dayOfWeekName,
                IsWeekend = isWeekend,
                ExternalKey = externalKey
            });
        }

        if (items.Count < 5)
        {
            throw new CbslParserException($"Parsed only {items.Count} records from CBSL HTML. The official page structure may have changed.");
        }

        return items;
    }

    /// <summary>
    /// Parses a CSV file string containing holiday data.
    /// </summary>
    public List<CbslParsedHolidayItem> ParseCsv(string csvContent, int targetYear)
    {
        var items = new List<CbslParsedHolidayItem>();
        if (string.IsNullOrWhiteSpace(csvContent))
            return items;

        using var reader = new StringReader(csvContent);
        string? line;
        bool isFirstLine = true;
        int dateCol = 0, nameCol = 1, classCol = 2, bankCol = -1, pubCol = -1, mercCol = -1;

        while ((line = reader.ReadLine()) != null)
        {
            line = line.Trim();
            if (string.IsNullOrWhiteSpace(line)) continue;

            var tokens = SplitCsvLine(line);
            if (tokens.Count == 0) continue;

            if (isFirstLine)
            {
                isFirstLine = false;
                bool hasHeader = false;
                for (int i = 0; i < tokens.Count; i++)
                {
                    var header = tokens[i].Trim().ToLowerInvariant();
                    if (header.Contains("date")) { dateCol = i; hasHeader = true; }
                    else if (header.Contains("name") || header.Contains("holiday") || header.Contains("desc")) { nameCol = i; hasHeader = true; }
                    else if (header.Contains("class") || header.Contains("type")) { classCol = i; hasHeader = true; }
                    else if (header.Contains("bank")) { bankCol = i; hasHeader = true; }
                    else if (header.Contains("pub")) { pubCol = i; hasHeader = true; }
                    else if (header.Contains("merc")) { mercCol = i; hasHeader = true; }
                }

                if (hasHeader)
                    continue;
            }

            if (tokens.Count <= Math.Max(dateCol, nameCol))
                continue;

            var rawDate = tokens[dateCol].Trim();
            var rawName = tokens[nameCol].Trim();
            if (string.IsNullOrWhiteSpace(rawDate) || string.IsNullOrWhiteSpace(rawName))
                continue;

            var parsedDate = TryParseGeneralDate(rawDate, targetYear);
            var normalizedDateStr = parsedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var isWeekend = parsedDate.HasValue && (parsedDate.Value.DayOfWeek == DayOfWeek.Saturday || parsedDate.Value.DayOfWeek == DayOfWeek.Sunday);
            var dayOfWeek = parsedDate.HasValue ? parsedDate.Value.DayOfWeek.ToString() : string.Empty;

            bool isBank = false, isPublic = false, isMercantile = false;
            string? rawClassification = null;

            if (bankCol >= 0 && bankCol < tokens.Count)
                isBank = ParseBool(tokens[bankCol]);
            if (pubCol >= 0 && pubCol < tokens.Count)
                isPublic = ParseBool(tokens[pubCol]);
            if (mercCol >= 0 && mercCol < tokens.Count)
                isMercantile = ParseBool(tokens[mercCol]);

            if (classCol >= 0 && classCol < tokens.Count)
            {
                rawClassification = tokens[classCol].Trim();
                var flags = ParseClassificationString(rawClassification);
                if (bankCol < 0) isBank = flags.isBank;
                if (pubCol < 0) isPublic = flags.isPublic;
                if (mercCol < 0) isMercantile = flags.isMerc;
            }

            if (!isBank && !isPublic && !isMercantile)
            {
                isPublic = true;
            }

            var cleanName = rawName.Trim();
            var keyName = Regex.Replace(cleanName.ToUpperInvariant(), @"[^A-Z0-9]+", "_").Trim('_');
            var externalKey = $"CSV:{targetYear}:{normalizedDateStr}:{keyName}";

            items.Add(new CbslParsedHolidayItem
            {
                RawDate = rawDate,
                NormalizedDate = normalizedDateStr,
                RawHolidayName = rawName,
                NormalizedHolidayName = cleanName,
                RawClassification = rawClassification ?? (isPublic ? "P" : isMercantile ? "M" : isBank ? "B" : ""),
                IsBankHoliday = isBank,
                IsPublicHoliday = isPublic,
                IsMercantileHoliday = isMercantile,
                DayOfWeekName = dayOfWeek,
                IsWeekend = isWeekend,
                ExternalKey = externalKey
            });
        }

        return items;
    }

    /// <summary>
    /// Parses a JSON array string containing holiday data.
    /// </summary>
    public List<CbslParsedHolidayItem> ParseJson(string jsonContent, int targetYear)
    {
        var items = new List<CbslParsedHolidayItem>();
        if (string.IsNullOrWhiteSpace(jsonContent))
            return items;

        using var doc = JsonDocument.Parse(jsonContent);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return items;

        foreach (var el in doc.RootElement.EnumerateArray())
        {
            string rawDate = "";
            if (el.TryGetProperty("date", out var dProp) || el.TryGetProperty("Date", out dProp) || el.TryGetProperty("holidayDate", out dProp))
                rawDate = dProp.GetString() ?? "";

            string rawName = "";
            if (el.TryGetProperty("holidayName", out var nProp) || el.TryGetProperty("HolidayName", out nProp) || el.TryGetProperty("name", out nProp) || el.TryGetProperty("description", out nProp))
                rawName = nProp.GetString() ?? "";

            if (string.IsNullOrWhiteSpace(rawDate) && string.IsNullOrWhiteSpace(rawName))
                continue;

            var parsedDate = TryParseGeneralDate(rawDate, targetYear);
            var normalizedDateStr = parsedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var isWeekend = parsedDate.HasValue && (parsedDate.Value.DayOfWeek == DayOfWeek.Saturday || parsedDate.Value.DayOfWeek == DayOfWeek.Sunday);
            var dayOfWeek = parsedDate.HasValue ? parsedDate.Value.DayOfWeek.ToString() : string.Empty;

            bool isBank = false, isPublic = false, isMercantile = false;
            string? rawClassification = null;

            if (el.TryGetProperty("isBankHoliday", out var bProp) || el.TryGetProperty("IsBankHoliday", out bProp))
                isBank = bProp.GetBoolean();
            if (el.TryGetProperty("isPublicHoliday", out var pProp) || el.TryGetProperty("IsPublicHoliday", out pProp))
                isPublic = pProp.GetBoolean();
            if (el.TryGetProperty("isMercantileHoliday", out var mProp) || el.TryGetProperty("IsMercantileHoliday", out mProp))
                isMercantile = mProp.GetBoolean();

            if (el.TryGetProperty("classification", out var cProp) || el.TryGetProperty("Classification", out cProp))
            {
                rawClassification = cProp.GetString();
                if (!string.IsNullOrWhiteSpace(rawClassification))
                {
                    var flags = ParseClassificationString(rawClassification);
                    if (!isBank) isBank = flags.isBank;
                    if (!isPublic) isPublic = flags.isPublic;
                    if (!isMercantile) isMercantile = flags.isMerc;
                }
            }

            if (!isBank && !isPublic && !isMercantile)
            {
                isPublic = true;
            }

            var cleanName = rawName.Trim();
            var keyName = Regex.Replace(cleanName.ToUpperInvariant(), @"[^A-Z0-9]+", "_").Trim('_');
            var externalKey = $"JSON:{targetYear}:{normalizedDateStr}:{keyName}";

            items.Add(new CbslParsedHolidayItem
            {
                RawDate = rawDate,
                NormalizedDate = normalizedDateStr,
                RawHolidayName = rawName,
                NormalizedHolidayName = cleanName,
                RawClassification = rawClassification ?? (isPublic ? "P" : isMercantile ? "M" : isBank ? "B" : ""),
                IsBankHoliday = isBank,
                IsPublicHoliday = isPublic,
                IsMercantileHoliday = isMercantile,
                DayOfWeekName = dayOfWeek,
                IsWeekend = isWeekend,
                ExternalKey = externalKey
            });
        }

        return items;
    }

    /// <summary>
    /// Computes SHA256 hash of a string for tamper-detection and duplicate batch detection.
    /// </summary>
    public static string ComputeSha256(string content)
    {
        if (string.IsNullOrEmpty(content)) return string.Empty;
        using var sha = SHA256.Create();
        var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(content));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    #region Helper Methods

    // Performs clean html text for this feature.
    private static string CleanHtmlText(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        var decoded = WebUtility.HtmlDecode(input);
        return decoded
            .Replace("\u00A0", " ")
            .Replace("&nbsp;", " ")
            .Trim();
    }

    private static (string CleanName, string RawClassification, bool IsBank, bool IsPublic, bool IsMercantile) ParseCbslDescription(string rawDesc)
    {
        var trimmed = CleanHtmlText(rawDesc);

        // Match trailing B, P, M markers (e.g., "Duruthu Full Moon Poya Day B. P." or "... B. P. M.")
        var classRegex = new Regex(@"(?:[\s\u00A0\-]+([BPM]\.?\s*)+)$", RegexOptions.IgnoreCase);
        var match = classRegex.Match(trimmed);

        string rawClass = "";
        string cleanName = trimmed;

        if (match.Success)
        {
            rawClass = match.Value.Trim(' ', '\u00A0', '-');
            cleanName = trimmed.Substring(0, match.Index).Trim();
        }

        bool isBank = Regex.IsMatch(rawClass, @"\bB\b|\bB\.", RegexOptions.IgnoreCase);
        bool isPublic = Regex.IsMatch(rawClass, @"\bP\b|\bP\.", RegexOptions.IgnoreCase);
        bool isMercantile = Regex.IsMatch(rawClass, @"\bM\b|\bM\.", RegexOptions.IgnoreCase);

        // Fallback: If no trailing code was matched, check the whole string
        if (!isBank && !isPublic && !isMercantile)
        {
            if (Regex.IsMatch(trimmed, @"\bBank\b", RegexOptions.IgnoreCase)) isBank = true;
            if (Regex.IsMatch(trimmed, @"\bPublic\b", RegexOptions.IgnoreCase)) isPublic = true;
            if (Regex.IsMatch(trimmed, @"\bMercantile\b", RegexOptions.IgnoreCase)) isMercantile = true;
        }

        // If still nothing detected, default to Public per CBSL standard
        if (!isBank && !isPublic && !isMercantile)
        {
            isPublic = true;
        }

        return (cleanName, rawClass, isBank, isPublic, isMercantile);
    }

    private static (bool isBank, bool isPublic, bool isMerc) ParseClassificationString(string classStr)
    {
        bool b = Regex.IsMatch(classStr, @"\bB\b|\bB\.|\bBank\b", RegexOptions.IgnoreCase);
        bool p = Regex.IsMatch(classStr, @"\bP\b|\bP\.|\bPublic\b", RegexOptions.IgnoreCase);
        bool m = Regex.IsMatch(classStr, @"\bM\b|\bM\.|\bMercantile\b", RegexOptions.IgnoreCase);
        return (b, p, m);
    }

    // Attempts try parse cbsl date and reports whether it succeeds.
    private static DateTime? TryParseCbslDate(string dateStr, int targetYear)
    {
        if (string.IsNullOrWhiteSpace(dateStr)) return null;

        var m = Regex.Match(dateStr, @"([A-Za-z]+)\s+(\d{1,2})");
        if (m.Success)
        {
            var monthName = m.Groups[1].Value;
            if (int.TryParse(m.Groups[2].Value, out var day))
            {
                var fullStr = $"{monthName} {day}, {targetYear}";
                if (DateTime.TryParseExact(fullStr, "MMMM d, yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) ||
                    DateTime.TryParseExact(fullStr, "MMM d, yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt) ||
                    DateTime.TryParse(fullStr, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                {
                    return dt.Date;
                }
            }
        }

        return TryParseGeneralDate(dateStr, targetYear);
    }

    // Attempts try parse general date and reports whether it succeeds.
    private static DateTime? TryParseGeneralDate(string dateStr, int targetYear)
    {
        if (string.IsNullOrWhiteSpace(dateStr)) return null;

        string[] formats = {
            "yyyy-MM-dd",
            "yyyy/MM/dd",
            "dd-MM-yyyy",
            "dd/MM/yyyy",
            "d/M/yyyy",
            "d-M-yyyy",
            "MM/dd/yyyy",
            "M/d/yyyy",
            "MMMM d, yyyy",
            "MMM d, yyyy"
        };

        if (DateTime.TryParseExact(dateStr.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        {
            return dt.Date;
        }

        if (DateTime.TryParse(dateStr.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
        {
            return dt.Date;
        }

        return null;
    }

    // Converts data through parse bool into the expected format.
    private static bool ParseBool(string val)
    {
        if (string.IsNullOrWhiteSpace(val)) return false;
        val = val.Trim().ToLowerInvariant();
        return val is "1" or "true" or "yes" or "y" or "t";
    }

    // Performs split csv line for this feature.
    private static List<string> SplitCsvLine(string line)
    {
        var result = new List<string>();
        bool inQuotes = false;
        var currentToken = new StringBuilder();

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '\"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '\"')
                {
                    currentToken.Append('\"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (c == ',' && !inQuotes)
            {
                result.Add(currentToken.ToString());
                currentToken.Clear();
            }
            else
            {
                currentToken.Append(c);
            }
        }

        result.Add(currentToken.ToString());
        return result;
    }

    #endregion
}

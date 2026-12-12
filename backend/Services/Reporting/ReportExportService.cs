using System.Data;
using System.Data.SqlClient;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using backend.HelperClasses;
using backend.Model;
using ClosedXML.Excel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace backend.Services.Reporting;

// Provides the report export business operations used by the application.
public class ReportExportService : IReportExportService
{
    private readonly string _connectionString;
    private readonly IReportExecutionService _executionService;
    private readonly ILogger<ReportExportService> _logger;

    static ReportExportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public ReportExportService(
        IConfiguration configuration,
        IReportExecutionService executionService,
        ILogger<ReportExportService> logger)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection string is not configured.");
        _executionService = executionService;
        _logger = logger;
    }

    // Exports the required in the selected file format.
    public async Task<ReportExportResultDTO> ExportAsync(
        ReportExportRequestDTO request, string userId, string? ipAddress, string? userAgent)
    {
        var sw = Stopwatch.StartNew();

        // 1. Execute Full Report Data
        var reportResult = await _executionService.ExecuteFullReportAsync(request, userId, ipAddress, userAgent);

        // 2. Fetch Company Profile
        var company = await GetActiveCompanyProfileAsync();

        var format = (request.ExportFormat ?? "PDF").Trim().ToUpperInvariant();
        byte[] fileBytes;
        string contentType;
        string extension;

        var safeReportCode = FileNameSanitizer.Sanitize(request.ReportCode, "Report");
        var timeStamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");

        switch (format)
        {
            case "EXCEL":
            case "XLSX":
                fileBytes = GenerateExcel(reportResult, company);
                contentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
                extension = "xlsx";
                format = "EXCEL";
                break;

            case "CSV":
                fileBytes = GenerateCsv(reportResult);
                contentType = "text/csv; charset=utf-8";
                extension = "csv";
                format = "CSV";
                break;

            case "PDF":
                fileBytes = GeneratePdf(reportResult, company);
                contentType = "application/pdf";
                extension = "pdf";
                format = "PDF";
                break;

            default:
                throw new ArgumentException($"Unsupported export format '{format}'. Permitted formats are PDF, EXCEL, and CSV.");
        }

        sw.Stop();
        var fileName = $"{safeReportCode}_{timeStamp}.{extension}";

        // 3. Log Export in dbo.GP_ReportExportHistory
        var exportHistoryId = await LogExportAuditAsync(
            request.ReportCode,
            format,
            reportResult.Metadata.ResolvedScope,
            request.Filters,
            recordCount: reportResult.TotalCount,
            fileSizeBytes: fileBytes.Length,
            fileName: fileName,
            userId: userId,
            durationMs: sw.ElapsedMilliseconds,
            isSuccess: true,
            errorMessage: null,
            ipAddress: ipAddress,
            userAgent: userAgent);

        return new ReportExportResultDTO
        {
            ExportHistoryId = exportHistoryId,
            FileName = fileName,
            ContentType = contentType,
            FileBytes = fileBytes,
            RecordCount = reportResult.TotalCount
        };
    }

    // Returns the result produced by get export history.
    public async Task<List<ReportExportHistoryItemDTO>> GetExportHistoryAsync(string userId, int limit = 50)
    {
        var list = new List<ReportExportHistoryItemDTO>();

        using var con = new SqlConnection(_connectionString);
        await con.OpenAsync();

        using var cmd = new SqlCommand("[dbo].[GetReportExportHistory]", con)
        {
            CommandType = CommandType.StoredProcedure
        };
        cmd.Parameters.AddWithValue("@LoginID", userId.Trim());
        cmd.Parameters.AddWithValue("@Limit", Math.Clamp(limit, 1, 500));

        using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new ReportExportHistoryItemDTO
            {
                ExportHistoryID = reader.GetInt64(reader.GetOrdinal("ExportHistoryID")),
                ReportCode = reader.GetString(reader.GetOrdinal("ReportCode")),
                ReportName = reader.GetString(reader.GetOrdinal("ReportName")),
                ReportCategory = reader.GetString(reader.GetOrdinal("ReportCategory")),
                ResolvedScope = reader.GetString(reader.GetOrdinal("ResolvedScope")),
                ExportFormat = reader.GetString(reader.GetOrdinal("ExportFormat")),
                RecordCount = reader.GetInt32(reader.GetOrdinal("RecordCount")),
                FileName = reader.IsDBNull(reader.GetOrdinal("FileName")) ? null : reader.GetString(reader.GetOrdinal("FileName")),
                RequestDate = reader.GetDateTime(reader.GetOrdinal("RequestDate")),
                ExportStatus = reader.GetString(reader.GetOrdinal("ExportStatus")),
                FailureReason = reader.IsDBNull(reader.GetOrdinal("FailureReason")) ? null : reader.GetString(reader.GetOrdinal("FailureReason"))
            });
        }

        return list;
    }

    // =========================================================================
    // QUESTPDF GENERATION (Landscape Corporate Table)
    // =========================================================================
    private static byte[] GeneratePdf(ReportResultDTO result, CompanyProfileDTO company)
    {
        QuestPDF.Settings.ThrowOnMissingFontFamilies = false;
        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(1, Unit.Centimetre);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(7.5f).FontFamily("Lato").FontColor(Colors.Grey.Darken4));

                page.Header().Element(c => ComposePdfHeader(c, result, company));
                page.Content().Element(c => ComposePdfContent(c, result));
                page.Footer().Element(c => ComposePdfFooter(c, result));
            });
        });

        return document.GeneratePdf();
    }

    // Builds the output for compose pdf header from the supplied data.
    private static void ComposePdfHeader(IContainer container, ReportResultDTO result, CompanyProfileDTO company)
    {
        container.Column(col =>
        {
            col.Item().Row(row =>
            {
                // Left: Company Info
                row.RelativeItem(7).Column(c =>
                {
                    c.Item().Text(company.CompanyName).FontSize(13).Bold().FontColor(Colors.Blue.Darken4);
                    c.Item().Text(company.Address).FontSize(7.5f).FontColor(Colors.Grey.Darken2);
                    var contact = $"Tel: {company.Phone} | Email: {company.Email} | Reg No: {company.RegistrationNumber}";
                    c.Item().Text(contact).FontSize(7f).FontColor(Colors.Grey.Darken1);
                });

                // Right: Report Details
                row.RelativeItem(5).AlignRight().Column(c =>
                {
                    c.Item().Text(result.Metadata.ReportName.ToUpperInvariant()).FontSize(11).Bold().FontColor(Colors.Grey.Darken4);
                    c.Item().Text($"Code: {result.Metadata.ReportCode} | Scope: {result.Metadata.ResolvedScope}").FontSize(7.5f).Bold().FontColor(Colors.Blue.Darken2);
                    c.Item().Text($"Generated: {result.Metadata.GeneratedAt:dd-MMM-yyyy HH:mm:ss} UTC").FontSize(7f).FontColor(Colors.Grey.Darken2);
                    c.Item().Text($"Requested by: {result.Metadata.RequestedBy} | Records: {result.TotalCount}").FontSize(7f).FontColor(Colors.Grey.Darken2);
                });
            });

            // Filter Summary Banner
            if (result.Metadata.AppliedFilters.Count > 0)
            {
                var filterSummary = string.Join(" | ", result.Metadata.AppliedFilters.Select(kv => $"{kv.Key}: {kv.Value}"));
                col.Item().PaddingTop(3).Background(Colors.Grey.Lighten4).Padding(3)
                    .Text($"Filters: {filterSummary}").FontSize(7f).Italic().FontColor(Colors.Grey.Darken3);
            }

            col.Item().PaddingTop(4).LineHorizontal(1).LineColor(Colors.Blue.Darken3);
        });
    }

    // Builds the output for compose pdf content from the supplied data.
    private static void ComposePdfContent(IContainer container, ReportResultDTO result)
    {
        container.PaddingTop(6).Table(table =>
        {
            int colCount = Math.Max(1, result.Columns.Count);
            table.ColumnsDefinition(cd =>
            {
                for (int i = 0; i < colCount; i++)
                {
                    var col = result.Columns[i];
                    if (col.DataType is "currency" or "days" or "hours" or "minutes" or "quantity" or "number" or "count")
                        cd.RelativeColumn(1.2f);
                    else if (col.DataType == "date" || col.DataType == "datetime")
                        cd.RelativeColumn(1.1f);
                    else
                        cd.RelativeColumn(1.5f);
                }
            });

            // Table Header
            table.Header(h =>
            {
                foreach (var col in result.Columns)
                {
                    var cell = h.Cell().Background(Colors.BlueGrey.Darken3).Padding(3);
                    if (col.Alignment == "right")
                        cell.AlignRight().Text(col.Header).FontColor(Colors.White).Bold().FontSize(7f);
                    else if (col.Alignment == "center")
                        cell.AlignCenter().Text(col.Header).FontColor(Colors.White).Bold().FontSize(7f);
                    else
                        cell.AlignLeft().Text(col.Header).FontColor(Colors.White).Bold().FontSize(7f);
                }
            });

            // Table Rows
            int rowIndex = 0;
            foreach (var row in result.Rows)
            {
                var bg = rowIndex % 2 == 1 ? Colors.Grey.Lighten4 : Colors.White;
                foreach (var col in result.Columns)
                {
                    var cell = table.Cell().Background(bg).Padding(2.5f).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2);
                    var val = FormatDisplayValue(row.GetValueOrDefault(col.Key), col.DataType);

                    if (col.Alignment == "right")
                        cell.AlignRight().Text(val).FontSize(6.8f);
                    else if (col.Alignment == "center")
                        cell.AlignCenter().Text(val).FontSize(6.8f);
                    else
                        cell.AlignLeft().Text(val).FontSize(6.8f);
                }
                rowIndex++;
            }

            // Summary Totals Row
            if (result.SummaryTotals.Count > 0 && result.Columns.Count > 0)
            {
                for (int i = 0; i < result.Columns.Count; i++)
                {
                    var col = result.Columns[i];
                    var cell = table.Cell().Background(Colors.BlueGrey.Lighten4).Padding(3)
                        .BorderTop(1f).BorderColor(Colors.BlueGrey.Darken2)
                        .BorderBottom(2f).BorderColor(Colors.BlueGrey.Darken2);

                    if (result.SummaryTotals.TryGetValue(col.Key, out decimal totalVal))
                    {
                        var totalStr = col.DataType switch
                        {
                            "currency" => NumberFormatHelper.FormatCurrency(totalVal),
                            "days" => NumberFormatHelper.FormatDays(totalVal, showUnit: true),
                            "hours" => NumberFormatHelper.FormatHours(totalVal, showUnit: true),
                            "minutes" => NumberFormatHelper.FormatMinutes(totalVal, showUnit: true),
                            "count" => NumberFormatHelper.FormatCount(totalVal),
                            "quantity" => NumberFormatHelper.FormatQuantity(totalVal),
                            "percentage" => NumberFormatHelper.FormatPercentage(totalVal),
                            "multiplier" => NumberFormatHelper.FormatMultiplier(totalVal),
                            _ => totalVal % 1 == 0 ? totalVal.ToString("#,##0") : NumberFormatHelper.FormatQuantity(totalVal)
                        };
                        cell.AlignRight().Text(totalStr).Bold().FontSize(7f);
                    }
                    else if (i == 0)
                    {
                        cell.AlignLeft().Text("TOTALS").Bold().FontSize(7f);
                    }
                    else
                    {
                        cell.Text("");
                    }
                }
            }
        });
    }

    // Builds the output for compose pdf footer from the supplied data.
    private static void ComposePdfFooter(IContainer container, ReportResultDTO result)
    {
        container.Column(col =>
        {
            col.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten1);
            col.Item().PaddingTop(3).Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().Text("CONFIDENTIAL - FOR INTERNAL AUTHORIZED USE ONLY").FontSize(6.5f).Bold().FontColor(Colors.Grey.Darken2);
                    c.Item().Text($"Report: {result.Metadata.ReportCode} | Scope: {result.Metadata.ResolvedScope} | Scope Reason: {result.Metadata.ScopeReason}").FontSize(6f).FontColor(Colors.Grey.Darken1);
                });

                row.ConstantItem(120).AlignRight().Text(text =>
                {
                    text.DefaultTextStyle(s => s.FontSize(7).FontColor(Colors.Grey.Darken2));
                    text.Span("Page ");
                    text.CurrentPageNumber();
                    text.Span(" of ");
                    text.TotalPages();
                });
            });
        });
    }

    // =========================================================================
    // CLOSEDXML EXCEL GENERATION (Strict Formula Injection Defense)
    // =========================================================================
    private static byte[] GenerateExcel(ReportResultDTO result, CompanyProfileDTO company)
    {
        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add(result.Metadata.ReportCode);

        // 1. Company and Report Header
        ws.Cell(1, 1).Value = company.CompanyName;
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Cell(1, 1).Style.Font.FontColor = XLColor.FromArgb(30, 58, 138);

        ws.Cell(2, 1).Value = result.Metadata.ReportName.ToUpperInvariant();
        ws.Cell(2, 1).Style.Font.Bold = true;
        ws.Cell(2, 1).Style.Font.FontSize = 11;
        ws.Cell(2, 1).Style.Font.FontColor = XLColor.FromArgb(15, 23, 42);

        var metaSummary = $"Code: {result.Metadata.ReportCode} | Scope: {result.Metadata.ResolvedScope} | " +
                          $"Exported: {result.Metadata.GeneratedAt:dd-MMM-yyyy HH:mm:ss} UTC by {result.Metadata.RequestedBy} | " +
                          $"Total Records: {result.TotalCount}";
        ws.Cell(3, 1).Value = metaSummary;
        ws.Cell(3, 1).Style.Font.FontSize = 9;
        ws.Cell(3, 1).Style.Font.FontColor = XLColor.FromArgb(100, 116, 139);

        int currentExcelRow = 4;
        if (result.Metadata.AppliedFilters.Count > 0)
        {
            var filterStr = string.Join(" | ", result.Metadata.AppliedFilters.Select(k => $"{k.Key}: {k.Value}"));
            ws.Cell(currentExcelRow, 1).Value = $"Filters Applied: {filterStr}";
            ws.Cell(currentExcelRow, 1).Style.Font.FontSize = 8.5;
            ws.Cell(currentExcelRow, 1).Style.Font.Italic = true;
            ws.Cell(currentExcelRow, 1).Style.Font.FontColor = XLColor.FromArgb(100, 116, 139);
            currentExcelRow++;
        }

        currentExcelRow++; // Empty gap row
        int headerRow = currentExcelRow;

        // 2. Table Headers
        for (int c = 0; c < result.Columns.Count; c++)
        {
            var col = result.Columns[c];
            var cell = ws.Cell(headerRow, c + 1);
            cell.Value = col.Header;
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontSize = 9.5;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromArgb(30, 41, 59); // Slate-800
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Alignment.Horizontal = col.Alignment == "right"
                ? XLAlignmentHorizontalValues.Right
                : col.Alignment == "center" ? XLAlignmentHorizontalValues.Center : XLAlignmentHorizontalValues.Left;
        }

        // 3. Data Rows
        currentExcelRow++;
        foreach (var row in result.Rows)
        {
            for (int c = 0; c < result.Columns.Count; c++)
            {
                var col = result.Columns[c];
                var cell = ws.Cell(currentExcelRow, c + 1);
                var rawVal = row.GetValueOrDefault(col.Key);

                if (rawVal == null || rawVal == DBNull.Value)
                {
                    cell.Value = string.Empty;
                }
                else if (col.DataType == "currency" && decimal.TryParse(rawVal.ToString(), out decimal decVal))
                {
                    cell.Value = decVal;
                    cell.Style.NumberFormat.Format = "#,##0.00";
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                }
                else if (col.DataType == "days" && decimal.TryParse(rawVal.ToString(), out decimal daysVal))
                {
                    cell.Value = daysVal;
                    cell.Style.NumberFormat.Format = "#,##0.##\" days\"";
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                }
                else if (col.DataType == "hours" && decimal.TryParse(rawVal.ToString(), out decimal hrsVal))
                {
                    cell.Value = hrsVal;
                    cell.Style.NumberFormat.Format = "#,##0.##\" hrs\"";
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                }
                else if (col.DataType == "minutes" && decimal.TryParse(rawVal.ToString(), out decimal minVal))
                {
                    cell.Value = Math.Round(minVal);
                    cell.Style.NumberFormat.Format = "#,##0\" mins\"";
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                }
                else if (col.DataType == "quantity" && decimal.TryParse(rawVal.ToString(), out decimal qtyVal))
                {
                    cell.Value = qtyVal;
                    cell.Style.NumberFormat.Format = "#,##0.##";
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                }
                else if (col.DataType == "count" && decimal.TryParse(rawVal.ToString(), out decimal cntVal))
                {
                    cell.Value = Math.Round(cntVal);
                    cell.Style.NumberFormat.Format = "#,##0";
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                }
                else if (col.DataType == "percentage" && decimal.TryParse(rawVal.ToString(), out decimal pctVal))
                {
                    cell.Value = pctVal;
                    cell.Style.NumberFormat.Format = "0.##\"%\"";
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                }
                else if (col.DataType == "multiplier" && decimal.TryParse(rawVal.ToString(), out decimal mulVal))
                {
                    cell.Value = mulVal;
                    cell.Style.NumberFormat.Format = "0.##\"x\"";
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                }
                else if (col.DataType == "number" && decimal.TryParse(rawVal.ToString(), out decimal numVal))
                {
                    cell.Value = numVal;
                    cell.Style.NumberFormat.Format = numVal % 1 == 0 ? "#,##0" : "#,##0.##";
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                }
                else if (col.DataType == "date" && DateTime.TryParse(rawVal.ToString(), out DateTime dateVal))
                {
                    cell.Value = dateVal.Date;
                    cell.Style.NumberFormat.Format = "yyyy-MM-dd";
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                }
                else if (col.DataType == "datetime" && DateTime.TryParse(rawVal.ToString(), out DateTime dtVal))
                {
                    cell.Value = dtVal;
                    cell.Style.NumberFormat.Format = "yyyy-MM-dd HH:mm:ss";
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                }
                else if (col.DataType == "badge" && bool.TryParse(rawVal.ToString(), out bool bVal))
                {
                    cell.Value = bVal ? "YES" : "NO";
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                }
                else
                {
                    // Formula Injection Defense: sanitize string
                    var strVal = SanitizeForSpreadsheet(rawVal.ToString() ?? string.Empty);
                    cell.Value = strVal;
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
                }

                cell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
                cell.Style.Border.BottomBorderColor = XLColor.FromArgb(241, 245, 249);
            }
            currentExcelRow++;
        }

        // 4. Totals Row
        if (result.SummaryTotals.Count > 0 && result.Columns.Count > 0)
        {
            for (int c = 0; c < result.Columns.Count; c++)
            {
                var col = result.Columns[c];
                var cell = ws.Cell(currentExcelRow, c + 1);
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.FromArgb(241, 245, 249);
                cell.Style.Border.TopBorder = XLBorderStyleValues.Thin;
                cell.Style.Border.BottomBorder = XLBorderStyleValues.Double;

                if (result.SummaryTotals.TryGetValue(col.Key, out decimal totalVal))
                {
                    cell.Value = totalVal;
                    cell.Style.NumberFormat.Format = col.DataType switch
                    {
                        "currency" => "#,##0.00",
                        "days" => "#,##0.##\" days\"",
                        "hours" => "#,##0.##\" hrs\"",
                        "minutes" => "#,##0\" mins\"",
                        "count" => "#,##0",
                        "quantity" => "#,##0.##",
                        "percentage" => "0.##\"%\"",
                        "multiplier" => "0.##\"x\"",
                        _ => totalVal % 1 == 0 ? "#,##0" : "#,##0.##"
                    };
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                }
                else if (c == 0)
                {
                    cell.Value = "TOTALS";
                    cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
                }
            }
        }

        ws.Columns().AdjustToContents(1, 45);
        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        return ms.ToArray();
    }

    // =========================================================================
    // RFC 4180 CSV GENERATION (UTF-8 BOM + Formula Injection Escaping)
    // =========================================================================
    private static byte[] GenerateCsv(ReportResultDTO result)
    {
        var sb = new StringBuilder();

        // 1. Metadata Comments
        sb.AppendLine($"# Report: {result.Metadata.ReportName} ({result.Metadata.ReportCode})");
        sb.AppendLine($"# Scope: {result.Metadata.ResolvedScope} | Scope Reason: {result.Metadata.ScopeReason}");
        sb.AppendLine($"# Generated: {result.Metadata.GeneratedAt:yyyy-MM-dd HH:mm:ss} UTC by {result.Metadata.RequestedBy}");
        sb.AppendLine($"# Total Records: {result.TotalCount}");

        if (result.Metadata.AppliedFilters.Count > 0)
        {
            var filterStr = string.Join(" | ", result.Metadata.AppliedFilters.Select(k => $"{k.Key}={k.Value}"));
            sb.AppendLine($"# Filters: {filterStr}");
        }

        // 2. Header Row
        var headerCells = result.Columns.Select(c => EscapeCsvCell(c.Header));
        sb.AppendLine(string.Join(",", headerCells));

        // 3. Data Rows
        foreach (var row in result.Rows)
        {
            var rowCells = result.Columns.Select(c =>
            {
                var val = row.GetValueOrDefault(c.Key);
                var formatted = FormatDisplayValue(val, c.DataType);
                return EscapeCsvCell(formatted);
            });
            sb.AppendLine(string.Join(",", rowCells));
        }

        // 4. Totals Row
        if (result.SummaryTotals.Count > 0 && result.Columns.Count > 0)
        {
            var totalCells = new List<string>();
            for (int i = 0; i < result.Columns.Count; i++)
            {
                var col = result.Columns[i];
                if (result.SummaryTotals.TryGetValue(col.Key, out decimal totalVal))
                {
                    var fmt = col.DataType switch
                    {
                        "currency" => NumberFormatHelper.FormatCurrency(totalVal),
                        "days" => NumberFormatHelper.FormatDays(totalVal, showUnit: true),
                        "hours" => NumberFormatHelper.FormatHours(totalVal, showUnit: true),
                        "minutes" => NumberFormatHelper.FormatMinutes(totalVal, showUnit: true),
                        "count" => totalVal.ToString("F0"),
                        "quantity" => totalVal.ToString("0.##"),
                        "percentage" => totalVal.ToString("0.##") + "%",
                        "multiplier" => totalVal.ToString("0.##") + "x",
                        _ => totalVal % 1 == 0 ? totalVal.ToString("F0") : totalVal.ToString("0.##")
                    };
                    totalCells.Add(EscapeCsvCell(fmt));
                }
                else if (i == 0)
                {
                    totalCells.Add(EscapeCsvCell("TOTALS"));
                }
                else
                {
                    totalCells.Add("");
                }
            }
            sb.AppendLine(string.Join(",", totalCells));
        }

        // UTF-8 BOM preamble so Excel correctly opens Unicode characters
        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        var preamble = encoding.GetPreamble();
        var content = encoding.GetBytes(sb.ToString());
        var bytes = new byte[preamble.Length + content.Length];
        Buffer.BlockCopy(preamble, 0, bytes, 0, preamble.Length);
        Buffer.BlockCopy(content, 0, bytes, preamble.Length, content.Length);
        return bytes;
    }

    // =========================================================================
    // SECURITY & FORMATTING HELPERS
    // =========================================================================
    private static string SanitizeForSpreadsheet(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var trimmed = text.TrimStart();
        if (trimmed.StartsWith('=') || trimmed.StartsWith('+') || trimmed.StartsWith('-') ||
            trimmed.StartsWith('@') || trimmed.StartsWith('\t') || trimmed.StartsWith('\r'))
        {
            return "'" + text;
        }
        return text;
    }

    // Performs escape csv cell for this feature.
    private static string EscapeCsvCell(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;

        // Neutralize CSV formula injection
        var trimmed = text.TrimStart();
        if (trimmed.StartsWith('=') || trimmed.StartsWith('+') || trimmed.StartsWith('-') ||
            trimmed.StartsWith('@') || trimmed.StartsWith('\t') || trimmed.StartsWith('\r'))
        {
            text = "'" + text;
        }

        if (text.Contains(',') || text.Contains('"') || text.Contains('\n') || text.Contains('\r'))
        {
            return $"\"{text.Replace("\"", "\"\"")}\"";
        }

        return text;
    }

    // Formats data through format display value for display or further processing.
    private static string FormatDisplayValue(object? val, string dataType)
    {
        if (val == null || val == DBNull.Value) return "-";

        if (dataType == "currency" && decimal.TryParse(val.ToString(), out decimal decVal))
            return NumberFormatHelper.FormatCurrency(decVal);

        if (dataType == "days" && decimal.TryParse(val.ToString(), out decimal daysVal))
            return NumberFormatHelper.FormatDays(daysVal, showUnit: true);

        if (dataType == "hours" && decimal.TryParse(val.ToString(), out decimal hrsVal))
            return NumberFormatHelper.FormatHours(hrsVal, showUnit: true);

        if (dataType == "minutes" && decimal.TryParse(val.ToString(), out decimal minVal))
            return NumberFormatHelper.FormatMinutes(minVal, showUnit: true);

        if (dataType == "quantity" && decimal.TryParse(val.ToString(), out decimal qtyVal))
            return NumberFormatHelper.FormatQuantity(qtyVal);

        if (dataType == "count" && decimal.TryParse(val.ToString(), out decimal cntVal))
            return NumberFormatHelper.FormatCount(cntVal);

        if (dataType == "percentage" && decimal.TryParse(val.ToString(), out decimal pctVal))
            return NumberFormatHelper.FormatPercentage(pctVal);

        if (dataType == "multiplier" && decimal.TryParse(val.ToString(), out decimal mulVal))
            return NumberFormatHelper.FormatMultiplier(mulVal);

        if (dataType == "number" && decimal.TryParse(val.ToString(), out decimal numVal))
            return numVal % 1 == 0 ? numVal.ToString("#,##0") : NumberFormatHelper.FormatQuantity(numVal);

        if (dataType == "date" && DateTime.TryParse(val.ToString(), out DateTime dtVal))
            return dtVal.ToString("yyyy-MM-dd");

        if (dataType == "datetime" && DateTime.TryParse(val.ToString(), out DateTime dttVal))
            return dttVal.ToString("yyyy-MM-dd HH:mm:ss");

        if (dataType == "badge" && bool.TryParse(val.ToString(), out bool bVal))
            return bVal ? "YES" : "NO";

        return val.ToString() ?? "-";
    }

    // Returns the result produced by get active company profile.
    private async Task<CompanyProfileDTO> GetActiveCompanyProfileAsync()
    {
        var profile = new CompanyProfileDTO();
        try
        {
            using var con = new SqlConnection(_connectionString);
            await con.OpenAsync();

            const string sql = @"
                SELECT TOP 1
                    ISNULL([CompanyName], 'GroupProject HR System') AS [CompanyName],
                    ISNULL([CompanyCode], 'GROUPPROJECT_HR') AS [CompanyCode],
                    ISNULL([RegistrationNumber], 'GP-HR-001') AS [RegistrationNumber],
                    ISNULL([TaxNumber], '') AS [TaxNumber],
                    ISNULL([AddressLine1], 'Corporate Headquarters') AS [AddressLine1],
                    ISNULL([AddressLine2], '') AS [AddressLine2],
                    ISNULL([City], 'Colombo') AS [City],
                    ISNULL([Country], 'Sri Lanka') AS [Country],
                    ISNULL([Phone], '+94 11 000 0000') AS [Phone],
                    ISNULL([Email], 'hr@groupproject.local') AS [Email],
                    ISNULL([Website], 'https://groupproject.local') AS [Website],
                    ISNULL([CurrencyCode], 'LKR') AS [CurrencyCode],
                    ISNULL([CurrencySymbol], 'Rs.') AS [CurrencySymbol]
                FROM [dbo].[GP_CompanyProfile]
                WHERE [IsActive] = 1;";

            using var cmd = new SqlCommand(sql, con);
            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                profile.CompanyName = reader.GetString(0);
                profile.CompanyCode = reader.GetString(1);
                profile.RegistrationNumber = reader.GetString(2);
                profile.TaxNumber = reader.GetString(3);
                var a1 = reader.GetString(4);
                var a2 = reader.GetString(5);
                var city = reader.GetString(6);
                var country = reader.GetString(7);
                profile.Address = string.Join(", ", new[] { a1, a2, city, country }.Where(s => !string.IsNullOrWhiteSpace(s)));
                profile.Phone = reader.GetString(8);
                profile.Email = reader.GetString(9);
                profile.Website = reader.GetString(10);
                profile.CurrencyCode = reader.GetString(11);
                profile.CurrencySymbol = reader.GetString(12);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not fetch active company profile. Using default GroupProject HR System profile.");
        }

        return profile;
    }

    // Performs log export audit for this feature and returns the generated ExportHistoryID.
    private async Task<long> LogExportAuditAsync(
        string reportCode,
        string exportFormat,
        string resolvedScope,
        Dictionary<string, string?> filters,
        int recordCount,
        long fileSizeBytes,
        string fileName,
        string userId,
        long durationMs,
        bool isSuccess,
        string? errorMessage,
        string? ipAddress,
        string? userAgent)
    {
        try
        {
            using var con = new SqlConnection(_connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("[dbo].[LogReportExport]", con)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@ReportCode", reportCode);
            cmd.Parameters.AddWithValue("@ExportFormat", exportFormat);
            cmd.Parameters.AddWithValue("@ResolvedScope", (object?)resolvedScope ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@FilterJson", JsonSerializer.Serialize(filters));
            cmd.Parameters.AddWithValue("@RecordCount", recordCount);
            cmd.Parameters.AddWithValue("@FileSizeBytes", fileSizeBytes);
            cmd.Parameters.AddWithValue("@FileName", (object?)fileName ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@ExecutedBy", userId);
            cmd.Parameters.AddWithValue("@ExecutionDurationMs", (int)durationMs);
            cmd.Parameters.AddWithValue("@IsSuccess", isSuccess);
            cmd.Parameters.AddWithValue("@ErrorMessage", (object?)errorMessage ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@IPAddress", (object?)ipAddress ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@UserAgent", (object?)userAgent ?? DBNull.Value);

            using var rdr = await cmd.ExecuteReaderAsync();
            if (await rdr.ReadAsync())
            {
                return Convert.ToInt64(rdr["ExportHistoryID"]);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to log export audit for report {ReportCode}", reportCode);
        }

        return 0;
    }
}

// Carries company profile data between application layers.
public class CompanyProfileDTO
{
    public string CompanyName { get; set; } = "GroupProject HR System";
    public string CompanyCode { get; set; } = "GROUPPROJECT_HR";
    public string RegistrationNumber { get; set; } = "GP-HR-001";
    public string TaxNumber { get; set; } = "";
    public string Address { get; set; } = "Corporate Headquarters, Colombo, Sri Lanka";
    public string Phone { get; set; } = "+94 11 000 0000";
    public string Email { get; set; } = "hr@groupproject.local";
    public string Website { get; set; } = "https://groupproject.local";
    public string CurrencyCode { get; set; } = "LKR";
    public string CurrencySymbol { get; set; } = "Rs.";
}

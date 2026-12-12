using System.Data;
using System.Data.SqlClient;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using backend.Model;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace backend.Services.Reporting;

// Provides the report execution business operations used by the application.
public class ReportExecutionService : IReportExecutionService
{
    private readonly string _connectionString;
    private readonly IReportScopeService _scopeService;
    private readonly ILogger<ReportExecutionService> _logger;

    public ReportExecutionService(
        IConfiguration configuration,
        IReportScopeService scopeService,
        ILogger<ReportExecutionService> logger)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection string is not configured.");
        _scopeService = scopeService;
        _logger = logger;
    }

    // Handles the report preview workflow.
    public async Task<ReportResultDTO> ExecuteReportPreviewAsync(
        ReportRequestDTO request, string userId, string? ipAddress, string? userAgent)
    {
        return await ExecuteInternalAsync(
            request.ReportCode,
            request.RequestedScope,
            request.Filters,
            request.PageNumber,
            request.PageSize,
            isExport: false,
            userId,
            ipAddress,
            userAgent);
    }

    // Handles the full report workflow.
    public async Task<ReportResultDTO> ExecuteFullReportAsync(
        ReportExportRequestDTO request, string userId, string? ipAddress, string? userAgent)
    {
        return await ExecuteInternalAsync(
            request.ReportCode,
            request.RequestedScope,
            request.Filters,
            pageNumber: 1,
            pageSize: 50000,
            isExport: true,
            userId,
            ipAddress,
            userAgent);
    }

    // Handles the internal workflow.
    private async Task<ReportResultDTO> ExecuteInternalAsync(
        string reportCode,
        string? requestedScope,
        Dictionary<string, string?>? filters,
        int pageNumber,
        int pageSize,
        bool isExport,
        string userId,
        string? ipAddress,
        string? userAgent)
    {
        filters ??= new Dictionary<string, string?>();
        var sw = Stopwatch.StartNew();

        // 1. Resolve Scope and Authorization
        var scope = await _scopeService.ResolveScopeAsync(reportCode, requestedScope, userId);
        if (!scope.IsAuthorized)
        {
            await LogExecutionAuditAsync(
                reportCode,
                isExport ? "EXPORT_BLOCKED" : "SCREEN",
                scope.ResolvedScope,
                filters,
                recordCount: 0,
                fileSizeBytes: 0,
                fileName: null,
                userId,
                sw.ElapsedMilliseconds,
                isSuccess: false,
                errorMessage: scope.ScopeReason,
                ipAddress,
                userAgent);

            throw new UnauthorizedAccessException($"Access denied for report '{reportCode}': {scope.ScopeReason}");
        }

        using var con = new SqlConnection(_connectionString);
        await con.OpenAsync();

        // 2. Enforce Report Definitions, Active Status, and Row Limits
        int maxScreenRows = 500;
        int maxExportRows = 50000;
        bool supportsScreen = true;
        bool supportsExport = true;

        using (var defCmd = new SqlCommand(@"
            SELECT [MaximumScreenRows], [MaximumExportRows], [SupportsScreen], 
                   [SupportsPDF], [SupportsExcel], [SupportsCSV], [IsActive]
            FROM [dbo].[GP_ReportDefinitions]
            WHERE [ReportCode] = @RC;", con))
        {
            defCmd.Parameters.Add(new SqlParameter("@RC", SqlDbType.NVarChar, 50) { Value = reportCode });
            using var defReader = await defCmd.ExecuteReaderAsync();
            if (await defReader.ReadAsync())
            {
                bool isActive = defReader.GetBoolean(6);
                if (!isActive)
                {
                    throw new InvalidOperationException($"Report '{reportCode}' is inactive and cannot be executed.");
                }

                maxScreenRows = defReader.GetInt32(0);
                maxExportRows = defReader.GetInt32(1);
                supportsScreen = defReader.GetBoolean(2);
                supportsExport = defReader.GetBoolean(3) || defReader.GetBoolean(4) || defReader.GetBoolean(5);

                if (!isExport && !supportsScreen)
                {
                    throw new InvalidOperationException($"Report '{reportCode}' does not support screen display.");
                }

                if (isExport && !supportsExport)
                {
                    throw new InvalidOperationException($"Report '{reportCode}' does not support exporting.");
                }
            }
            else
            {
                throw new InvalidOperationException($"Report definition for '{reportCode}' was not found.");
            }
        }

        // 3. Map Stored Procedure and Parameters
        using var cmd = CreateCommandForReport(con, reportCode, scope.ResolvedScope, filters, userId);
        cmd.CommandTimeout = 45; // Sensible command timeout

        var allRows = new List<Dictionary<string, object?>>();
        var columns = new List<ReportColumnDTO>();
        var summaryTotals = new Dictionary<string, decimal>();

        try
        {
            using var reader = await cmd.ExecuteReaderAsync();

            if (reportCode.Equals("PAYROLL_REGISTER", StringComparison.OrdinalIgnoreCase))
            {
                // Result Set 1: Period Metadata (Skip scalar summing into column totals to prevent column collision)
                if (await reader.ReadAsync())
                {
                    // Available for period header metadata
                }

                // Advance to Result Set 2: Employee Detail Rows
                if (await reader.NextResultAsync())
                {
                    int fieldCount = reader.FieldCount;
                    for (int i = 0; i < fieldCount; i++)
                    {
                        var colName = reader.GetName(i);
                        var fieldType = reader.GetFieldType(i);
                        var dataType = DetermineDataType(fieldType, colName);

                        columns.Add(new ReportColumnDTO
                        {
                            Key = colName,
                            Header = SplitCamelCase(colName),
                            DataType = dataType,
                            Alignment = DetermineAlignment(dataType),
                            IsSensitive = IsSensitiveColumn(colName)
                        });
                    }

                    while (await reader.ReadAsync())
                    {
                        var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                        for (int i = 0; i < fieldCount; i++)
                        {
                            var colName = columns[i].Key;
                            var val = reader.IsDBNull(i) ? null : reader.GetValue(i);
                            row[colName] = val;

                            // Accumulate totals for sum-worthy columns
                            if (val != null && IsSumWorthyColumn(columns[i].DataType, colName))
                            {
                                if (decimal.TryParse(val.ToString(), out decimal numVal))
                                {
                                    if (!summaryTotals.ContainsKey(colName))
                                        summaryTotals[colName] = 0;
                                    summaryTotals[colName] += numVal;
                                }
                            }
                        }
                        allRows.Add(row);
                    }
                }
            }
            else
            {
                // Extract Columns Schema
                int fieldCount = reader.FieldCount;
                for (int i = 0; i < fieldCount; i++)
                {
                    var colName = reader.GetName(i);
                    var fieldType = reader.GetFieldType(i);
                    var dataType = DetermineDataType(fieldType, colName);

                    var colDto = new ReportColumnDTO
                    {
                        Key = colName,
                        Header = SplitCamelCase(colName),
                        DataType = dataType,
                        Alignment = DetermineAlignment(dataType),
                        IsSensitive = IsSensitiveColumn(colName)
                    };

                    columns.Add(colDto);
                }

                // Read Rows
                while (await reader.ReadAsync())
                {
                    var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < fieldCount; i++)
                    {
                        var colName = columns[i].Key;
                        var val = reader.IsDBNull(i) ? null : reader.GetValue(i);
                        row[colName] = val;

                        // Accumulate totals for sum-worthy metric columns only
                        if (val != null && IsSumWorthyColumn(columns[i].DataType, colName))
                        {
                            if (decimal.TryParse(val.ToString(), out decimal numVal))
                            {
                                if (!summaryTotals.ContainsKey(colName))
                                    summaryTotals[colName] = 0;
                                summaryTotals[colName] += numVal;
                            }
                        }
                    }
                    allRows.Add(row);
                }
            }
        }
        catch (Exception ex)
        {
            sw.Stop();
            _logger.LogError(ex, "Failed executing report stored procedure for {ReportCode} by {UserId}", reportCode, userId);

            await LogExecutionAuditAsync(
                reportCode,
                isExport ? "EXPORT_ERROR" : "SCREEN",
                scope.ResolvedScope,
                filters,
                recordCount: 0,
                fileSizeBytes: 0,
                fileName: null,
                userId,
                sw.ElapsedMilliseconds,
                isSuccess: false,
                errorMessage: ex.Message,
                ipAddress,
                userAgent);

            throw;
        }

        sw.Stop();

        // 4. Validate Maximum Row Limits
        if (isExport && allRows.Count > maxExportRows)
        {
            var limitMsg = $"Export record count ({allRows.Count}) exceeds the maximum allowed limit of {maxExportRows} rows for report '{reportCode}'. Please apply more specific filters.";
            await LogExecutionAuditAsync(
                reportCode,
                "EXPORT_OVERSIZED",
                scope.ResolvedScope,
                filters,
                recordCount: allRows.Count,
                fileSizeBytes: 0,
                fileName: null,
                userId,
                sw.ElapsedMilliseconds,
                isSuccess: false,
                errorMessage: limitMsg,
                ipAddress,
                userAgent);

            throw new InvalidOperationException(limitMsg);
        }

        // 5. Log Audit for Successful Execution
        if (!isExport)
        {
            await LogExecutionAuditAsync(
                reportCode,
                "SCREEN",
                scope.ResolvedScope,
                filters,
                recordCount: allRows.Count,
                fileSizeBytes: 0,
                fileName: null,
                userId,
                sw.ElapsedMilliseconds,
                isSuccess: true,
                errorMessage: null,
                ipAddress,
                userAgent);
        }

        // 6. Pagination (enforcing maximum screen rows)
        int safePageNumber = Math.Max(1, pageNumber);
        int safePageSize = isExport ? allRows.Count : Math.Clamp(pageSize, 1, Math.Min(maxScreenRows, 500));

        var pagedRows = isExport
            ? allRows
            : allRows.Skip((safePageNumber - 1) * safePageSize).Take(safePageSize).ToList();

        // 5. Construct Result
        var appliedFiltersClean = new Dictionary<string, string>();
        foreach (var kvp in filters)
        {
            if (!string.IsNullOrWhiteSpace(kvp.Value))
                appliedFiltersClean[kvp.Key] = kvp.Value;
        }

        return new ReportResultDTO
        {
            Metadata = new ReportMetadataDTO
            {
                ReportCode = reportCode,
                ReportName = SplitCamelCase(reportCode.Replace('_', ' ')),
                ReportCategory = GetCategoryForReport(reportCode),
                GeneratedAt = DateTime.UtcNow,
                RequestedBy = userId,
                ResolvedScope = scope.ResolvedScope,
                ScopeReason = scope.ScopeReason,
                TotalRecords = allRows.Count,
                AppliedFilters = appliedFiltersClean
            },
            Columns = columns,
            Rows = pagedRows,
            SummaryTotals = summaryTotals,
            PageNumber = safePageNumber,
            PageSize = safePageSize,
            TotalCount = allRows.Count
        };
    }

    // Creates the command for report after applying the required checks.
    private static SqlCommand CreateCommandForReport(
        SqlConnection con,
        string reportCode,
        string resolvedScope,
        Dictionary<string, string?> filters,
        string userId)
    {
        SqlCommand cmd;

        switch (reportCode.ToUpperInvariant())
        {
            case "MY_ATTENDANCE":
                cmd = new SqlCommand("[dbo].[GetReport_MyAttendance]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@StartDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("StartDate")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@EndDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("EndDate")) ?? DBNull.Value });
                break;

            case "MY_LEAVE":
                cmd = new SqlCommand("[dbo].[GetReport_MyLeave]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@StartDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("StartDate")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@EndDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("EndDate")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@LeaveTypeID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("LeaveTypeID")) ?? DBNull.Value });
                break;

            case "MY_PAYSLIPS":
                cmd = new SqlCommand("[dbo].[GetReport_MyPayslips]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@Year", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("Year")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@PayrollPeriodID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("PayrollPeriodID")) ?? DBNull.Value });
                break;

            case "TEAM_ATTENDANCE":
                cmd = new SqlCommand("[dbo].[GetReport_TeamAttendance]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@RequestedScope", SqlDbType.NVarChar, 50) { Value = (object?)filters.GetValueOrDefault("RequestedScope") ?? resolvedScope });
                cmd.Parameters.Add(new SqlParameter("@AttendanceDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("AttendanceDate")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("DepartmentID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("EmployeeID")) ?? DBNull.Value });
                break;

            case "TEAM_LEAVE":
                cmd = new SqlCommand("[dbo].[GetReport_TeamLeave]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@RequestedScope", SqlDbType.NVarChar, 50) { Value = (object?)filters.GetValueOrDefault("RequestedScope") ?? resolvedScope });
                cmd.Parameters.Add(new SqlParameter("@StartDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("StartDate")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@EndDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("EndDate")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("DepartmentID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@LeaveTypeID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("LeaveTypeID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@ApprovalStatus", SqlDbType.NVarChar, 50) { Value = (object?)ParseStringOrNull(filters.GetValueOrDefault("ApprovalStatus")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("EmployeeID")) ?? DBNull.Value });
                break;

            case "HR_EMPLOYEE_MASTER":
                cmd = new SqlCommand("[dbo].[GetReport_EmployeeMaster]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@RequestedScope", SqlDbType.NVarChar, 50) { Value = (object?)filters.GetValueOrDefault("RequestedScope") ?? resolvedScope });
                cmd.Parameters.Add(new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("DepartmentID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@DesignationID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("DesignationID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@EmploymentStatus", SqlDbType.NVarChar, 50) { Value = (object?)ParseStringOrNull(filters.GetValueOrDefault("EmploymentStatus")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@SearchTerm", SqlDbType.NVarChar, 100) { Value = (object?)ParseStringOrNull(filters.GetValueOrDefault("SearchTerm")) ?? DBNull.Value });
                break;

            case "HR_LEAVE_BALANCES":
            case "EMPLOYEE_LEAVE_BALANCE":
                cmd = new SqlCommand("[dbo].[GetReport_EmployeeLeaveBalance]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@RequestedScope", SqlDbType.NVarChar, 50) { Value = (object?)filters.GetValueOrDefault("RequestedScope") ?? resolvedScope });
                cmd.Parameters.Add(new SqlParameter("@Year", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("Year")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("DepartmentID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("EmployeeID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@LeaveTypeID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("LeaveTypeID")) ?? DBNull.Value });
                break;

            case "EMPLOYEE_LEAVE_HISTORY":
                cmd = new SqlCommand("[dbo].[GetReport_EmployeeLeaveHistory]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@RequestedScope", SqlDbType.NVarChar, 50) { Value = (object?)filters.GetValueOrDefault("RequestedScope") ?? resolvedScope });
                cmd.Parameters.Add(new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("EmployeeID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("DepartmentID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@LeaveTypeID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("LeaveTypeID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@RequestStatus", SqlDbType.NVarChar, 50) { Value = (object?)ParseStringOrNull(filters.GetValueOrDefault("RequestStatus")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@StartDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("StartDate")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@EndDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("EndDate")) ?? DBNull.Value });
                break;

            case "EMPLOYEE_LEAVE_UTILIZATION":
                cmd = new SqlCommand("[dbo].[GetReport_EmployeeLeaveUtilization]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@RequestedScope", SqlDbType.NVarChar, 50) { Value = (object?)filters.GetValueOrDefault("RequestedScope") ?? resolvedScope });
                cmd.Parameters.Add(new SqlParameter("@Year", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("Year")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("DepartmentID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("EmployeeID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@LeaveTypeID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("LeaveTypeID")) ?? DBNull.Value });
                break;

            case "LEAVE_REQUEST_REGISTER":
                cmd = new SqlCommand("[dbo].[GetReport_LeaveRequestRegister]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@RequestedScope", SqlDbType.NVarChar, 50) { Value = (object?)filters.GetValueOrDefault("RequestedScope") ?? resolvedScope });
                cmd.Parameters.Add(new SqlParameter("@StartDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("StartDate")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@EndDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("EndDate")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("DepartmentID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("EmployeeID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@LeaveTypeID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("LeaveTypeID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@RequestStatus", SqlDbType.NVarChar, 50) { Value = (object?)ParseStringOrNull(filters.GetValueOrDefault("RequestStatus")) ?? DBNull.Value });
                break;

            case "LEAVE_STATUS_SUMMARY":
                cmd = new SqlCommand("[dbo].[GetReport_LeaveStatusSummary]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@RequestedScope", SqlDbType.NVarChar, 50) { Value = (object?)filters.GetValueOrDefault("RequestedScope") ?? resolvedScope });
                cmd.Parameters.Add(new SqlParameter("@Year", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("Year")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("DepartmentID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@StartDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("StartDate")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@EndDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("EndDate")) ?? DBNull.Value });
                break;

            case "LEAVE_BY_TYPE":
                cmd = new SqlCommand("[dbo].[GetReport_LeaveByType]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@RequestedScope", SqlDbType.NVarChar, 50) { Value = (object?)filters.GetValueOrDefault("RequestedScope") ?? resolvedScope });
                cmd.Parameters.Add(new SqlParameter("@Year", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("Year")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("DepartmentID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@LeaveTypeID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("LeaveTypeID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@StartDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("StartDate")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@EndDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("EndDate")) ?? DBNull.Value });
                break;

            case "EMPLOYEES_ON_LEAVE":
                cmd = new SqlCommand("[dbo].[GetReport_EmployeesOnLeave]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@RequestedScope", SqlDbType.NVarChar, 50) { Value = (object?)filters.GetValueOrDefault("RequestedScope") ?? resolvedScope });
                cmd.Parameters.Add(new SqlParameter("@StartDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("StartDate")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@EndDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("EndDate")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("DepartmentID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@LeaveTypeID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("LeaveTypeID")) ?? DBNull.Value });
                break;

            case "DEPARTMENT_LEAVE_SUMMARY":
                cmd = new SqlCommand("[dbo].[GetReport_DepartmentLeaveSummary]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@RequestedScope", SqlDbType.NVarChar, 50) { Value = (object?)filters.GetValueOrDefault("RequestedScope") ?? resolvedScope });
                cmd.Parameters.Add(new SqlParameter("@Year", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("Year")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("DepartmentID")) ?? DBNull.Value });
                break;

            case "LEAVE_CANCELLATION_REPORT":
                cmd = new SqlCommand("[dbo].[GetReport_LeaveCancellation]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@RequestedScope", SqlDbType.NVarChar, 50) { Value = (object?)filters.GetValueOrDefault("RequestedScope") ?? resolvedScope });
                cmd.Parameters.Add(new SqlParameter("@StartDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("StartDate")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@EndDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("EndDate")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("DepartmentID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("EmployeeID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@RequestStatus", SqlDbType.NVarChar, 50) { Value = (object?)ParseStringOrNull(filters.GetValueOrDefault("RequestStatus")) ?? DBNull.Value });
                break;

            case "LEAVE_BALANCE_ADJUSTMENT_HISTORY":
                cmd = new SqlCommand("[dbo].[GetReport_LeaveBalanceAdjustmentHistory]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@RequestedScope", SqlDbType.NVarChar, 50) { Value = (object?)filters.GetValueOrDefault("RequestedScope") ?? resolvedScope });
                cmd.Parameters.Add(new SqlParameter("@Year", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("Year")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("DepartmentID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("EmployeeID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@LeaveTypeID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("LeaveTypeID")) ?? DBNull.Value });
                break;

            case "LEAVE_APPROVAL_HISTORY":
                cmd = new SqlCommand("[dbo].[GetReport_LeaveApprovalHistory]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@RequestedScope", SqlDbType.NVarChar, 50) { Value = (object?)filters.GetValueOrDefault("RequestedScope") ?? resolvedScope });
                cmd.Parameters.Add(new SqlParameter("@StartDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("StartDate")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@EndDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("EndDate")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("DepartmentID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("EmployeeID")) ?? DBNull.Value });
                break;

            case "LEAVE_APPROVAL_TURNAROUND":
                cmd = new SqlCommand("[dbo].[GetReport_LeaveApprovalTurnaround]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@RequestedScope", SqlDbType.NVarChar, 50) { Value = (object?)filters.GetValueOrDefault("RequestedScope") ?? resolvedScope });
                cmd.Parameters.Add(new SqlParameter("@StartDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("StartDate")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@EndDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("EndDate")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("DepartmentID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@RequestStatus", SqlDbType.NVarChar, 50) { Value = (object?)ParseStringOrNull(filters.GetValueOrDefault("RequestStatus")) ?? DBNull.Value });
                break;

            case "LEAVE_TREND_SUMMARY":
                cmd = new SqlCommand("[dbo].[GetReport_LeaveTrendSummary]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@RequestedScope", SqlDbType.NVarChar, 50) { Value = (object?)filters.GetValueOrDefault("RequestedScope") ?? resolvedScope });
                cmd.Parameters.Add(new SqlParameter("@Year", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("Year")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("DepartmentID")) ?? DBNull.Value });
                break;

            case "ATTENDANCE_MONTHLY_SUMMARY":
                cmd = new SqlCommand("[dbo].[GetReport_MonthlyAttendanceSummary]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@RequestedScope", SqlDbType.NVarChar, 50) { Value = (object?)filters.GetValueOrDefault("RequestedScope") ?? resolvedScope });
                cmd.Parameters.Add(new SqlParameter("@Year", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("Year")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@Month", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("Month")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("DepartmentID")) ?? DBNull.Value });
                break;

            case "PAYROLL_REGISTER":
                cmd = new SqlCommand("[dbo].[GetReport_PayrollRegister]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@PayrollPeriodID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("PayrollPeriodID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@RequestedScope", SqlDbType.NVarChar, 50) { Value = (object?)filters.GetValueOrDefault("RequestedScope") ?? resolvedScope });
                cmd.Parameters.Add(new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("DepartmentID")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@EmployeeID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("EmployeeID")) ?? DBNull.Value });
                break;

            case "PAYROLL_SUMMARY":
                cmd = new SqlCommand("[dbo].[GetReport_PayrollSummary]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@RequestedScope", SqlDbType.NVarChar, 50) { Value = (object?)filters.GetValueOrDefault("RequestedScope") ?? resolvedScope });
                cmd.Parameters.Add(new SqlParameter("@Year", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("Year")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("DepartmentID")) ?? DBNull.Value });
                break;

            case "ORG_HIERARCHY_REPORT":
                cmd = new SqlCommand("[dbo].[GetReport_OrganizationHierarchy]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@RequestedScope", SqlDbType.NVarChar, 50) { Value = (object?)filters.GetValueOrDefault("RequestedScope") ?? resolvedScope });
                cmd.Parameters.Add(new SqlParameter("@DepartmentID", SqlDbType.Int) { Value = (object?)ParseIntOrNull(filters.GetValueOrDefault("DepartmentID")) ?? DBNull.Value });
                break;

            case "AUDIT_TRAIL_REPORT":
                cmd = new SqlCommand("[dbo].[GetReport_AuditTrail]", con) { CommandType = CommandType.StoredProcedure };
                cmd.Parameters.Add(new SqlParameter("@LoginID", SqlDbType.NVarChar, 100) { Value = userId });
                cmd.Parameters.Add(new SqlParameter("@StartDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("StartDate")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@EndDate", SqlDbType.Date) { Value = (object?)ParseDateOrNull(filters.GetValueOrDefault("EndDate")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@Action", SqlDbType.NVarChar, 50) { Value = (object?)ParseStringOrNull(filters.GetValueOrDefault("Action")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@ModuleName", SqlDbType.NVarChar, 100) { Value = (object?)ParseStringOrNull(filters.GetValueOrDefault("ModuleName")) ?? DBNull.Value });
                cmd.Parameters.Add(new SqlParameter("@SearchTerm", SqlDbType.NVarChar, 100) { Value = (object?)ParseStringOrNull(filters.GetValueOrDefault("SearchTerm")) ?? DBNull.Value });
                break;

            default:
                throw new InvalidOperationException($"Unsupported report code: '{reportCode}'");
        }

        return cmd;
    }

    // Performs log execution audit for this feature.
    private async Task LogExecutionAuditAsync(
        string reportCode,
        string exportFormat,
        string resolvedScope,
        Dictionary<string, string?> filters,
        int recordCount,
        long fileSizeBytes,
        string? fileName,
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

            await cmd.ExecuteNonQueryAsync();
        }
        catch (Exception ex)
        {
            // Do not fail user operation if audit insert encounters transient issue, but log it
            _logger.LogError(ex, "Failed to write audit export log for report {ReportCode}", reportCode);
        }
    }

    // Converts data through parse date or null into the expected format.
    private static object ParseDateOrNull(string? val)
    {
        if (DateTime.TryParse(val, out var dt))
            return dt.Date;
        return DBNull.Value;
    }

    // Converts data through parse int or null into the expected format.
    private static object ParseIntOrNull(string? val)
    {
        if (int.TryParse(val, out var i))
            return i;
        return DBNull.Value;
    }

    // Converts data through parse string or null into the expected format.
    private static object ParseStringOrNull(string? val)
    {
        if (string.IsNullOrWhiteSpace(val) || val.Equals("ALL", StringComparison.OrdinalIgnoreCase))
            return DBNull.Value;
        return val.Trim();
    }

    // Performs split camel case for this feature.
    private static string SplitCamelCase(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        var spaced = Regex.Replace(input, "(\\B[A-Z])", " $1");
        return spaced.Replace("I D", "ID");
    }

    // Performs determine data type for this feature.
    private static string DetermineDataType(Type type, string colName)
    {
        var lower = colName.ToLowerInvariant();

        // 1. Identifiers, codes, numbers that should NEVER be formatted as amounts or summed
        if (lower.EndsWith("id") || lower.EndsWith("code") || lower.EndsWith("number") ||
            lower == "year" || lower == "month" || lower == "day" || lower == "calendaryear" ||
            lower == "payrollyear" || lower == "payrollmonth" ||
            lower.Contains("sequence") || lower.Contains("order") || lower.Contains("index") ||
            lower.Contains("rank") || lower.Contains("level") || lower == "nic" || lower.Contains("masked") ||
            lower == "dayofweek" || lower.EndsWith("period") || lower.EndsWith("type") || lower.EndsWith("source") ||
            lower.EndsWith("status") || lower.EndsWith("reason") || lower.EndsWith("name") || lower.EndsWith("title") ||
            lower.EndsWith("user") || lower.EndsWith("by") || lower.EndsWith("comments"))
        {
            return "string";
        }

        // 2. Badges / Booleans (e.g. IsHalfDay, IsLate, IsActive, IsFinalized)
        if (type == typeof(bool) || lower.StartsWith("is") || lower.StartsWith("has"))
        {
            return "badge";
        }

        // 3. Dates & Times
        if (type == typeof(DateTime) || type == typeof(DateOnly) || lower.EndsWith("date") || lower.EndsWith("time"))
        {
            return (colName.Contains("Time", StringComparison.OrdinalIgnoreCase) && !colName.EndsWith("Date", StringComparison.OrdinalIgnoreCase)) ? "datetime" : "date";
        }

        // 4. Day quantities: RequestedDays, AllocatedDays, WorkedDays, LeaveDays, ScheduledDays, TotalDays,
        // RemainingDays, CarriedDays, AdjustedDays, TotalEntitlement, Entitlement, LeaveBalance, AvailableBalance, etc.
        if (lower.EndsWith("days") || lower == "days" || lower.Contains("numberofdays") ||
            lower.Contains("daycount") || lower.Contains("entitlement") || lower.Contains("leavebalance") ||
            lower.Contains("availablebalance") || lower.Contains("daysperemployee") || lower == "requestedday" || lower == "workedday")
        {
            return "days";
        }

        // 5. Hour quantities: WorkedHours, OvertimeHours, TotalHours, StandardHours, TurnaroundHours, etc.
        if (lower.EndsWith("hours") || lower == "hours")
        {
            return "hours";
        }

        // 6. Minute quantities: WorkedMinutes, OvertimeMinutes, LateMinutes, etc.
        if (lower.EndsWith("minutes") || lower.EndsWith("mins"))
        {
            return "minutes";
        }

        // 7. Percentages & Multipliers
        if (lower.Contains("percent") || lower.EndsWith("pct") || lower.EndsWith("rate") || lower.EndsWith("ratio"))
        {
            return "percentage";
        }
        if (lower.Contains("multiplier") || lower.EndsWith("factor"))
        {
            return "multiplier";
        }

        // 8. Whole Counts: EmployeeCount, RequestCount, RecordCount, Headcount, LateCount, TotalRecords, TotalRequests, TotalEmployees, etc.
        if (lower.EndsWith("count") || lower.Contains("headcount") || lower.EndsWith("records") ||
            lower.EndsWith("employees") || lower.EndsWith("requests") || lower.Contains("recorded"))
        {
            return "count";
        }

        // 9. Monetary Currency amounts: Salary, Allowances, Deductions, Net, Gross, Earnings, Cost, Amount, etc.
        if (lower.Contains("salary") || lower.Contains("amount") || lower.Contains("cost") ||
            lower.Contains("earning") || lower.Contains("allowance") || lower.Contains("deduction") ||
            lower.Contains("pay") || lower.Contains("wage") || lower.Contains("bonus") || lower.Contains("epf") || lower.Contains("etf"))
        {
            return "currency";
        }

        // 10. Fallback by SQL Column Type
        if (type == typeof(decimal) || type == typeof(double) || type == typeof(float))
        {
            return "currency";
        }

        if (type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(byte))
        {
            return "count";
        }

        return "string";
    }

    // Identifies whether a column is a measurable metric eligible for summary totals
    private static bool IsSumWorthyColumn(string dataType, string colName)
    {
        var lower = colName.ToLowerInvariant();
        if (lower.EndsWith("id") || lower.EndsWith("code") || lower.EndsWith("number") ||
            lower == "year" || lower == "month" || lower == "day" || lower == "calendaryear" ||
            lower == "payrollyear" || lower == "payrollmonth")
        {
            return false;
        }

        return dataType is "currency" or "days" or "hours" or "minutes" or "count" or "quantity";
    }

    // Performs determine alignment for this feature.
    private static string DetermineAlignment(string dataType)
    {
        return dataType switch
        {
            "currency" or "days" or "hours" or "minutes" or "count" or "quantity" or "number" or "percentage" or "multiplier" => "right",
            "date" or "datetime" or "badge" => "center",
            _ => "left"
        };
    }

    // Checks whether the sensitive column meets the required conditions.
    private static bool IsSensitiveColumn(string colName)
    {
        var lower = colName.ToLowerInvariant();
        return lower.Contains("salary") ||
               lower.Contains("earning") ||
               lower.Contains("deduction") ||
               lower.Contains("cost") ||
               lower.Contains("bank") ||
               lower.Contains("account") ||
               lower.Contains("nic");
    }

    // Returns the result produced by get category for report.
    private static string GetCategoryForReport(string reportCode) => reportCode.ToUpperInvariant() switch
    {
        "MY_ATTENDANCE" or "MY_LEAVE" or "MY_PAYSLIPS" => "MY_REPORTS",
        "TEAM_ATTENDANCE" or "TEAM_LEAVE" => "TEAM_REPORTS",
        "HR_EMPLOYEE_MASTER" => "HR_REPORTS",
        "HR_LEAVE_BALANCES" => "LEAVE_REPORTS",
        "EMPLOYEE_LEAVE_HISTORY" or "EMPLOYEE_LEAVE_BALANCE" or "EMPLOYEE_LEAVE_UTILIZATION" or
        "LEAVE_REQUEST_REGISTER" or "LEAVE_STATUS_SUMMARY" or "LEAVE_BY_TYPE" or
        "EMPLOYEES_ON_LEAVE" or "DEPARTMENT_LEAVE_SUMMARY" or "LEAVE_CANCELLATION_REPORT" or
        "LEAVE_BALANCE_ADJUSTMENT_HISTORY" or "LEAVE_APPROVAL_HISTORY" or
        "LEAVE_APPROVAL_TURNAROUND" or "LEAVE_TREND_SUMMARY" => "LEAVE",
        "ATTENDANCE_MONTHLY_SUMMARY" => "ATTENDANCE_REPORTS",
        "PAYROLL_REGISTER" or "PAYROLL_SUMMARY" => "PAYROLL_REPORTS",
        "ORG_HIERARCHY_REPORT" => "EXECUTIVE_REPORTS",
        "AUDIT_TRAIL_REPORT" => "AUDIT_REPORTS",
        _ => "GENERAL_REPORTS"
    };
}

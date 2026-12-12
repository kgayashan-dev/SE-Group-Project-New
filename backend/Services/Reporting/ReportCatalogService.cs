using System.Data;
using System.Data.SqlClient;
using backend.Model;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace backend.Services.Reporting;

// Provides the report catalog business operations used by the application.
public class ReportCatalogService : IReportCatalogService
{
    private readonly string _connectionString;
    private readonly ILogger<ReportCatalogService> _logger;

    public ReportCatalogService(IConfiguration configuration, ILogger<ReportCatalogService> logger)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection string is not configured.");
        _logger = logger;
    }

    // Checks whether the access id meets the required conditions.
    private async Task<bool> HasAccessIdAsync(SqlConnection con, string userId, int accessId)
    {
        const string checkSql = @"
            SELECT CASE WHEN (
                -- 1. Explicit user-specific grant
                EXISTS (
                    SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usa
                    JOIN [dbo].[GP_Users] u ON (usa.[LoginID] = u.[LoginID] OR usa.[LoginID] = u.[UserName])
                    WHERE (LOWER(u.[UserName]) = LOWER(@LoginID) OR LOWER(u.[LoginID]) = LOWER(@LoginID) OR LOWER(u.[Email]) = LOWER(@LoginID))
                      AND usa.[AccessID] = @AccessID AND usa.[IsActive] = 1
                )
                -- 2. Role-based grant (requires active role & assignment, and NO explicit user revocation)
                OR (
                    EXISTS (
                        SELECT 1
                        FROM [dbo].[GP_Users] u
                        JOIN [dbo].[GP_RoleWiseUsers] ru ON (ru.[UserID] = u.[LoginID] OR ru.[UserID] = u.[UserName])
                        JOIN [dbo].[GP_UserRoles] ur ON ru.[RoleID] = ur.[RoleID]
                        LEFT JOIN [dbo].[RoleWiseMenuAccess] rma1 ON rma1.[RoleID] = ru.[RoleID] AND rma1.[AccessID] = @AccessID AND rma1.[IsActive] = 1
                        LEFT JOIN [dbo].[GP_RoleWiseMenuAccess] rma2 ON rma2.[RoleID] = ru.[RoleID] AND rma2.[AccessID] = @AccessID AND rma2.[IsActive] = 1
                        WHERE (LOWER(u.[UserName]) = LOWER(@LoginID) OR LOWER(u.[LoginID]) = LOWER(@LoginID) OR LOWER(u.[Email]) = LOWER(@LoginID))
                          AND ru.[IsActive] = 1 AND ur.[IsActive] = 1
                          AND (rma1.[AccessID] IS NOT NULL OR rma2.[AccessID] IS NOT NULL)
                    )
                    AND NOT EXISTS (
                        SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usaDeny
                        JOIN [dbo].[GP_Users] uDeny ON (usaDeny.[LoginID] = uDeny.[LoginID] OR usaDeny.[LoginID] = uDeny.[UserName])
                        WHERE (LOWER(uDeny.[UserName]) = LOWER(@LoginID) OR LOWER(uDeny.[LoginID]) = LOWER(@LoginID) OR LOWER(uDeny.[Email]) = LOWER(@LoginID))
                          AND usaDeny.[AccessID] = @AccessID AND usaDeny.[IsActive] = 0
                    )
                )
            ) THEN 1 ELSE 0 END;";

        using var cmd = new SqlCommand(checkSql, con);
        cmd.Parameters.AddWithValue("@LoginID", userId.Trim());
        cmd.Parameters.AddWithValue("@AccessID", accessId);
        var res = await cmd.ExecuteScalarAsync();
        return Convert.ToInt32(res) == 1;
    }

    // Returns the result produced by get catalog.
    public async Task<List<ReportDefinitionDTO>> GetCatalogAsync(string userId)
    {
        var list = new List<ReportDefinitionDTO>();

        using var con = new SqlConnection(_connectionString);
        await con.OpenAsync();

        bool hasPortalAccess = await HasAccessIdAsync(con, userId, 3002);
        bool hasMyReportsAccess = await HasAccessIdAsync(con, userId, 3101);

        // Require at least Enterprise Reports Portal (3002) OR My Reports self-service (3101)
        if (!hasPortalAccess && !hasMyReportsAccess)
        {
            return list;
        }

        string sql = @"
            SELECT
                d.[ReportID], d.[ReportCode], d.[ReportName], d.[Description], d.[ReportCategory],
                d.[RequiredAccessID], d.[DefaultScope], d.[AllowedScopes],
                d.[ContainsPersonalData], d.[ContainsSalaryData], d.[ContainsBankData], d.[ContainsAuditData],
                d.[SupportsScreen], d.[SupportsPDF], d.[SupportsExcel], d.[SupportsCSV],
                d.[MaximumScreenRows], d.[MaximumExportRows], d.[SortOrder], d.[IsActive]
            FROM [dbo].[GP_ReportDefinitions] d
            WHERE d.[IsActive] = 1" +
            (!hasPortalAccess ? " AND d.[RequiredAccessID] = 3101 " : "") + @"
              AND (
                  -- 1. Explicit user-specific grant
                  EXISTS (
                      SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usa
                      JOIN [dbo].[GP_Users] u ON (usa.[LoginID] = u.[LoginID] OR usa.[LoginID] = u.[UserName])
                      WHERE (LOWER(u.[UserName]) = LOWER(@LoginID) OR LOWER(u.[LoginID]) = LOWER(@LoginID) OR LOWER(u.[Email]) = LOWER(@LoginID))
                        AND usa.[AccessID] = d.[RequiredAccessID] AND usa.[IsActive] = 1
                  )
                  -- 2. Role-based grant (requires active role & assignment, and NO explicit user revocation)
                  OR (
                      EXISTS (
                          SELECT 1
                          FROM [dbo].[GP_Users] u
                          JOIN [dbo].[GP_RoleWiseUsers] ru ON (ru.[UserID] = u.[LoginID] OR ru.[UserID] = u.[UserName])
                          JOIN [dbo].[GP_UserRoles] ur ON ru.[RoleID] = ur.[RoleID]
                          LEFT JOIN [dbo].[RoleWiseMenuAccess] rma1 ON rma1.[RoleID] = ru.[RoleID] AND rma1.[AccessID] = d.[RequiredAccessID] AND rma1.[IsActive] = 1
                          LEFT JOIN [dbo].[GP_RoleWiseMenuAccess] rma2 ON rma2.[RoleID] = ru.[RoleID] AND rma2.[AccessID] = d.[RequiredAccessID] AND rma2.[IsActive] = 1
                          WHERE (LOWER(u.[UserName]) = LOWER(@LoginID) OR LOWER(u.[LoginID]) = LOWER(@LoginID) OR LOWER(u.[Email]) = LOWER(@LoginID))
                            AND ru.[IsActive] = 1 AND ur.[IsActive] = 1
                            AND (rma1.[AccessID] IS NOT NULL OR rma2.[AccessID] IS NOT NULL)
                      )
                      AND NOT EXISTS (
                          SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usaDeny
                          JOIN [dbo].[GP_Users] uDeny ON (usaDeny.[LoginID] = uDeny.[LoginID] OR usaDeny.[LoginID] = uDeny.[UserName])
                          WHERE (LOWER(uDeny.[UserName]) = LOWER(@LoginID) OR LOWER(uDeny.[LoginID]) = LOWER(@LoginID) OR LOWER(uDeny.[Email]) = LOWER(@LoginID))
                            AND usaDeny.[AccessID] = d.[RequiredAccessID] AND usaDeny.[IsActive] = 0
                      )
                  )
              )
            ORDER BY d.[SortOrder], d.[ReportName];";

        using var cmd = new SqlCommand(sql, con);
        cmd.Parameters.AddWithValue("@LoginID", userId.Trim());

        using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var def = MapReportDefinition(reader);
            def.SupportedFilters = GetFiltersForReport(def.ReportCode, def.AllowedScopes);
            list.Add(def);
        }

        return list;
    }

    // Returns the result produced by get definition.
    public async Task<ReportDefinitionDTO?> GetDefinitionAsync(string reportCode, string userId)
    {
        using var con = new SqlConnection(_connectionString);
        await con.OpenAsync();

        bool hasPortalAccess = await HasAccessIdAsync(con, userId, 3002);
        bool hasMyReportsAccess = await HasAccessIdAsync(con, userId, 3101);

        // Require at least Enterprise Reports Portal (3002) OR My Reports self-service (3101)
        if (!hasPortalAccess && !hasMyReportsAccess)
        {
            return null;
        }

        string sql = @"
            SELECT
                d.[ReportID], d.[ReportCode], d.[ReportName], d.[Description], d.[ReportCategory],
                d.[RequiredAccessID], d.[DefaultScope], d.[AllowedScopes],
                d.[ContainsPersonalData], d.[ContainsSalaryData], d.[ContainsBankData], d.[ContainsAuditData],
                d.[SupportsScreen], d.[SupportsPDF], d.[SupportsExcel], d.[SupportsCSV],
                d.[MaximumScreenRows], d.[MaximumExportRows], d.[SortOrder], d.[IsActive]
            FROM [dbo].[GP_ReportDefinitions] d
            WHERE d.[ReportCode] = @ReportCode
              AND d.[IsActive] = 1" +
              (!hasPortalAccess ? " AND d.[RequiredAccessID] = 3101 " : "") + @"
              AND (
                  -- 1. Explicit user-specific grant
                  EXISTS (
                      SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usa
                      JOIN [dbo].[GP_Users] u ON (usa.[LoginID] = u.[LoginID] OR usa.[LoginID] = u.[UserName])
                      WHERE (LOWER(u.[UserName]) = LOWER(@LoginID) OR LOWER(u.[LoginID]) = LOWER(@LoginID) OR LOWER(u.[Email]) = LOWER(@LoginID))
                        AND usa.[AccessID] = d.[RequiredAccessID] AND usa.[IsActive] = 1
                  )
                  -- 2. Role-based grant (requires active role & assignment, and NO explicit user revocation)
                  OR (
                      EXISTS (
                          SELECT 1
                          FROM [dbo].[GP_Users] u
                          JOIN [dbo].[GP_RoleWiseUsers] ru ON (ru.[UserID] = u.[LoginID] OR ru.[UserID] = u.[UserName])
                          JOIN [dbo].[GP_UserRoles] ur ON ru.[RoleID] = ur.[RoleID]
                          LEFT JOIN [dbo].[RoleWiseMenuAccess] rma1 ON rma1.[RoleID] = ru.[RoleID] AND rma1.[AccessID] = d.[RequiredAccessID] AND rma1.[IsActive] = 1
                          LEFT JOIN [dbo].[GP_RoleWiseMenuAccess] rma2 ON rma2.[RoleID] = ru.[RoleID] AND rma2.[AccessID] = d.[RequiredAccessID] AND rma2.[IsActive] = 1
                          WHERE (LOWER(u.[UserName]) = LOWER(@LoginID) OR LOWER(u.[LoginID]) = LOWER(@LoginID) OR LOWER(u.[Email]) = LOWER(@LoginID))
                            AND ru.[IsActive] = 1 AND ur.[IsActive] = 1
                            AND (rma1.[AccessID] IS NOT NULL OR rma2.[AccessID] IS NOT NULL)
                      )
                      AND NOT EXISTS (
                          SELECT 1 FROM [dbo].[GP_UserSpecificAccess] usaDeny
                          JOIN [dbo].[GP_Users] uDeny ON (usaDeny.[LoginID] = uDeny.[LoginID] OR usaDeny.[LoginID] = uDeny.[UserName])
                          WHERE (LOWER(uDeny.[UserName]) = LOWER(@LoginID) OR LOWER(uDeny.[LoginID]) = LOWER(@LoginID) OR LOWER(uDeny.[Email]) = LOWER(@LoginID))
                            AND usaDeny.[AccessID] = d.[RequiredAccessID] AND usaDeny.[IsActive] = 0
                      )
                  )
              );";

        using var cmd = new SqlCommand(sql, con);
        cmd.Parameters.AddWithValue("@ReportCode", reportCode.Trim());
        cmd.Parameters.AddWithValue("@LoginID", userId.Trim());

        using var reader = await cmd.ExecuteReaderAsync();
        if (await reader.ReadAsync())
        {
            var def = MapReportDefinition(reader);
            def.SupportedFilters = GetFiltersForReport(def.ReportCode, def.AllowedScopes);
            return def;
        }

        return null;
    }

    // Converts data through map report definition into the expected format.
    private static ReportDefinitionDTO MapReportDefinition(SqlDataReader reader)
    {
        return new ReportDefinitionDTO
        {
            ReportID = reader.GetInt32(reader.GetOrdinal("ReportID")),
            ReportCode = reader.GetString(reader.GetOrdinal("ReportCode")),
            ReportName = reader.GetString(reader.GetOrdinal("ReportName")),
            Description = reader.IsDBNull(reader.GetOrdinal("Description")) ? null : reader.GetString(reader.GetOrdinal("Description")),
            ReportCategory = reader.GetString(reader.GetOrdinal("ReportCategory")),
            RequiredAccessID = reader.GetInt32(reader.GetOrdinal("RequiredAccessID")),
            DefaultScope = reader.GetString(reader.GetOrdinal("DefaultScope")),
            AllowedScopes = reader.GetString(reader.GetOrdinal("AllowedScopes")),
            ContainsPersonalData = reader.GetBoolean(reader.GetOrdinal("ContainsPersonalData")),
            ContainsSalaryData = reader.GetBoolean(reader.GetOrdinal("ContainsSalaryData")),
            ContainsBankData = reader.GetBoolean(reader.GetOrdinal("ContainsBankData")),
            ContainsAuditData = reader.GetBoolean(reader.GetOrdinal("ContainsAuditData")),
            SupportsScreen = reader.GetBoolean(reader.GetOrdinal("SupportsScreen")),
            SupportsPDF = reader.GetBoolean(reader.GetOrdinal("SupportsPDF")),
            SupportsExcel = reader.GetBoolean(reader.GetOrdinal("SupportsExcel")),
            SupportsCSV = reader.GetBoolean(reader.GetOrdinal("SupportsCSV")),
            MaximumScreenRows = reader.GetInt32(reader.GetOrdinal("MaximumScreenRows")),
            MaximumExportRows = reader.GetInt32(reader.GetOrdinal("MaximumExportRows")),
            SortOrder = reader.GetInt32(reader.GetOrdinal("SortOrder")),
            IsActive = reader.GetBoolean(reader.GetOrdinal("IsActive"))
        };
    }

    // Returns the result produced by get filters for report.
    private static List<ReportFilterDefinitionDTO> GetFiltersForReport(string reportCode, string allowedScopes)
    {
        var filters = new List<ReportFilterDefinitionDTO>();

        // If report supports multiple scopes, add Scope Selector
        var scopes = allowedScopes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (scopes.Length > 1)
        {
            var scopeFilter = new ReportFilterDefinitionDTO
            {
                FilterKey = "RequestedScope",
                Label = "Reporting Scope",
                DataType = "select",
                IsRequired = false,
                DefaultValue = scopes[0]
            };
            foreach (var s in scopes)
            {
                scopeFilter.Options.Add(new ReportFilterOptionDTO
                {
                    Value = s,
                    Label = FormatScopeLabel(s)
                });
            }
            filters.Add(scopeFilter);
        }

        switch (reportCode.ToUpperInvariant())
        {
            case "MY_ATTENDANCE":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "StartDate",
                    Label = "From Date",
                    DataType = "date",
                    DefaultValue = DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd")
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "EndDate",
                    Label = "To Date",
                    DataType = "date",
                    DefaultValue = DateTime.Today.ToString("yyyy-MM-dd")
                });
                break;

            case "MY_LEAVE":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "StartDate",
                    Label = "From Date",
                    DataType = "date",
                    DefaultValue = new DateTime(DateTime.Today.Year, 1, 1).ToString("yyyy-MM-dd")
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "EndDate",
                    Label = "To Date",
                    DataType = "date",
                    DefaultValue = new DateTime(DateTime.Today.Year, 12, 31).ToString("yyyy-MM-dd")
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "LeaveTypeID",
                    Label = "Leave Type",
                    DataType = "select",
                    Options = new List<ReportFilterOptionDTO>
                    {
                        new() { Value = "", Label = "All Leave Types" },
                        new() { Value = "1", Label = "Annual Leave" },
                        new() { Value = "2", Label = "Casual Leave" },
                        new() { Value = "3", Label = "Medical Leave" }
                    }
                });
                break;

            case "MY_PAYSLIPS":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "Year",
                    Label = "Payroll Year",
                    DataType = "number",
                    DefaultValue = DateTime.Today.Year.ToString()
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "PayrollPeriodID",
                    Label = "Specific Period",
                    DataType = "select",
                    Options = new List<ReportFilterOptionDTO>
                    {
                        new() { Value = "", Label = "All Periods in Year" }
                    }
                });
                break;

            case "TEAM_ATTENDANCE":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "AttendanceDate",
                    Label = "Attendance Date",
                    DataType = "date",
                    DefaultValue = DateTime.Today.ToString("yyyy-MM-dd")
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "DepartmentID",
                    Label = "Department",
                    DataType = "department"
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "EmployeeID",
                    Label = "Employee",
                    DataType = "employee"
                });
                break;

            case "TEAM_LEAVE":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "StartDate",
                    Label = "From Date",
                    DataType = "date",
                    DefaultValue = new DateTime(DateTime.Today.Year, 1, 1).ToString("yyyy-MM-dd")
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "EndDate",
                    Label = "To Date",
                    DataType = "date",
                    DefaultValue = new DateTime(DateTime.Today.Year, 12, 31).ToString("yyyy-MM-dd")
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "DepartmentID",
                    Label = "Department",
                    DataType = "department"
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "LeaveTypeID",
                    Label = "Leave Type",
                    DataType = "select",
                    Options = new List<ReportFilterOptionDTO>
                    {
                        new() { Value = "", Label = "All Leave Types" },
                        new() { Value = "1", Label = "Annual Leave" },
                        new() { Value = "2", Label = "Casual Leave" },
                        new() { Value = "3", Label = "Medical Leave" }
                    }
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "ApprovalStatus",
                    Label = "Approval Status",
                    DataType = "select",
                    Options = new List<ReportFilterOptionDTO>
                    {
                        new() { Value = "ALL", Label = "All Statuses" },
                        new() { Value = "Pending", Label = "Pending" },
                        new() { Value = "Approved", Label = "Approved" },
                        new() { Value = "Rejected", Label = "Rejected" }
                    }
                });
                break;

            case "HR_EMPLOYEE_MASTER":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "DepartmentID",
                    Label = "Department",
                    DataType = "department"
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "DesignationID",
                    Label = "Designation",
                    DataType = "designation"
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "EmploymentStatus",
                    Label = "Employment Status",
                    DataType = "select",
                    Options = new List<ReportFilterOptionDTO>
                    {
                        new() { Value = "ALL", Label = "All Statuses" },
                        new() { Value = "Active", Label = "Active" },
                        new() { Value = "Inactive", Label = "Inactive" },
                        new() { Value = "Terminated", Label = "Terminated" },
                        new() { Value = "Probation", Label = "Probation" }
                    }
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "SearchTerm",
                    Label = "Search (Name, No, NIC, Email)",
                    DataType = "text"
                });
                break;

            case "HR_LEAVE_BALANCES":
            case "EMPLOYEE_LEAVE_BALANCE":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "Year",
                    Label = "Leave Year",
                    DataType = "number",
                    DefaultValue = DateTime.Today.Year.ToString()
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "DepartmentID",
                    Label = "Department",
                    DataType = "department"
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "EmployeeID",
                    Label = "Employee",
                    DataType = "employee"
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "LeaveTypeID",
                    Label = "Leave Type",
                    DataType = "select",
                    Options = new List<ReportFilterOptionDTO>
                    {
                        new() { Value = "", Label = "All Types" },
                        new() { Value = "1", Label = "Annual Leave" },
                        new() { Value = "2", Label = "Casual Leave" },
                        new() { Value = "3", Label = "Medical Leave" }
                    }
                });
                break;

            case "EMPLOYEE_LEAVE_HISTORY":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "EmployeeID",
                    Label = "Employee",
                    DataType = "employee"
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "DepartmentID",
                    Label = "Department",
                    DataType = "department"
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "LeaveTypeID",
                    Label = "Leave Type",
                    DataType = "select",
                    Options = new List<ReportFilterOptionDTO>
                    {
                        new() { Value = "", Label = "All Types" },
                        new() { Value = "1", Label = "Annual Leave" },
                        new() { Value = "2", Label = "Casual Leave" },
                        new() { Value = "3", Label = "Medical Leave" }
                    }
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "RequestStatus",
                    Label = "Status",
                    DataType = "select",
                    Options = new List<ReportFilterOptionDTO>
                    {
                        new() { Value = "ALL", Label = "All Statuses" },
                        new() { Value = "Pending Manager", Label = "Pending Manager" },
                        new() { Value = "Pending HR", Label = "Pending HR" },
                        new() { Value = "Approved", Label = "Approved" },
                        new() { Value = "Rejected", Label = "Rejected" },
                        new() { Value = "Cancelled", Label = "Cancelled" },
                        new() { Value = "Returned", Label = "Returned" }
                    }
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "StartDate",
                    Label = "From Date",
                    DataType = "date",
                    DefaultValue = new DateTime(DateTime.Today.Year, 1, 1).ToString("yyyy-MM-dd")
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "EndDate",
                    Label = "To Date",
                    DataType = "date",
                    DefaultValue = new DateTime(DateTime.Today.Year, 12, 31).ToString("yyyy-MM-dd")
                });
                break;

            case "EMPLOYEE_LEAVE_UTILIZATION":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "Year",
                    Label = "Leave Year",
                    DataType = "number",
                    DefaultValue = DateTime.Today.Year.ToString()
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "DepartmentID",
                    Label = "Department",
                    DataType = "department"
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "EmployeeID",
                    Label = "Employee",
                    DataType = "employee"
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "LeaveTypeID",
                    Label = "Leave Type",
                    DataType = "select",
                    Options = new List<ReportFilterOptionDTO>
                    {
                        new() { Value = "", Label = "All Types" },
                        new() { Value = "1", Label = "Annual Leave" },
                        new() { Value = "2", Label = "Casual Leave" },
                        new() { Value = "3", Label = "Medical Leave" }
                    }
                });
                break;

            case "LEAVE_REQUEST_REGISTER":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "StartDate",
                    Label = "From Date",
                    DataType = "date",
                    DefaultValue = new DateTime(DateTime.Today.Year, 1, 1).ToString("yyyy-MM-dd")
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "EndDate",
                    Label = "To Date",
                    DataType = "date",
                    DefaultValue = new DateTime(DateTime.Today.Year, 12, 31).ToString("yyyy-MM-dd")
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "DepartmentID",
                    Label = "Department",
                    DataType = "department"
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "EmployeeID",
                    Label = "Employee",
                    DataType = "employee"
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "LeaveTypeID",
                    Label = "Leave Type",
                    DataType = "select",
                    Options = new List<ReportFilterOptionDTO>
                    {
                        new() { Value = "", Label = "All Types" },
                        new() { Value = "1", Label = "Annual Leave" },
                        new() { Value = "2", Label = "Casual Leave" },
                        new() { Value = "3", Label = "Medical Leave" }
                    }
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "RequestStatus",
                    Label = "Status",
                    DataType = "select",
                    Options = new List<ReportFilterOptionDTO>
                    {
                        new() { Value = "ALL", Label = "All Statuses" },
                        new() { Value = "Pending Manager", Label = "Pending Manager" },
                        new() { Value = "Pending HR", Label = "Pending HR" },
                        new() { Value = "Approved", Label = "Approved" },
                        new() { Value = "Rejected", Label = "Rejected" },
                        new() { Value = "Cancelled", Label = "Cancelled" },
                        new() { Value = "Returned", Label = "Returned" }
                    }
                });
                break;

            case "LEAVE_STATUS_SUMMARY":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "Year",
                    Label = "Leave Year",
                    DataType = "number",
                    DefaultValue = DateTime.Today.Year.ToString()
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "DepartmentID",
                    Label = "Department",
                    DataType = "department"
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "StartDate",
                    Label = "From Date",
                    DataType = "date",
                    DefaultValue = new DateTime(DateTime.Today.Year, 1, 1).ToString("yyyy-MM-dd")
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "EndDate",
                    Label = "To Date",
                    DataType = "date",
                    DefaultValue = new DateTime(DateTime.Today.Year, 12, 31).ToString("yyyy-MM-dd")
                });
                break;

            case "LEAVE_BY_TYPE":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "Year",
                    Label = "Leave Year",
                    DataType = "number",
                    DefaultValue = DateTime.Today.Year.ToString()
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "DepartmentID",
                    Label = "Department",
                    DataType = "department"
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "StartDate",
                    Label = "From Date",
                    DataType = "date",
                    DefaultValue = new DateTime(DateTime.Today.Year, 1, 1).ToString("yyyy-MM-dd")
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "EndDate",
                    Label = "To Date",
                    DataType = "date",
                    DefaultValue = new DateTime(DateTime.Today.Year, 12, 31).ToString("yyyy-MM-dd")
                });
                break;

            case "EMPLOYEES_ON_LEAVE":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "StartDate",
                    Label = "From Date",
                    DataType = "date",
                    DefaultValue = DateTime.Today.ToString("yyyy-MM-dd")
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "EndDate",
                    Label = "To Date",
                    DataType = "date",
                    DefaultValue = DateTime.Today.AddDays(14).ToString("yyyy-MM-dd")
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "DepartmentID",
                    Label = "Department",
                    DataType = "department"
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "LeaveTypeID",
                    Label = "Leave Type",
                    DataType = "select",
                    Options = new List<ReportFilterOptionDTO>
                    {
                        new() { Value = "", Label = "All Types" },
                        new() { Value = "1", Label = "Annual Leave" },
                        new() { Value = "2", Label = "Casual Leave" },
                        new() { Value = "3", Label = "Medical Leave" }
                    }
                });
                break;

            case "DEPARTMENT_LEAVE_SUMMARY":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "Year",
                    Label = "Leave Year",
                    DataType = "number",
                    DefaultValue = DateTime.Today.Year.ToString()
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "DepartmentID",
                    Label = "Department",
                    DataType = "department"
                });
                break;

            case "LEAVE_CANCELLATION_REPORT":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "StartDate",
                    Label = "From Date",
                    DataType = "date",
                    DefaultValue = new DateTime(DateTime.Today.Year, 1, 1).ToString("yyyy-MM-dd")
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "EndDate",
                    Label = "To Date",
                    DataType = "date",
                    DefaultValue = new DateTime(DateTime.Today.Year, 12, 31).ToString("yyyy-MM-dd")
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "DepartmentID",
                    Label = "Department",
                    DataType = "department"
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "EmployeeID",
                    Label = "Employee",
                    DataType = "employee"
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "RequestStatus",
                    Label = "Cancellation Status",
                    DataType = "select",
                    Options = new List<ReportFilterOptionDTO>
                    {
                        new() { Value = "ALL", Label = "All Statuses" },
                        new() { Value = "Pending", Label = "Pending" },
                        new() { Value = "Approved", Label = "Approved" },
                        new() { Value = "Rejected", Label = "Rejected" }
                    }
                });
                break;

            case "LEAVE_BALANCE_ADJUSTMENT_HISTORY":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "Year",
                    Label = "Leave Year",
                    DataType = "number",
                    DefaultValue = DateTime.Today.Year.ToString()
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "DepartmentID",
                    Label = "Department",
                    DataType = "department"
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "EmployeeID",
                    Label = "Employee",
                    DataType = "employee"
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "LeaveTypeID",
                    Label = "Leave Type",
                    DataType = "select",
                    Options = new List<ReportFilterOptionDTO>
                    {
                        new() { Value = "", Label = "All Types" },
                        new() { Value = "1", Label = "Annual Leave" },
                        new() { Value = "2", Label = "Casual Leave" },
                        new() { Value = "3", Label = "Medical Leave" }
                    }
                });
                break;

            case "LEAVE_APPROVAL_HISTORY":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "StartDate",
                    Label = "From Date",
                    DataType = "date",
                    DefaultValue = new DateTime(DateTime.Today.Year, 1, 1).ToString("yyyy-MM-dd")
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "EndDate",
                    Label = "To Date",
                    DataType = "date",
                    DefaultValue = new DateTime(DateTime.Today.Year, 12, 31).ToString("yyyy-MM-dd")
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "DepartmentID",
                    Label = "Department",
                    DataType = "department"
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "EmployeeID",
                    Label = "Employee",
                    DataType = "employee"
                });
                break;

            case "LEAVE_APPROVAL_TURNAROUND":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "StartDate",
                    Label = "From Date",
                    DataType = "date",
                    DefaultValue = new DateTime(DateTime.Today.Year, 1, 1).ToString("yyyy-MM-dd")
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "EndDate",
                    Label = "To Date",
                    DataType = "date",
                    DefaultValue = new DateTime(DateTime.Today.Year, 12, 31).ToString("yyyy-MM-dd")
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "DepartmentID",
                    Label = "Department",
                    DataType = "department"
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "RequestStatus",
                    Label = "Status",
                    DataType = "select",
                    Options = new List<ReportFilterOptionDTO>
                    {
                        new() { Value = "ALL", Label = "All Statuses" },
                        new() { Value = "Pending Manager", Label = "Pending Manager" },
                        new() { Value = "Pending HR", Label = "Pending HR" },
                        new() { Value = "Approved", Label = "Approved" },
                        new() { Value = "Rejected", Label = "Rejected" }
                    }
                });
                break;

            case "LEAVE_TREND_SUMMARY":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "Year",
                    Label = "Leave Year",
                    DataType = "number",
                    DefaultValue = DateTime.Today.Year.ToString()
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "DepartmentID",
                    Label = "Department",
                    DataType = "department"
                });
                break;

            case "ATTENDANCE_MONTHLY_SUMMARY":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "Year",
                    Label = "Year",
                    DataType = "number",
                    DefaultValue = DateTime.Today.Year.ToString()
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "Month",
                    Label = "Month",
                    DataType = "select",
                    DefaultValue = DateTime.Today.Month.ToString(),
                    Options = new List<ReportFilterOptionDTO>
                    {
                        new() { Value = "1", Label = "January" },
                        new() { Value = "2", Label = "February" },
                        new() { Value = "3", Label = "March" },
                        new() { Value = "4", Label = "April" },
                        new() { Value = "5", Label = "May" },
                        new() { Value = "6", Label = "June" },
                        new() { Value = "7", Label = "July" },
                        new() { Value = "8", Label = "August" },
                        new() { Value = "9", Label = "September" },
                        new() { Value = "10", Label = "October" },
                        new() { Value = "11", Label = "November" },
                        new() { Value = "12", Label = "December" }
                    }
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "DepartmentID",
                    Label = "Department",
                    DataType = "department"
                });
                break;

            case "PAYROLL_REGISTER":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "PayrollPeriodID",
                    Label = "Payroll Period",
                    DataType = "payroll_period",
                    IsRequired = false
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "DepartmentID",
                    Label = "Department",
                    DataType = "department"
                });
                break;

            case "PAYROLL_SUMMARY":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "PayrollPeriodID",
                    Label = "Payroll Period",
                    DataType = "payroll_period",
                    IsRequired = false
                });
                break;

            case "ORG_HIERARCHY_REPORT":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "DepartmentID",
                    Label = "Filter by Department",
                    DataType = "department"
                });
                break;

            case "AUDIT_TRAIL_REPORT":
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "StartDate",
                    Label = "From Date",
                    DataType = "date",
                    DefaultValue = DateTime.Today.AddDays(-7).ToString("yyyy-MM-dd")
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "EndDate",
                    Label = "To Date",
                    DataType = "date",
                    DefaultValue = DateTime.Today.ToString("yyyy-MM-dd")
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "Action",
                    Label = "Audit Action",
                    DataType = "select",
                    Options = new List<ReportFilterOptionDTO>
                    {
                        new() { Value = "ALL", Label = "All Actions" },
                        new() { Value = "LOGIN", Label = "Login" },
                        new() { Value = "LOGOUT", Label = "Logout" },
                        new() { Value = "CREATE", Label = "Create" },
                        new() { Value = "UPDATE", Label = "Update" },
                        new() { Value = "DELETE", Label = "Delete" },
                        new() { Value = "REPORT_VIEW", Label = "Report Screen View" },
                        new() { Value = "REPORT_EXPORT_PDF", Label = "Report PDF Export" },
                        new() { Value = "REPORT_EXPORT_EXCEL", Label = "Report Excel Export" },
                        new() { Value = "REPORT_EXPORT_CSV", Label = "Report CSV Export" }
                    }
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "ModuleName",
                    Label = "Module",
                    DataType = "select",
                    Options = new List<ReportFilterOptionDTO>
                    {
                        new() { Value = "ALL", Label = "All Modules" },
                        new() { Value = "Reports", Label = "Reports" },
                        new() { Value = "Payroll", Label = "Payroll" },
                        new() { Value = "Attendance", Label = "Attendance" },
                        new() { Value = "Leave", Label = "Leave" },
                        new() { Value = "Employee", Label = "Employee" },
                        new() { Value = "Hierarchy", Label = "Hierarchy" },
                        new() { Value = "Auth", Label = "Auth" }
                    }
                });
                filters.Add(new ReportFilterDefinitionDTO
                {
                    FilterKey = "SearchTerm",
                    Label = "Search Details",
                    DataType = "text"
                });
                break;
        }

        return filters;
    }

    // Formats data through format scope label for display or further processing.
    private static string FormatScopeLabel(string scope) => scope.ToUpperInvariant() switch
    {
        "SELF" => "My Personal Records",
        "DIRECT_REPORTS" => "Direct Subordinates",
        "REPORTING_TREE" => "Entire Reporting Line",
        "DEPARTMENT" => "Assigned Department",
        "DEPARTMENT_TREE" => "Department & Sub-departments",
        "ORGANIZATION" => "Entire Organization",
        _ => scope
    };
}

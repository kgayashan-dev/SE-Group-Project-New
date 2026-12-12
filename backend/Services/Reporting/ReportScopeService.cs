using System.Data;
using System.Data.SqlClient;
using backend.Model;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace backend.Services.Reporting;

// Provides the report scope business operations used by the application.
public class ReportScopeService : IReportScopeService
{
    private readonly string _connectionString;
    private readonly ILogger<ReportScopeService> _logger;

    public ReportScopeService(IConfiguration configuration, ILogger<ReportScopeService> logger)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection string is not configured.");
        _logger = logger;
    }

    // Converts data through resolve scope into the expected format.
    public async Task<ReportScopeDTO> ResolveScopeAsync(string reportCode, string? requestedScope, string userId)
    {
        var result = new ReportScopeDTO
        {
            IsAuthorized = false,
            ResolvedScope = "NONE",
            ScopeReason = "Initial state"
        };

        if (string.IsNullOrWhiteSpace(userId))
        {
            result.ScopeReason = "Unauthenticated user.";
            return result;
        }

        try
        {
            using var con = new SqlConnection(_connectionString);
            await con.OpenAsync();

            using var cmd = new SqlCommand("[dbo].[ResolveReportDataScope]", con)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@LoginID", userId.Trim());
            cmd.Parameters.AddWithValue("@ReportCode", reportCode.Trim());
            cmd.Parameters.AddWithValue("@RequestedScope", (object?)requestedScope?.Trim() ?? DBNull.Value);

            using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                result.IsAuthorized = reader.GetBoolean(reader.GetOrdinal("IsAuthorized"));
                result.ResolvedEmployeeID = reader.IsDBNull(reader.GetOrdinal("ResolvedEmployeeID"))
                    ? null
                    : reader.GetInt32(reader.GetOrdinal("ResolvedEmployeeID"));
                result.ResolvedScope = reader.GetString(reader.GetOrdinal("ResolvedScope"));
                result.CanViewPersonalData = reader.GetBoolean(reader.GetOrdinal("CanViewPersonalData"));
                result.CanViewSalaryData = reader.GetBoolean(reader.GetOrdinal("CanViewSalaryData"));
                result.CanViewBankData = reader.GetBoolean(reader.GetOrdinal("CanViewBankData"));
                result.CanViewAuditData = reader.GetBoolean(reader.GetOrdinal("CanViewAuditData"));
                result.ScopeReason = reader.GetString(reader.GetOrdinal("ScopeReason"));
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error resolving scope for User {UserId}, Report {ReportCode}, RequestedScope {RequestedScope}",
                userId, reportCode, requestedScope);
            result.IsAuthorized = false;
            result.ScopeReason = $"Scope resolution error: {ex.Message}";
        }

        return result;
    }
}

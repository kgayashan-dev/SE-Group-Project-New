using backend.Model;

namespace backend.Services.Reporting;

// Provides the report scope business operations used by the application.
public interface IReportScopeService
{
    Task<ReportScopeDTO> ResolveScopeAsync(string reportCode, string? requestedScope, string userId);
}

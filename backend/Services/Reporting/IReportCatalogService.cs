using backend.Model;

namespace backend.Services.Reporting;

// Provides the report catalog business operations used by the application.
public interface IReportCatalogService
{
    Task<List<ReportDefinitionDTO>> GetCatalogAsync(string userId);
    Task<ReportDefinitionDTO?> GetDefinitionAsync(string reportCode, string userId);
}

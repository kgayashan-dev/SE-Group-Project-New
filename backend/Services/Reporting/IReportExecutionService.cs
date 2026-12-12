using backend.Model;

namespace backend.Services.Reporting;

// Provides the report execution business operations used by the application.
public interface IReportExecutionService
{
    Task<ReportResultDTO> ExecuteReportPreviewAsync(ReportRequestDTO request, string userId, string? ipAddress, string? userAgent);
    Task<ReportResultDTO> ExecuteFullReportAsync(ReportExportRequestDTO request, string userId, string? ipAddress, string? userAgent);
}
